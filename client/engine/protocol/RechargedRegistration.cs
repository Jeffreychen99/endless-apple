using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace Endless.Apple.Protocol;

public sealed record NewAccountDetails(string Name,string Password,string RealName,string Location,string Email,string DeviceName);

public sealed partial class RechargedSession
{
    internal int AcceptRegistrationOffer(byte[] packet)
    {
        RechargedAccountNameCheck.DescribeReply(packet);
        var ticket=EoWire.Number(packet.AsSpan(2,2));
        if(ticket<13)throw new InvalidDataException("The server declined this account name.");
        var divisor=EoWire.Number(packet.AsSpan(4,1));
        sequenceStart=(EoWire.Number(packet.AsSpan(5,4))-12)/divisor-divisor;
        return ticket;
    }

    internal byte[] RequestRegistrationEmail(int ticket,string account,string email)=>
        Packet(3,40,[..EoWire.Number(ticket,2),..EoWire.Number(113,1),255,..Encoding.ASCII.GetBytes(account),255,..Encoding.ASCII.GetBytes(email)]);

    internal byte[] CreateAccount(int ticket,NewAccountDetails data,string identity,string? pin)
    {
        if(pin is not null && (pin.Length!=7 || !pin.All(char.IsAsciiDigit)))throw new ArgumentException("Enter the seven-digit PIN.");
        // The Windows signup builder at 4fc287 adds 138, versus 130 for login.
        var password=RechargedCredentials.Encode(data.Password,unchecked((byte)(credentialParameter+8)));
        byte[] payload=[..EoWire.Number(ticket,2),255,..Encoding.ASCII.GetBytes(data.Name),255,..password,255,
            ..Encoding.ASCII.GetBytes(data.RealName),255,..Encoding.ASCII.GetBytes(data.Location),255,
            ..Encoding.ASCII.GetBytes(data.Email),255,..Encoding.ASCII.GetBytes(data.DeviceName),255,
            ..Encoding.ASCII.GetBytes(identity),255,..(pin is null?Array.Empty<byte>():Encoding.ASCII.GetBytes(pin).Append((byte)255).ToArray())];
        try{return Packet(16,40,payload);}
        finally{CryptographicOperations.ZeroMemory(password);CryptographicOperations.ZeroMemory(payload);}
    }
}

public static class RechargedRegistration
{
    public static bool Valid(NewAccountDetails data)=>RechargedAccountNameCheck.ValidInput(data.Name) &&
        RechargedCredentials.ValidNewPassword(data.Password) &&
        data.Email.Contains('@') && data.Email.Length<=100 && data.DeviceName.Length>0 &&
        new[]{data.Password,data.RealName,data.Location,data.Email,data.DeviceName}.All(s=>s.Length<=128 && s.All(c=>c is >= ' ' and <= '~'));

    public static async Task<string> RunAsync(ServerProfile profile,string identity,NewAccountDetails data,
        Func<CancellationToken,Task<string>> enterPin,Action<string> update,CancellationToken cancel)
    {
        if(profile.WireVersion!=RechargedWireVersion.Current0459 || !Valid(data))throw new ArgumentException("Check the account details and password.");
        using var lifetime=CancellationTokenSource.CreateLinkedTokenSource(cancel);
        var token=lifetime.Token;
        lifetime.CancelAfter(TimeSpan.FromSeconds(25));
        using var socket=new TcpClient{NoDelay=true};
        await socket.ConnectAsync(profile.Host,profile.Port,token);
        var stream=socket.GetStream();
        var challenge=RandomNumberGenerator.GetInt32(1,1_000_000);
        await stream.WriteAsync(Handshake.Request(profile,challenge,identity),token);
        var init=await EoWire.ReadFrameAsync(stream,token);
        var result=Handshake.Parse(init,challenge,profile.Dialect);
        if(result.Status!="init-received")return result.Message;
        var session=new RechargedSession(init,challenge,profile.WireVersion);
        await stream.WriteAsync(session.Accept(),token);
        Task<byte[]>? read=null;
        Task<byte[]> Pending()=>read??=EoWire.ReadFrameAsync(stream,token);
        int delay=90;bool verify=false;
        async Task<byte[]> Next()
        {
            var packet=session.Decode(await Pending());read=null;
            if(RechargedSession.IsSynchronizationRequest(packet))await stream.WriteAsync(session.Synchronize(),token);
            else if(packet[0]==21 && packet[1]==1)await stream.WriteAsync(session.AnswerKeepalive(packet),token);
            else if(packet[0]==240 && packet[1]==40)
            {
                if(packet.Length<5)throw new InvalidDataException("Incomplete registration configuration.");
                delay=Math.Clamp(EoWire.Number(packet.AsSpan(2,2)),10,600);
                verify=EoWire.Number(packet.AsSpan(4,1))!=0;
            }
            return packet;
        }
        async Task<byte[]> Reply(int action)
        {
            lifetime.CancelAfter(TimeSpan.FromSeconds(25));
            while(true)
            {
                var p=await Next();
                if(p[0]==action && p[1]==40)
                {
                    if(p.Length<4)throw new InvalidDataException("Incomplete registration response.");
                    return p;
                }
            }
        }
        var sent=false;
        try
        {
            while(!RechargedSession.IsSynchronizationRequest(await Next())){}
            await stream.WriteAsync(session.CheckRegistrationName(data.Name),token);
            var offer=await Reply(2);
            if(EoWire.Number(offer.AsSpan(2,2))<13)return RechargedAccountNameCheck.DescribeReply(offer);
            var ticket=session.AcceptRegistrationOffer(offer);
            lifetime.CancelAfter(Timeout.InfiniteTimeSpan);
            update("The server accepted the name. Waiting for the registration timer…");
            var started=Environment.TickCount64;
            while(started+delay*1000L-Environment.TickCount64 is >0 and var remaining)
            {
                using var timer=CancellationTokenSource.CreateLinkedTokenSource(token);
                var wait=Task.Delay(TimeSpan.FromMilliseconds(remaining),timer.Token);
                if(await Task.WhenAny(Pending(),wait)==wait){await wait;break;}
                timer.Cancel();await Next();
            }
            string? pin=null;
            while(true)
            {
                if(verify && pin is null)
                {
                    await stream.WriteAsync(session.RequestRegistrationEmail(ticket,data.Name,data.Email),token);
                    var mail=EoWire.Number((await Reply(3)).AsSpan(2,2));
                    if(mail!=1)return mail==2?"The server has limited email requests.":"The server could not send the registration PIN.";
                }
                if(verify)
                {
                    lifetime.CancelAfter(Timeout.InfiniteTimeSpan);
                    var answer=enterPin(token);
                    while(!answer.IsCompleted && await Task.WhenAny(answer,Pending())!=answer)await Next();
                    pin=await answer;
                }
                update("Waiting for the server to confirm account creation…");
                var frame=session.CreateAccount(ticket,data,identity,pin);
                sent=true;
                try{await stream.WriteAsync(frame,token);}finally{CryptographicOperations.ZeroMemory(frame);}
                var reply=await Reply(2);
                var code=EoWire.Number(reply.AsSpan(2,2));
                sent=false;
                if(code==8 && verify){update("The server declined that PIN.");continue;}
                return code==3?"Account created. You can now sign in.":RechargedAccountNameCheck.RegistrationRefusal(code,reply)??$"The server declined account creation (response {code}).";
            }
        }
        catch(Exception e) when(sent && e is IOException or InvalidDataException or OperationCanceledException or SocketException)
        {return "Account creation was sent but its outcome is unknown. Try signing in before submitting again.";}
        finally
        {
            lifetime.Cancel();
            if(read is not null)try{await read;}catch(Exception) when(token.IsCancellationRequested){}
        }
    }
}
