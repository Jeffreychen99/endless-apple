namespace Endless.Apple.Protocol;

/// <summary>Conservation checks shared by authoritative two-sided transfers.</summary>
internal static class WorldTransferReconciliation
{
    public static int Accepted(int ownedBefore,int storedBefore,int ownedAfter,int storedAfter,int requested,bool withdraw,bool allowPartial=false)
    {
        var accepted=withdraw?(long)ownedAfter-ownedBefore:(long)ownedBefore-ownedAfter;
        var other=withdraw?(long)storedBefore-storedAfter:(long)storedAfter-storedBefore;
        if(ownedBefore<0 || storedBefore<0 || requested<=0 || ownedAfter<0 || storedAfter<0 || accepted<=0 || accepted!=other || accepted>requested || !allowPartial && accepted!=requested)
            throw new InvalidDataException("Transfer quantities do not conserve the requested items.");
        return (int)accepted;
    }
}
