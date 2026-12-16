using System.Security.Cryptography;

namespace Endless.Apple.Protocol;

public sealed class WorldVerificationException : IOException
{
    public bool StoppedOnChallenge {get;}
    public WorldVerificationException(bool stoppedOnChallenge=false):base("The session closed for server verification.")
        =>StoppedOnChallenge=stoppedOnChallenge;
}

public sealed partial class RechargedWorldState
{
    public bool HumanVerificationRequired {get;private set;}
    public long? HumanVerificationReceivedMilliseconds {get;private set;}
    public string? HumanVerificationStatus {get;private set;}
    public int HumanVerificationRevision {get;private set;}
    private byte[]? verificationAnswer,verificationNotice;
    private int verificationContext;
    private long verificationDeadline;

    private void ClearVerificationAnswer()
    {if(verificationAnswer is {} answer)CryptographicOperations.ZeroMemory(answer);verificationAnswer=null;}

    public bool StopOnHumanVerification { get; init; }

    private bool ApplyHumanVerification(ReadOnlySpan<byte> packet)
    {
        if(packet[1]!=99)return false;
        if(packet[0] is 36 or 22)
        {
            if(StopOnHumanVerification)throw new WorldVerificationException(stoppedOnChallenge:true);
            // Initial55140b..551726: two shorts, an outer encoded string,
            // then inside it a four-byte numeric operand and ten encoded bytes.
            // Replacement551784..5518f0: one short and ten encoded bytes.
            var offset=packet[0]==36?6:4;
            var minimum=packet[0]==36?34:14;
            if(packet.Length<minimum)throw new WorldVerificationException();
            if(HumanVerificationRequired && verificationNotice is {} prior && packet.SequenceEqual(prior))return true;
            ClearVerificationAnswer();
            HumanVerificationRequired=true;HumanVerificationStatus="received";
            HumanVerificationReceivedMilliseconds=NowMilliseconds;HumanVerificationRevision++;
            CancelMovementIntent();Harvest.Cancel();
            verificationNotice=packet.ToArray();verificationDeadline=NowMilliseconds+10000;
            byte[]? outer=null;
            try
            {
                var first=EoWire.Number(packet.Slice(2,2));
                var second=packet[0]==36?EoWire.Number(packet.Slice(4,2)):0;
                verificationContext=first+second;
                byte[] text;
                if(packet[0]==36)
                {
                    outer=DecodeVerificationText(packet[offset..],second%110);
                    if(outer.Length<14 || EoWire.Number(outer.AsSpan(0,4))<=0)throw new WorldVerificationException();
                    text=DecodeVerificationText(outer.AsSpan(4,10),verificationContext%200+11);
                }
                else text=DecodeVerificationText(packet.Slice(offset,10),verificationContext%200+21);
                for(var i=0;i<text.Length;i++)
                {
                    if(text[i] is >=97 and <=122)text[i]-=32;
                    if(text[i] is <65 or >90){CryptographicOperations.ZeroMemory(text);throw new WorldVerificationException();}
                }
                verificationAnswer=text;
            }
            catch(InvalidDataException){throw new WorldVerificationException();}
            finally{if(outer is not null)CryptographicOperations.ZeroMemory(outer);}
            return true;
        }
        // Official55174d closes the check without reading its payload. The
        // current live packet has an extra byte; none of it is an input field.
        if(packet[0]==37)
        {
            ClearVerificationAnswer();verificationNotice=null;verificationDeadline=0;
            HumanVerificationRequired=false;HumanVerificationStatus="confirmed";HumanVerificationRevision++;
            return true;
        }
        return false;
    }

    private static byte[] DecodeVerificationText(ReadOnlySpan<byte> encoded,int key)
    {
        if(encoded.Length%2!=0)throw new WorldVerificationException();
        var decoded=new byte[encoded.Length/2];
        for(var i=0;i<decoded.Length;i++)
        {
            var value=unchecked((byte)((encoded[i*2]-62)*23+encoded[i*2+1]-62));
            decoded[i]=unchecked((byte)(value-(i+1)*(key+1)));
        }
        return decoded;
    }

    private byte[]? TakeVerificationResponse(RechargedSession session)
    {
        if(!HumanVerificationRequired || verificationAnswer is not {} answer)return null;
        try
        {
            var response=session.AnswerHumanVerification(verificationContext,answer);
            HumanVerificationStatus="prepared";HumanVerificationRevision++;
            return response;
        }
        finally{ClearVerificationAnswer();}
    }

    private void VerificationResponseSent()
    {HumanVerificationStatus="submitted";HumanVerificationRevision++;}

    private void CheckVerificationDeadline()
    {if(HumanVerificationRequired && verificationDeadline>0 && NowMilliseconds>=verificationDeadline)throw new WorldVerificationException();}
}
