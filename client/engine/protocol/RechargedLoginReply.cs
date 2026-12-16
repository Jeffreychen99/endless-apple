namespace Endless.Apple.Protocol;

/// <summary>Current Account refusal/acceptance; only Account/Agree result1 authenticates.</summary>
public static class RechargedLoginReply
{
    public static SessionCheckResult? Parse(ReadOnlySpan<byte> body)
    {
        // 0.4.58 598b24..599292: raw Account/Reply result5 displays EDS23.
        // The server refuses a duplicate session; this is not takeover consent.
        if(body.Length>=2 && body[0]==2 && body[1]==2)
        {
            if(body.Length<4)throw new InvalidDataException("Truncated sign-in refusal.");
            if(EoWire.Number(body.Slice(2,2))==5)
                return new("login-account-in-use","This account is signed in elsewhere. Sign out there, then try again.",true,2,2,body.Length);
            return null;
        }
        if (body.Length < 2 || body[0] != 3 || body[1] != 2) return null;
        if (body.Length < 4) throw new InvalidDataException("Truncated sign-in result.");
        var code = EoWire.Number(body.Slice(2, 2));
        if (code != 1)
            return new("login-unrecognized-result", $"The server returned sign-in result {code}. Its meaning is not implemented; authentication is not confirmed.", true, 3, 2, body.Length);
        // The accepted branch reads a 13-byte numeric header before its first FF.
        var payload = body[2..];
        var separator = payload.IndexOf((byte)255);
        if (separator < 13) throw new InvalidDataException("Truncated accepted sign-in header.");
        // 0.4.59 59d79e..59d963 assigns these to the character creator in the accepted login reply.
        int skins=EoWire.Number(payload.Slice(2,2)),styles=EoWire.Number(payload.Slice(4,2));
        int nameLength=Math.Clamp(EoWire.Number(payload.Slice(6,1)),12,14);
        _ = EoWire.Number(payload.Slice(7, 2));
        _ = EoWire.Number(payload.Slice(9, 2));
        _ = EoWire.Number(payload.Slice(11, 2));
        return new("login-accepted", "The server accepted sign-in.", true, 3, 2, body.Length) { CreationLimits=new(skins,styles,nameLength) };
    }
}
