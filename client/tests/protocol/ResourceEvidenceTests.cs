using Endless.Apple.Protocol;

internal static class ResourceEvidenceTests
{
    public static int Run()
    {
        var world=new RechargedWorldState(42);
        var checks=0;
        void Check(bool value,string message){checks++;if(!value)throw new Exception(message);}
        byte[] Snapshot(int amount,int map=0)=>[13,237,..EoWire.Number(map,2),1,..EoWire.Number(amount,1),255];
        world.Apply(Snapshot(0));
        Check(world.ResourceAmount(0)==0 && world.CanAttemptResource(0),"Entry display zero does not establish depletion");
        world.Apply([22,237,1,1]);
        Check(world.ResourceDepleted(0),"Explicit zero delta establishes depletion");
        world.Apply(Snapshot(0));
        Check(world.ResourceDepleted(0),"An ambiguous snapshot cannot erase confirmed exhaustion");
        world.Apply(Snapshot(2));
        Check(world.CanAttemptResource(0) && world.ResourceAmount(0)==2,"Positive snapshot proves renewed availability");
        world.Apply([14,237,1,1]);
        Check(world.ResourceDepleted(0),"Batch zero also establishes depletion");
        world.Apply(Snapshot(4,99));
        Check(world.ResourceAmount(0)==0 && world.ResourceDepleted(0),"Unrelated map cannot alter availability");
        world.Apply([22,237,1,2]);
        Check(!world.ResourceDepleted(0),"Positive delta clears exhaustion");
        world.Apply([13,237,1,1]);
        Check(world.ResourceAmount(0)==1,"Empty entry snapshot invents no zero values");
        return checks;
    }
}
