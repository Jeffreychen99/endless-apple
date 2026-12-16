using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class PlayerEffectTests
{
    private static byte[] N(int n,int width)=>EoWire.Number(n,width);
    private static byte[] Packet(params (int Player,int Effect)[] entries)=>[21,80,..entries.SelectMany(e=>(byte[])[..N(e.Player,2),..N(e.Effect,2)])];
    private static byte[] Actor(int id,string name="Preview",int hp=100)
    {
        var body=Enumerable.Repeat((byte)1,52).ToArray();N(id,2).CopyTo(body,0);N(100,3).CopyTo(body,18);N(hp,3).CopyTo(body,21);
        return [13,224,..System.Text.Encoding.Latin1.GetBytes(name),255,..body,255];
    }
    public static int Run(string? root)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception("Player effects: "+why);checks++;}
        var packet=Packet((42,3),(43,21));
        Check(WorldPlayerEffectNotice.Parse(packet).SequenceEqual(new[]{new WorldPlayerEffectNotice(42,3),new WorldPlayerEffectNotice(43,21)}),"exact repeated player/effect shorts without separators");
        Check(WorldPlayerEffectNotice.Parse(Packet((64008,64008))).Single() is {PlayerId:64008,EffectId:64008},"full short identities");
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        Check(session.Decode(RechargedSession.Transform([18,12,..packet[2..]],6,true)).SequenceEqual(packet),"raw18/12 normalizes independently from tile effects");
        var state=new RechargedWorldState(42){WorldEffectDuration=id=>id==3?5000:id==21?9000:null,CutsceneEffectSound=id=>id==3?2:id==21?16:null};
        state.Apply(Actor(42));state.Apply(Actor(43,"Friend"));var own=state.Player;var bag=state.Inventory;var quests=state.QuestJournal;
        Check(state.Apply(packet) && state.PlayerEffects.Select(e=>(e.PlayerId,e.EffectId)).SequenceEqual(new[]{(42,3),(43,21)}),"known own/remote actors receive separate visual effects");
        Check(ReferenceEquals(own,state.Player) && ReferenceEquals(bag,state.Inventory) && ReferenceEquals(quests,state.QuestJournal) && state.WorldEffects.Length==0,"effect cannot invent HP, costs, quests, inventory or tile effects");
        var cues=state.TakeWorldEffectSoundCues();
        Check(cues.Select(c=>c.Id).SequenceEqual(new[]{2,16}) && cues.All(c=>c.Gain==1) && state.TakeWorldEffectSounds().Length==0,"co-located player sounds retain full gain and drain once");
        var before=state.PlayerEffects;
        foreach(var bad in new byte[][]{packet[..2],packet[..3],packet[..4],packet[..5],packet[..7],packet[..9],[..packet,255],Packet((42,3),(43,0)),Packet((42,3),(0,21)),Packet(Enumerable.Repeat((42,3),65).ToArray())})
            Check(state.Apply(bad) && state.WorldEffectIssue is not null && state.PlayerEffects.SequenceEqual(before) && state.TakeWorldEffectSounds().Length==0,"malformed later record preserves all prior effects and queues no sound");
        state.Apply(Packet((99,3),(42,64008)));Check(state.PlayerEffects.SequenceEqual(before) && state.TakeWorldEffectSounds().Length==0 && state.WorldEffectIssue is null,"unknown actor or missing metadata is skipped without materialization or replay");
        state.Apply(Packet((42,3),(42,21),(43,21),(43,3)));
        Check(state.PlayerEffects.Length==4 && state.PlayerEffects.Count(e=>e.PlayerId==42)==2 && state.PlayerEffects.Count(e=>e.PlayerId==43)==2,"at most two simultaneous original effects per player");
        Check(state.TakeWorldEffectSounds().SequenceEqual(new[]{2,16}),"discarded third effects cannot start phantom audio");
        var friendEffect=state.PlayerEffects.First(e=>e.PlayerId==43);
        state.Apply([21,206,..N(43,2),..N(3,1),..N(1,1),..N(0,1)]);state.Apply(Actor(43,"Friend"));
        Check(state.PlayerEffects.Contains(friendEffect),"movement and ordinary appearance preserve the same attached effect instance");
        state.Apply([2,206,1,1,2,..N(42,2),255,255]);state.Apply(Actor(43,"Friend"));
        Check(state.PlayerEffects.All(e=>e.PlayerId==42),"removed/reused player identity cannot inherit old visuals");
        state.Apply(Packet((43,21)));state.Apply(Actor(43,"Replacement"));Check(state.PlayerEffects.All(e=>e.PlayerId==42),"changed name/presence discards the old effect");
        state.Apply(Packet((99,3)));state.Apply(Actor(99,"Late"));Check(state.PlayerEffects.All(e=>e.PlayerId!=99),"late appearance does not replay an effect received for an unknown actor");
        for(var id=100;id<150;id++){state.Apply(Actor(id,"Crowd"));state.Apply(Packet((id,3),(id,21)));}
        Check(state.PlayerEffects.Length==64 && state.TakeWorldEffectSounds().Length==32,"global visuals and sound queue remain bounded");
        state.Apply([3,216,1]);Check(state.PlayerEffects.Length==0 && state.TakeWorldEffectSounds().Length==0,"map transition clears effects and pending audio");
        state.Apply(packet);Check(state.PlayerEffects.Length==0,"no source effect leaks into incomplete map entry");
        var absent=new RechargedWorldState(42){WorldEffectDuration=_=>100};absent.Apply(packet);Check(absent.PlayerEffects.Length==0,"no absent-player presentation");
        foreach(var duration in new long?[]{null,0,-1,6_400_001})
        {var invalid=new RechargedWorldState(42){WorldEffectDuration=_=>duration};invalid.Apply(Actor(42));invalid.Apply(Packet((42,3)));Check(invalid.PlayerEffects.Length==0,"unbounded or unknown metadata cannot retain a stuck effect");}
        var expires=new RechargedWorldState(42){WorldEffectDuration=_=>1};expires.Apply(Actor(42));expires.Apply(Packet((42,3),(42,3)));
        Thread.Sleep(10);Check(expires.PlayerEffects.Length==0,"metadata expiry frees both original effect slots");
        expires.WorldEffectDuration=_=>5000;expires.Apply(Packet((42,21)));Check(expires.PlayerEffects.Single().EffectId==21,"a new effect can start after expired slots are pruned");
        if(root is not null)
        {
            var art=new WorldArtwork(root);var map=new WorldMap("Effect fixture",9,9,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray());
            var camera=new WorldCamera(4,4,240,240);var actor=new WorldActor(42,"Preview",4,4,0,0,0,1,0,100,100,new int[9]);
            var normal=WorldRenderer.Render(map,root,[actor],camera,art);var picking=new WorldPicking();var ordinaryPicking=new WorldPicking();
            WorldRenderer.Render(map,root,[actor],camera,art,picking:ordinaryPicking);
            foreach(var id in new[]{3,21,53})
            {
                var definition=art.Effects.Find(id)!;Check(definition.DurationMilliseconds>0,"original metadata supplies a bounded lifetime");
                var effect=new WorldPlayerEffect(42,id,Environment.TickCount64,definition.DurationMilliseconds);
                var output=WorldRenderer.Render(map,root,[actor],camera,art,picking:picking,playerEffects:[effect]);
                Check(!normal.Rgba.SequenceEqual(output.Rgba),"original attached effect is visible over the ordinary actor");
                Check(Enumerable.Range(0,80).All(y=>Enumerable.Range(0,80).All(x=>picking.ActorAt(x*3,y*3)==ordinaryPicking.ActorAt(x*3,y*3))),"effect pixels do not change the actor's picking footprint");
                Check(WorldRenderer.Render(map,root,[actor],camera,art,playerEffects:[effect with {StartedMilliseconds=Environment.TickCount64-definition.DurationMilliseconds-1}]).Rgba.SequenceEqual(normal.Rgba),"expired effects leave no original pixels");
                Check(WorldRenderer.Render(map,root,[actor],camera,art,playerEffects:[effect with {PlayerId=99}]).Rgba.SequenceEqual(normal.Rgba),"unknown render actor cannot create a floating effect");
            }
            var motion=new WorldMotion();motion.Update([(false,42,3,4)],0);motion.Update([(false,42,4,4)],1);
            var animated=new WorldPlayerEffect(42,3,Environment.TickCount64,art.Effects.Find(3)!.DurationMilliseconds);
            var moving=WorldRenderer.Render(map,root,[actor],camera,art,motion:motion,seconds:1.125,playerEffects:[animated]);
            var settled=WorldRenderer.Render(map,root,[actor],camera,art,motion:motion,seconds:2,playerEffects:[animated]);
            Check(!moving.Rgba.SequenceEqual(settled.Rgba),"attached effects share the player's interpolated scene position");
        }
        return checks;
    }
}
