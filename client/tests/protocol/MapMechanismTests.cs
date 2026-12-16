using Endless.Apple.Protocol;

internal static class MapMechanismTests
{
    public static int Run()
    {
        int checks=0;void Check(bool value,string why){if(!value)throw new Exception(why);checks++;}
        static byte[] N(int value,int width=1)=>EoWire.Number(value,width);
        var bank=new WorldMapSwitches();
        Check(bank.ApplyMechanism([..N(5),..N(1),..N(3),..N(20,2)]),"receive active dial");
        var snapshot=bank.Mechanisms;
        Check(snapshot[5]==new MapMechanismState(true,3,20),"retain all confirmed fields");
        Check(bank.ApplyMechanism([..N(5),..N(1),..N(3),..N(20,2)]) && ReferenceEquals(snapshot,bank.Mechanisms),"identical updates preserve snapshot");
        Check(!bank.ApplyMechanism([..N(5),..N(1),..N(3),255,254]) && ReferenceEquals(snapshot,bank.Mechanisms),"malformed update atomic");
        Check(!bank.ApplyMechanism([..N(5),..N(1)]) && ReferenceEquals(snapshot,bank.Mechanisms),"truncated update atomic");
        Check(bank.ApplyMechanism([..N(5),..N(0),..N(2),..N(20,2)]) && bank.Mechanisms[5]==new MapMechanismState(false,2,0),"inactive clears lifetime");
        Check(snapshot[5].Active,"published snapshot immutable after update");
        Check(bank.ApplyMechanism([..N(6),..N(1),..N(4)]) && bank.Mechanisms[6]==new MapMechanismState(true,4,0),"short form accepted");
        bank.Set(4,9);bank.Set(250,8);
        bank.EnterMap([..N(2,2),..N(7),..N(1),..N(3),..N(12,2),..N(7),..N(0),..N(4),..N(20,2),..N(0,2),..N(1),..N(251,2),..N(6)]);
        Check(bank.Mechanisms.Count==1 && bank.Mechanisms[7]==new MapMechanismState(false,4,0),"map snapshot replaces old entries; duplicate last wins");
        Check(bank.Snapshot.Span[4]==9 && bank.Snapshot.Span[250]==0 && bank.Snapshot.Span[251]==6,"mechanism decoding preserves numeric tail alignment");
        bank.EnterMap([..N(1,2),..N(7),..N(1)]);
        Check(bank.Mechanisms.Count==0 && bank.Snapshot.Span[4]==9 && bank.Snapshot.Span[251]==0,"malformed map snapshot clears map-local data");
        bank.ApplyMechanism([..N(3),..N(1),..N(0)]);bank.EnterMap([]);
        Check(bank.Mechanisms.Count==0,"empty map clears physical state");
        bank.ApplyMechanism([..N(3),..N(1),..N(2),..N(1,2)],150);
        var timed=bank.Mechanisms;
        Check(!bank.ExpireMechanisms(1699) && ReferenceEquals(timed,bank.Mechanisms),"timer uses map-tick boundary and does no work before expiry");
        Check(bank.ExpireMechanisms(1700) && bank.Mechanisms[3]==new MapMechanismState(false,2,0),"sixteen ticks reset active state but preserve dial");
        Check(timed[3].Active && !bank.ExpireMechanisms(1800),"expiry preserves old snapshot and fires once");
        bank.ApplyMechanism([..N(3),..N(1),..N(2),..N(1,2)],2000);
        bank.ApplyMechanism([..N(3),..N(1),..N(2),..N(1,2)],3000);
        Check(!bank.ExpireMechanisms(3600) && bank.ExpireMechanisms(4600),"repeated confirmation renews countdown even when displayed state is unchanged");
        bank.ApplyMechanism([..N(3),..N(1),..N(2),..N(4096,2)],5000);
        Check(!bank.ExpireMechanisms(long.MaxValue-1),"16-bit counter wrapping to zero remains untimed");
        bank.EnterMap([..N(1,2),..N(8),..N(1),..N(2),..N(1,2),..N(0,2),..N(0)],6150);
        Check(!bank.ExpireMechanisms(7699) && bank.ExpireMechanisms(7700),"map snapshot starts its own timer");
        bank.ApplyMechanism([..N(3),..N(1),..N(2),..N(1,2)],8000);bank.EnterMap([]);
        Check(!bank.ExpireMechanisms(9600),"new map discards old timer");
        bank.Set(4,9);
        bank.EnterMap([..N(0,2),..N(0,2),..N(2),..N(4,2),..N(2),255,254,..N(3)]);
        Check(bank.Snapshot.Span[4]==9,"malformed numeric tail cannot partially replace persistent switches");
        return checks;
    }
}
