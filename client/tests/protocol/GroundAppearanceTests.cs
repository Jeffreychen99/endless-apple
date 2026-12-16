using Endless.Apple.Protocol;

internal static class GroundAppearanceTests
{
    private static byte[] N(int value,int width)=>EoWire.Number(value,width);
    private static byte[] Record(int id)=>[..N(id,2),..N(12,2),..Enumerable.Repeat((byte)1,8),..N(30,3),..N(10,1),..N(11,1)];
    public static int Run()
    {
        var checks=0;
        void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        void Reject(byte[] packet){try{WorldGroundItem.ParseAppearance(packet);}catch(InvalidDataException){checks++;return;}throw new Exception("Malformed ground appearance accepted");}
        foreach(var terminated in new[]{false,true})
        {
            byte[] packet=[13,100,..Record(7),..(terminated ? new byte[]{255}:[])];
            Check(WorldGroundItem.ParseAppearance(packet).Single()==new WorldGroundItem(7,12,30,10,11),"complete record accepts optional final separator");
            var world=new RechargedWorldState(99);Check(world.Apply(packet) && world.GroundItemIssue is null && world.GroundItems.Count==1,"valid appearance remains actionable state");
            byte[] batch=[13,100,..Record(7),255,..Record(8),..(terminated ? new byte[]{255}:[])];
            Check(WorldGroundItem.ParseAppearance(batch).Select(i=>i.Id).SequenceEqual(new[]{7,8}),"final unterminated row preserves earlier rows");
            world.Apply(batch);Check(world.GroundItems.Count==2 && world.GroundItemIssue is null,"complete batch applies together");
        }
        Check(WorldGroundItem.ParseAppearance([13,100]).Count==0,"empty update is valid without inventing removals");
        var descriptorFirst = Record(8);
        byte[] descriptorFirstAppearance = [13,100,..descriptorFirst[2..12],..descriptorFirst[..2],..descriptorFirst[12..],255];
        Check(WorldGroundItem.ParseAppearance(descriptorFirstAppearance).Single()==new WorldGroundItem(8,12,30,10,11),
            "descriptor-first appearance preserves ground identity and item type");
        Check(WorldGroundItem.ParseAppearance([13,100,..Record(0)]).Single().Id==0,"Atlantis UID0 is a valid ground identity");
        var zeroWorld=new RechargedWorldState(99);zeroWorld.Apply([13,100,..Record(0),255,..Record(7)]);
        Check(zeroWorld.GroundItemIssue is null && zeroWorld.GroundItems.Count==2,"UID0 does not poison other pickups in its batch");
        var baseline=new RechargedWorldState(99);baseline.Apply([13,100,..Record(7)]);
        for(var length=0;length<17;length++)
        {
            byte[] packet=[13,100,..Record(8),255,..Record(9)[..length],..(length==0 ? new byte[]{255}:[])];
            Reject(packet);baseline.Apply(packet);
            Check(baseline.GroundItemIssue is not null && baseline.GroundItems.Single().Id==7 && !baseline.RequestPickup(7),"malformed later record retains entire prior snapshot and pickup containment");
        }
        Reject([13,100,..Record(7),1]);Reject([13,100,255,..Record(7)]);
        Reject([13,100,..Record(7),255,255]);Reject([17,100,..Record(7)]);
        foreach(var offset in new[]{0,2,4,11,12,15,16})
        {
            var row=Record(8);row[offset]=0;Reject([13,100,..row]);
        }
        var excessive=new List<byte>{13,100};for(var i=1;i<=2049;i++){excessive.AddRange(Record(i));excessive.Add(255);}Reject(excessive.ToArray());
        var drop=Record(8);byte[] dropPacket=[17,100,..drop[2..12],..drop[..2],..drop[12..]];
        Check(WorldGroundItem.ParseDrop(dropPacket).Id==8,"descriptor-first drop stays compatible");
        dropPacket[4]=0;try{WorldGroundItem.ParseDrop(dropPacket);throw new Exception("Malformed drop descriptor accepted");}catch(InvalidDataException){checks++;}
        baseline.Apply([13,100,..Record(8)]);Check(baseline.GroundItemIssue is not null && baseline.GroundItems.Count==2,"later valid incremental update does not erase a missed-batch warning");
        var questWorld=new RechargedWorldState(99);
        questWorld.Apply([13,57,..N(28,1),..N(25,1),..N(859,2),255,..N(26,1),..N(24,1),..N(860,2)]);
        Check(questWorld.GroundItems.Select(i=>i.Id).SequenceEqual(new[]{63004,63005}),"Quest items allocate desktop local IDs in wire order");
        Check(questWorld.GroundItems.First() is {IsQuestItem:true,ItemId:859,Amount:1,X:28,Y:25},"Quest list supplies map-wide item identity and location");
        questWorld.Apply([9,100,..N(861,2),..N(27,1),..N(26,1)]);
        Check(questWorld.GroundItems.Last() is {Id:63006,IsQuestItem:true,ItemId:861,X:27,Y:26},"Single quest spawn shares the desktop UID sequence");
        questWorld.Apply([9,100,..N(861,2),..N(27,1),..N(26,1)]);
        Check(questWorld.GroundItems.Count==3,"Duplicate position does not allocate another quest item");
        questWorld.Apply([13,57,..N(1,1),..N(2,1),..N(861,2),255,1]);
        Check(questWorld.GroundItemIssue is not null && questWorld.GroundItems.Count==3,"Malformed quest list retains atomic previous state");
        // Reproduce a feather seen before leaving its server visibility area:
        // returning without a new appearance must not resurrect the old drop.
        var roaming=new RechargedWorldState(99);
        byte[] Actor(int x,int y)=>[13,224,65,255,..N(99,2),..N(x,1),..N(y,1),..Enumerable.Repeat((byte)1,48),255];
        byte[] Feather(int id,int x,int y)=>[17,100,..N(618,2),..Enumerable.Repeat((byte)1,8),..N(id,2),..N(1,3),..N(x,1),..N(y,1)];
        byte[] Walk(int x,int y)=>[2,206,..N(x,1),..N(y,1),..N(0,1)];
        roaming.Apply(Actor(10,11));roaming.Apply(Feather(7,10,11));
        roaming.Apply([13,57,..N(80,1),..N(80,1),..N(859,2)]);
        roaming.Apply(Walk(22,11));
        Check(roaming.GroundItems.Any(i=>i.Id==7),"feather at exact server visibility boundary remains");
        roaming.Apply(Walk(23,11));
        Check(roaming.GroundItems.All(i=>i.Id!=7),"ordinary drop outside confirmed visibility is retired");
        Check(roaming.GroundItems.Single().IsQuestItem,"map-wide quest objects survive ordinary item pruning");
        roaming.Apply(Walk(10,11));
        Check(roaming.GroundItems.All(i=>i.Id!=7),"returning cannot resurrect an unrefreshed feather");
        roaming.Apply(Feather(7,10,11));
        Check(roaming.GroundItems.Any(i=>i.Id==7 && i.ItemId==618),"fresh appearance reintroduces reused drop identity");
        roaming.Apply(Actor(30,30));
        Check(roaming.GroundItems.All(i=>i.Id!=7),"authoritative position correction also retires stale drops");
        return checks;
    }
}
