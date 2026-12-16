using Endless.Apple.Protocol;
internal static class Protocol0459Tests
{
    public static int Run()
    {
        int n=0;void Check(bool ok,string why){if(!ok)throw new Exception(why);n++;}
        Check(ServerProfile.Official.Version=="0.4.61" && ServerProfile.Official.WireVersion==RechargedWireVersion.Current0459,"official profile/version selection");
        // Independent official-builder vectors, domain IDs retained by the engine.
        foreach(var v in new (byte A,byte F,byte WireA,byte WireF)[]{(244,3,234,3),(241,1,231,1),(240,30,55,7),(21,206,16,34),(46,206,46,34),(1,54,1,74),(1,218,1,44),(36,55,28,75),(251,59,50,80)})
        {var wire=RechargedIdentifiers0459.Outgoing(v.A,v.F);Check(wire==(v.WireA,v.WireF),$"0.4.59 builder {v.A}/{v.F}");}
        foreach(var v in new (byte A,byte F,byte DomainA,byte DomainF)[]{(231,53,241,227),(27,46,35,220),(3,24,3,113),(232,24,242,113),(233,56,243,232),(45,46,WorldNpcEffectNotice.DomainAction,220),(37,46,WorldNpcAttackMotion.DomainAction,220)})
        {byte[] b=[v.A,v.F,1,254,7];RechargedIdentifiers0459.NormalizeIncoming(b);Check(b[0]==v.DomainA && b[1]==v.DomainF && b[2]==1 && b[3]==254 && b[4]==7,"0.4.59 reply identity and payload retention");}
        byte[] unknown=[254,254,1];RechargedIdentifiers0459.NormalizeIncoming(unknown);Check(unknown[0]==255 && unknown[1]==255,"unknown new packets never collide with old handlers");
        Check(RechargedIdentifiers.Outgoing(21,206)==((byte)18,(byte)31),"0.4.58 mapping unchanged");
        return n;
    }
}
