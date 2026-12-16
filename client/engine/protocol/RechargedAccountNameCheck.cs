using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace Endless.Apple.Protocol;

public sealed partial class RechargedSession
{
    // Recharged 0.4.59 4a0208 -> 4fb964. Only the proposed name is sent.
    internal byte[] CheckRegistrationName(string name)=>Packet(1,40,Encoding.ASCII.GetBytes(name));
}

public static class RechargedAccountNameCheck
{
    public static bool ValidInput(string name)=>name.Length is >=1 and <=16 &&
        name.All(c=>c is >= '!' and <= '~');

    public static async Task<string> CheckAsync(ServerProfile profile,string identity,string name,CancellationToken cancel)
    {
        if(profile.WireVersion!=RechargedWireVersion.Current0459 || !ValidInput(name))
            throw new ArgumentException("Enter an account name of 1–16 printable characters without spaces.");
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancel);
        deadline.CancelAfter(TimeSpan.FromSeconds(25));
        var token=deadline.Token;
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
        var requested=false;
        while(true)
        {
            var packet=session.Decode(await EoWire.ReadFrameAsync(stream,token));
            if(RechargedSession.IsSynchronizationRequest(packet))
            {
                await stream.WriteAsync(session.Synchronize(),token);
                if(!requested)
                {
                    requested=true;
                    await stream.WriteAsync(session.CheckRegistrationName(name),token);
                }
            }
            else if(packet[0]==21 && packet[1]==1)await stream.WriteAsync(session.AnswerKeepalive(packet),token);
            else if(requested && packet[0]==2 && packet[1]==40)return DescribeReply(packet);
        }
    }

    internal static string DescribeReply(ReadOnlySpan<byte> packet)
    {
        if(packet.Length<4)throw new InvalidDataException("Incomplete registration response.");
        var result=EoWire.Number(packet.Slice(2,2));
        // Windows 59bc6e dispatches values >=13 into the verification challenge,
        // which reads three additional numeric fields before opening the form.
        if(result>=13)
        {
            if(packet.Length<10)throw new InvalidDataException("Incomplete registration challenge.");
            var divisor=EoWire.Number(packet.Slice(4,1));
            var dividend=EoWire.Number(packet.Slice(5,4));
            _=EoWire.Number(packet.Slice(9,1));
            if(divisor<1 || dividend<12 || (dividend-12)/divisor<divisor)
                throw new InvalidDataException("Invalid registration challenge.");
            return "The server offered the next registration step for this name. No account was created.";
        }
        return RegistrationRefusal(result,packet)??$"The server did not offer registration for this name (response {result}).";
    }
    internal static string? RegistrationRefusal(int code,ReadOnlySpan<byte> packet)=>code switch
    {
        1=>"That account name is already taken. Choose another name.",
        2=>"The server did not approve that account name. Choose another name.",
        8=>"The server declined the email PIN.",
        11=>"The server has blocked account creation from this connection. Contact server staff.",
        12=>DailyLimitMessage(packet),
        _=>null
    };

    private static string DailyLimitMessage(ReadOnlySpan<byte> packet)
    {
        const string message="This connection has reached the daily account creation limit.";
        if(packet.Length<6)return message;
        try{return message+$" The server reports a permanent ban threshold of {EoWire.Number(packet.Slice(4,2))}.";}
        catch(InvalidDataException){return message;}
    }

}
