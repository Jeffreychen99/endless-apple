using Endless.Apple.Protocol;
using System.Net;
using System.Net.Sockets;

internal static class DesktopRegistrationTests
{
    internal static async Task<int> RunAsync()
    {
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0459);
        var body=RechargedSession.Transform(session.CheckRegistrationName("example").AsSpan(2),7+123%11,false);
        if(body[0]!=1 || body[1]!=8 || !body.AsSpan(3).SequenceEqual("example"u8))
            throw new Exception("Registration name must use the official raw 1/8 packet.");
        byte[] offer=[2,40,..EoWire.Number(13,2),..EoWire.Number(2,1),..EoWire.Number(30,4),..EoWire.Number(0,1)];
        if(!RechargedAccountNameCheck.DescribeReply(offer).Contains("offered"))throw new Exception("Registration offer lost.");
        if(!RechargedAccountNameCheck.DescribeReply([2,40,5,254]).Contains("did not offer"))throw new Exception("Refusal reported as offer.");
        foreach(var malformed in new[]{offer[..5],new byte[]{2,40,14,254,1,1,254,254,254,1}})
        {
            try{RechargedAccountNameCheck.DescribeReply(malformed);}
            catch(InvalidDataException){continue;}
            throw new Exception("Malformed registration challenge accepted.");
        }
        foreach(var (code,reason) in new[]{(1,"already taken"),(2,"approve"),(11,"blocked"),(12,"daily")})
            if(!RechargedAccountNameCheck.DescribeReply([2,40,..EoWire.Number(code,2)]).Contains(reason))throw new Exception("Missing registration reason.");
        if(!RechargedAccountNameCheck.DescribeReply([2,40,13,254,..EoWire.Number(275,2)]).Contains("275"))
            throw new Exception("Missing daily registration threshold.");
        await Task.WhenAll(CheckSubmission(true),CheckSubmission(false),CheckSubmission(false,12),CheckSubmission(false,-1));
        return 26;
    }

    private static async Task CheckSubmission(bool verify,int result=3)
    {
        using var lifetime=new CancellationTokenSource(TimeSpan.FromSeconds(22));
        var token=lifetime.Token;
        using var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();
        var profile=ServerProfile.Official with{Host="127.0.0.1",Port=((IPEndPoint)listener.LocalEndpoint).Port};
        var prompts=0;
        var data=new NewAccountDetails("example","Example9","Test","Local","test@example.invalid","ExampleMac");
        var client=RechargedRegistration.RunAsync(profile,"12345678",data,ct=>{
            if(!verify)throw new Exception("Unexpected PIN request.");
            prompts++;return Task.FromResult("2345678");
        },_=>{},token);
        using var socket=await listener.AcceptTcpClientAsync(token);
        var stream=socket.GetStream();
        var init=await EoWire.ReadFrameAsync(stream,token);
        var challenge=EoWire.Number(init.AsSpan(9,3));
        await stream.WriteAsync(EoWire.Frame([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4]),token);
        async Task<byte[]> Read()=>RechargedSession.Transform(await EoWire.ReadFrameAsync(stream,token),7+challenge%11,false);
        async Task Send(byte[] packet)=>await stream.WriteAsync(EoWire.Frame(RechargedSession.Transform(packet,6,true)),token);
        await Read();
        var sync=RechargedIdentifiers0459.Outgoing(244,3);
        await Send([sync.Action,sync.Family,1]);await Read();
        var name=await Read();if(name[0]!=1 || name[1]!=8)throw new Exception("Expected name check.");
        await Send([55,8,..EoWire.Number(10,2),..EoWire.Number(verify?1:0,1)]);
        await Send([2,8,..EoWire.Number(123,2),..EoWire.Number(2,1),..EoWire.Number(30,4),1]);
        if(verify)
        {
            var mail=await Read();
            byte[] fields=[..EoWire.Number(123,2),..EoWire.Number(113,1),255,.."example"u8.ToArray(),255,.."test@example.invalid"u8.ToArray()];
            if(mail[0]!=3 || mail[1]!=8 || !mail.AsSpan(3).SequenceEqual(fields))throw new Exception("Email verification wire mismatch.");
            await Send([3,8,2,254]);
        }
        var create=await Read();
        byte[] expected=[..EoWire.Number(123,2),255,.."example"u8.ToArray(),255,
            ..RechargedCredentials.Encode("Example9",unchecked((byte)(challenge%250+2+4+138))),255,
            .."Test"u8.ToArray(),255,.."Local"u8.ToArray(),255,.."test@example.invalid"u8.ToArray(),255,
            .."ExampleMac"u8.ToArray(),255,.."12345678"u8.ToArray(),255,..(verify?"2345678"u8.ToArray().Append((byte)255).ToArray():Array.Empty<byte>())];
        if(create[0]!=13 || create[1]!=8 || !create.AsSpan(3).SequenceEqual(expected))throw new Exception("Final registration wire mismatch.");
        if(client.IsCompleted)throw new Exception("Creation was confirmed before acknowledgement.");
        if(result==-1)await Send([2,8,0,254]);
        else await Send([2,8,..EoWire.Number(result,2)]);
        if(!(await client).StartsWith(result==3?"Account created":result==-1?"Account creation was sent":"This connection has reached") || prompts!=(verify?1:0))throw new Exception("Registration outcome mismatch.");
    }
}
