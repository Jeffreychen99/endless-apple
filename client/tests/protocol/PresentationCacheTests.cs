using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class PresentationCacheTests
{
    public static int Run(string? root=null)
    {
        var checks=0;
        void Check(bool value,string why){if(!value)throw new Exception("Presentation cache: "+why);checks++;}
        IReadOnlyList<CharacterLayer> Direct(WorldActor actor,CharacterPose pose,int frame)=>pose switch
        {
            CharacterPose.Casting=>CharacterAppearance.Casting(actor),
            CharacterPose.Standing=>CharacterAppearance.Standing(actor),
            CharacterPose.Sitting=>CharacterAppearance.Sitting(actor),
            CharacterPose.ChairSitting=>CharacterAppearance.ChairSitting(actor),
            CharacterPose.Walking=>CharacterAppearance.Walking(actor,frame),
            _=>CharacterAppearance.Attacking(actor,frame,hasArtwork:_=>true),
        };
        var cache=new CharacterPoseCache(hasArtwork:_=>true);
        var actor=new WorldActor(1,"Fixture",4,5,0,0,0,1,0,100,100,[1,2,3,4,5]);
        foreach(var gender in new[]{0,1})foreach(var direction in new[]{0,1,2,3})
        foreach(var skin in new[]{0,15})foreach(var equipment in new int[][]{[],[1,2,3,4,5],[0,0,0,0,0]})
        foreach(var pose in Enum.GetValues<CharacterPose>())
        for(var frame=0;frame<(pose==CharacterPose.Walking?4:pose==CharacterPose.Attacking?2:1);frame++)
        {
            var sample=actor with {Gender=gender,Direction=direction,Skin=skin,Equipment=equipment};
            var layers=cache.Get(sample,pose,frame);
            Check(layers.SequenceEqual(Direct(sample,pose,frame)),"cached composition preserves every original layer");
            Check(ReferenceEquals(layers,cache.Get(sample with {Id=9,Name="Renamed",X=20,Y=30,Hp=10,Tp=5},pose,frame)),"runtime actor state does not rebuild appearance");
        }
        var original=cache.Get(actor,CharacterPose.Standing);
        foreach(var changed in new[]{actor with {HairStyle=2},actor with {HairColor=1},actor with {Skin=1},actor with {Gender=1},actor with {Direction=1}})
            Check(!ReferenceEquals(original,cache.Get(changed,CharacterPose.Standing)),"appearance fields invalidate cached layers");
        for(var slot=0;slot<5;slot++)
        {
            var equipment=actor.Equipment.ToArray();equipment[slot]++;
            Check(cache.Get(actor with {Equipment=equipment},CharacterPose.Standing).SequenceEqual(CharacterAppearance.Standing(actor with {Equipment=equipment})),"each equipment slot selects fresh composition");
        }
        var mutable=actor.Equipment.ToArray();var changing=actor with {Equipment=mutable};
        var before=cache.Get(changing,CharacterPose.Standing);mutable[3]++;
        Check(!ReferenceEquals(before,cache.Get(changing,CharacterPose.Standing)),"equipment keys snapshot values rather than array identity");
        var small=new CharacterPoseCache(capacity:2);
        var first=small.Get(actor,CharacterPose.Standing);small.Get(actor with {Direction=1},CharacterPose.Standing);small.Get(actor with {Direction=2},CharacterPose.Standing);
        Check(!ReferenceEquals(first,small.Get(actor,CharacterPose.Standing)),"bounded cache releases the oldest entry");
        try{((IList<CharacterLayer>)original)[0]=new(1,1,1,1,false);throw new Exception("mutable cached layers");}
        catch(NotSupportedException){checks++;}
        foreach(var (pose,frame) in new[]{(CharacterPose.Standing,1),(CharacterPose.Sitting,-1),(CharacterPose.Walking,4),(CharacterPose.Attacking,2),(CharacterPose.Casting,1)})
        {try{cache.Get(actor,pose,frame);throw new Exception("invalid frame accepted");}catch(ArgumentOutOfRangeException){checks++;}}

        var roster=new PlayerRoster();
        Check(!roster.Update([],1) && roster.Ordered.Count==0,"initial empty roster needs no rebuild");
        var other=actor with {Id=2,Name="Alpha"};var third=actor with {Id=3,Name="alpha"};
        Check(roster.Update([actor,third,other],1) && roster.Ordered.Select(e=>e.Id).SequenceEqual(new[]{2,3}),"exclude own player, sort names then identity");
        var rows=roster.Ordered;var moved=other with {X=99,Hp=1};
        Check(!roster.Update([third,moved,actor],1) && ReferenceEquals(rows,roster.Ordered),"movement and snapshot order preserve stable rows");
        Check(roster.TryGet(2,out var latest) && ReferenceEquals(latest,moved),"selection still resolves latest actor, never stale coordinates");
        Check(roster.Update([actor,other with {Name="Zeta"},third],1) && roster.Ordered[^1].Name=="Zeta","renaming rebuilds ordered rows");
        Check(roster.Update([actor,third],1) && !roster.TryGet(2,out _),"removed actors cannot be selected");
        Check(roster.Update([actor,third],3) && roster.Ordered.Single().Id==1,"own identity changes replace exclusions");
        Check(roster.Update([],3) && roster.Ordered.Count==0 && !roster.TryGet(1,out _),"clearing a scene releases old selections");
        if(root is not null)
        {
            var artwork=new WorldArtwork(root);
            bool Visible(CharacterLayer layer)=>artwork.Archive(layer.Archive).HasVisibleBitmap(layer.Graphic);
            var actual=new CharacterPoseCache(artwork.Items,Visible);
            var weaponIds=Enumerable.Range(1,artwork.Items.Count).Where(id=>artwork.Items.Find(id)?.Type==10)
                .Take(8).Concat(new[]{1065}).Distinct().ToArray();
            foreach(var weapon in weaponIds)foreach(var gender in new[]{0,1})foreach(var direction in new[]{0,1,2,3})
            foreach(var frame in new[]{0,1})
            {
                var sample=actor with {Gender=gender,Direction=direction,Equipment=[0,0,0,weapon,0]};
                Check(actual.Get(sample,CharacterPose.Attacking,frame).SequenceEqual(CharacterAppearance.Attacking(sample,frame,artwork.Items,Visible)),"original artwork visibility and fallback agree on cache miss/hit");
                Check(actual.Get(sample with {Hp=1},CharacterPose.Attacking,frame).SequenceEqual(CharacterAppearance.Attacking(sample,frame,artwork.Items,Visible)),"cached original weapon layers remain correct after actor update");
            }
        }
        return checks+CharacterSpriteRuleTests.Run(root);
    }
}
