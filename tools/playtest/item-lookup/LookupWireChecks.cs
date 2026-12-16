using Endless.Apple.Protocol;

internal static class LookupWireChecks
{
    public static int Run()
    {
        // Existing synthetic initialization; outgoing parameter7 + 123%11 = 9.
        byte[] initial=[255,255,2,8,9,7,254,8,254,43,254,2,254,254,4];
        var session=new RechargedSession(initial,123,RechargedWireVersion.Current0458);
        foreach(var id in new[]{1,960,64008})
        {
            var frame=session.LookupItem(id);
            var plain=RechargedSession.Transform(frame.AsSpan(2),9,false);
            if(EoWire.Number(frame.AsSpan(0,2))!=6 || plain[0]!=17 || plain[1]!=22
                || EoWire.Number(plain.AsSpan(3,1))!=1 || EoWire.Number(plain.AsSpan(4,2))!=id)
                throw new InvalidOperationException("Lookup wire fixture failed.");
        }
        foreach(var id in new[]{0,-1,64009})
        {
            try{session.LookupItem(id);throw new InvalidOperationException("Invalid lookup accepted.");}
            catch(ArgumentOutOfRangeException){}
        }
        try{new RechargedSession(initial,123,RechargedWireVersion.Legacy0457).LookupItem(1);throw new InvalidDataException("Legacy lookup accepted.");}
        catch(InvalidOperationException){}
        Console.WriteLine("Item lookup wire checks passed (7 cases; no login).");return 0;
    }
}
