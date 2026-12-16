using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace Endless.Apple.Protocol;

public enum RecoveryField { Account, Pin, Password }

public sealed partial class RechargedSession
{
    // 0.4.59 Windows 4a1ea0, 4fb9e0, 4fba48, 4fbab0.
    internal byte[] OpenRecovery()=>Packet(20,2,"R"u8);
    internal byte[] RecoveryAccount(string account)=>Packet(16,2,Encoding.ASCII.GetBytes(account));
    internal byte[] RecoveryPin(string pin)=>Packet(3,2,Encoding.ASCII.GetBytes(pin));
    internal byte[] RecoveryPassword(string account,string pin,string password)
    {
        var secret=RechargedCredentials.Encode(password,credentialParameter);
        var payload=new byte[account.Length+pin.Length+secret.Length+3];
        try
        {
            int pos=Encoding.ASCII.GetBytes(account,payload);
            payload[pos++]=255;
            pos+=Encoding.ASCII.GetBytes(pin,payload.AsSpan(pos));
            payload[pos++]=255;secret.CopyTo(payload,pos);payload[^1]=255;
            return Packet(22,2,payload);
        }
        finally {CryptographicOperations.ZeroMemory(secret);CryptographicOperations.ZeroMemory(payload);}
    }
}

public static class RechargedPasswordRecovery
{
    public static async Task<string> RunAsync(ServerProfile profile,string identity,
        Func<RecoveryField,string?,CancellationToken,Task<string>> prompt,CancellationToken cancel)
    {
        if(profile.WireVersion!=RechargedWireVersion.Current0459)throw new InvalidOperationException("Recovery requires Recharged 0.4.59.");
        using var lifetime=CancellationTokenSource.CreateLinkedTokenSource(cancel);
        var token=lifetime.Token;
        using var socket=new TcpClient{NoDelay=true};
        lifetime.CancelAfter(TimeSpan.FromSeconds(25));
        await socket.ConnectAsync(profile.Host,profile.Port,token);
        var stream=socket.GetStream();
        var challenge=RandomNumberGenerator.GetInt32(1,1_000_000);
        await stream.WriteAsync(Handshake.Request(profile,challenge,identity),token);
        var init=await EoWire.ReadFrameAsync(stream,token);
        var result=Handshake.Parse(init,challenge,profile.Dialect);
        if(result.Status!="init-received")return result.Message;
        var session=new RechargedSession(init,challenge,profile.WireVersion);
        await stream.WriteAsync(session.Accept(),token);
        Task<byte[]>? reading=null;
        Task<byte[]> Read()=>reading??=EoWire.ReadFrameAsync(stream,token);
        async Task<byte[]> Next()
        {
            var packet=session.Decode(await Read());reading=null;
            if(RechargedSession.IsSynchronizationRequest(packet))await stream.WriteAsync(session.Synchronize(),token);
            else if(packet[0]==21 && packet[1]==1)await stream.WriteAsync(session.AnswerKeepalive(packet),token);
            return packet;
        }
        async Task<byte[]> Exchange(byte action,byte[] request)
        {
            lifetime.CancelAfter(TimeSpan.FromSeconds(25));
            try {await stream.WriteAsync(request,token);}
            finally {CryptographicOperations.ZeroMemory(request);}
            while(true)
            {
                var packet=await Next();
                if(packet[0]==action && packet[1]==2)
                {
                    if(packet.Length<4)throw new InvalidDataException("Incomplete recovery response.");
                    return packet;
                }
                if(RechargedLoginReply.Parse(packet) is { } refusal)throw new InvalidDataException(refusal.Message);
            }
        }
        async Task<string> Ask(RecoveryField field,string? hint=null)
        {
            lifetime.CancelAfter(Timeout.InfiniteTimeSpan);
            var answer=prompt(field,hint,token);
            while(!answer.IsCompleted)
            {
                if(await Task.WhenAny(answer,Read())==answer)break;
                await Next(); // Keep the same session alive while the user reads their email.
            }
            return await answer;
        }
        static int Code(byte[] response)=>EoWire.Number(response.AsSpan(2,2));
        try
        {
            while(!RechargedSession.IsSynchronizationRequest(await Next())){}
            if(Code(await Exchange(20,session.OpenRecovery()))!=1)return "Password recovery is unavailable on this server.";
            var account=await Ask(RecoveryField.Account);
            if(account.Length is <1 or >16 || account.Any(c=>c is <' ' or >'~'))return "Enter an account name of 1–16 printable characters.";
            var recipient=await Exchange(16,session.RecoveryAccount(account));
            var code=Code(recipient);
            if(code is not (1 or 2))return code switch
            {
                0=>"The server could not find that account.",3=>"The server has limited account lookups.",
                4=>"Password recovery is disabled.",5=>"The server's email queue is busy.",
                6=>"The server has reached its daily email limit for this address.",_=>"The server declined the recovery request."
            };
            string? hint=code==2 && recipient.Length>5 && recipient[4]==255
                ?Encoding.Latin1.GetString(recipient.AsSpan(5)).TrimEnd((char)255):null;
            var pin=await Ask(RecoveryField.Pin,hint);
            if(pin.Length!=7 || !pin.All(char.IsAsciiDigit))return "The recovery PIN must contain seven digits.";
            if(Code(await Exchange(3,session.RecoveryPin(pin)))!=1)return "The server declined the PIN.";
            var password=await Ask(RecoveryField.Password);
            var request=session.RecoveryPassword(account,pin,password);
            try
            {
                if(Code(await Exchange(22,request))!=1)return "The server declined the password change.";
            }
            catch(Exception e) when(e is IOException or InvalidDataException or OperationCanceledException or SocketException)
            {
                return "The server did not confirm the password change. Try signing in with the new password before requesting another reset.";
            }
            return "The server confirmed your new password. You can now sign in.";
        }
        finally
        {
            lifetime.Cancel();
            if(reading is not null)try{await reading;}catch(Exception) when(token.IsCancellationRequested){}
        }
    }
}
