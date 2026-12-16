using System.Net;
using System.Net.Sockets;
using System.Text;
using Endless.Apple.Protocol;

internal static class DesktopRecoveryTests
{
    internal static async Task<int> RunAsync()
    {
        int checks=0;
        void Check(bool value,string description){if(!value)throw new InvalidDataException(description);checks++;}
        foreach(var outcome in new[]{"success","email-limit","disconnect","malformed"})
        {
            using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(8));
            var token=deadline.Token;
            using var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();
            var profile=ServerProfile.Official with{Host="127.0.0.1",Port=((IPEndPoint)listener.LocalEndpoint).Port};
            int prompts=0;
            var client=RechargedPasswordRecovery.RunAsync(profile,"12345678",async(field,hint,ct)=>
            {
                prompts++;
                await Task.Yield();
                return field switch{
                    RecoveryField.Account=>"example",RecoveryField.Pin when hint=="e***@example.test"=>"1234567",
                    RecoveryField.Password=>"Example9",_=>throw new Exception("Unexpected recovery prompt.")
                };
            },token);
            using var peer=await listener.AcceptTcpClientAsync(token);
            var stream=peer.GetStream();
            var handshake=await EoWire.ReadFrameAsync(stream,token);
            // The current handshake includes a random prefix followed by the actual challenge.
            Check(EoWire.Number(handshake.AsSpan(8,1))==113,"initial challenge marker");
            int challenge=EoWire.Number(handshake.AsSpan(9,3));
            await stream.WriteAsync(EoWire.Frame([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4]),token);
            async Task<byte[]> Receive()=>RechargedSession.Transform(await EoWire.ReadFrameAsync(stream,token),7+challenge%11,false);
            async Task Send(byte[] packet)=>await stream.WriteAsync(EoWire.Frame(RechargedSession.Transform(packet,6,true)),token);
            await Receive();
            var sync=RechargedIdentifiers0459.Outgoing(244,3);
            await Send([sync.Action,sync.Family,1]);await Receive();
            var open=await Receive();
            Check(open[0]==15 && open[1]==2 && open.AsSpan(3).SequenceEqual("R"u8),"Windows recovery open");
            await Send([15,2,..EoWire.Number(1,2)]);
            var name=await Receive();
            Check(name[0]==13 && name[1]==2 && name.AsSpan(3).SequenceEqual("example"u8),"Windows account submission");
            if(outcome=="email-limit")
            {
                await Send([13,2,..EoWire.Number(6,2)]);
                Check((await client).Contains("daily") && prompts==1,"email limit stops before PIN");
                continue;
            }
            await Send([13,2,..EoWire.Number(2,2),255,.."e***@example.test"u8.ToArray()]);
            var pin=await Receive();
            Check(pin[0]==3 && pin[1]==2 && pin.AsSpan(3).SequenceEqual("1234567"u8),"Windows PIN submission");
            await Send([3,2,..EoWire.Number(1,2)]);
            var reset=await Receive();
            byte[] expected=[.."example"u8.ToArray(),255,.."1234567"u8.ToArray(),255,
                ..RechargedCredentials.Encode("Example9",(byte)((challenge%250+2+4+130)%256)),255];
            Check(reset[0]==17 && reset[1]==2 && reset.AsSpan(3).SequenceEqual(expected),"Windows encoded password submission");
            if(outcome is "disconnect" or "malformed")
            {
                if(outcome=="disconnect")peer.Close();
                else await Send([17,2,0,254]);
                Check((await client).Contains("did not confirm") && prompts==3,"uncertain reset requires checking before retry");
                continue;
            }
            await Send([17,2,..EoWire.Number(1,2)]);
            Check((await client).Contains("confirmed") && prompts==3,"password changed only after confirmation");
        }
        return checks;
    }
}
