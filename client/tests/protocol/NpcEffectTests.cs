using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class NpcEffectTests
{
    private static byte[] N(int n,int width)=>EoWire.Number(n,width);
    private static byte[] Packet(params (int Npc,int Effect)[] entries)=>[251,220,..entries.SelectMany(e=>(byte[])[..N(e.Npc,2),..N(e.Effect,2)])];
    private static byte[] Npc(int id,int definition=1,int x=4,int y=4)=>[13,220,..N(id,2),..N(definition,2),..N(x,1),..N(y,1),1,255];
    private static byte[] Actor()
    {
        var body=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(body,0);N(100,3).CopyTo(body,18);N(100,3).CopyTo(body,21);
        return [13,224,.."Preview"u8.ToArray(),255,..body,255];
    }
    public static int Run(string? root)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception("NPC effects: "+why);checks++;}
        var packet=Packet((0,3),(64008,21));
        Check(WorldNpcEffectNotice.Parse(packet).SequenceEqual(new[]{new WorldNpcEffectNotice(0,3),new WorldNpcEffectNotice(64008,21)}),"opaque zero/full-short NPC keys and repeated effect shorts");
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        Check(session.Decode(RechargedSession.Transform([48,45,..packet[2..]],6,true)).SequenceEqual(packet),"raw48/45 gets an incoming family-scoped adapter");
        foreach(var family in new byte[]{12,13,49,80})
        {
            var other=session.Decode(RechargedSession.Transform([48,family,..packet[2..]],6,true));
            Check(other[0]==255 && other[1]==255,"raw48 never aliases unrelated family handlers");
        }
        var state=new RechargedWorldState(42){WorldEffectDuration=id=>id==3?5000:id==21?9000:null,CutsceneEffectSound=id=>id==3?2:id==21?16:null};
        state.Apply(Actor());state.Apply(Npc(0));state.Apply(Npc(64008));var own=state.Player;var bag=state.Inventory;var quests=state.QuestJournal;var npcs=state.Npcs.ToArray();
        Check(state.Apply(packet) && state.NpcEffects.Select(e=>(e.NpcId,e.EffectId)).SequenceEqual(new[]{(0,3),(64008,21)}),"known NPCs receive independent effects");
        Check(ReferenceEquals(own,state.Player) && ReferenceEquals(bag,state.Inventory) && ReferenceEquals(quests,state.QuestJournal) && state.Npcs.SequenceEqual(npcs) && state.WorldEffects.Length==0 && state.PlayerEffects.Length==0,"effects cannot invent health, damage, rewards or other effect targets");
        var cues=state.TakeWorldEffectSoundCues();
        Check(cues.Length==1 && cues[0].Id==2 && cues[0].Gain==WorldSoundCue.DistanceGain(4,4,state.Player!.X,state.Player.Y) && state.TakeWorldEffectSounds().Length==0,"only first record sounds once with NPC distance");
        var before=state.NpcEffects;
        foreach(var bad in new byte[][]{packet[..2],packet[..3],packet[..4],packet[..5],packet[..7],packet[..9],[..packet,255],Packet(Enumerable.Repeat((0,3),65).ToArray())})
            Check(state.Apply(bad) && state.WorldEffectIssue is not null && state.NpcEffects.SequenceEqual(before) && state.TakeWorldEffectSounds().Length==0,"truncated or unbounded batch is atomic and isolated");
        state.Apply(Packet((99,3),(0,21),(64008,3)));
        Check(state.NpcEffects.Length==4 && state.TakeWorldEffectSounds().Length==0,"unknown first record does not transfer its sound permission to later records");
        state.Apply(Packet((0,3)));Check(state.NpcEffects.Length==4 && state.TakeWorldEffectSounds().Length==0,"third simultaneous effect cannot create phantom sound");
        var retained=state.NpcEffects.First(e=>e.NpcId==0);
        state.Apply([21,220,..N(0,2),..N(5,1),..N(4,1),..N(3,1)]);state.Apply(Npc(0));
        Check(state.NpcEffects.Contains(retained),"movement and same-definition appearance retain a presence-local effect");
        state.Apply([27,220,..N(0,2)]);state.Apply(Npc(0));Check(state.NpcEffects.All(e=>e.NpcId!=0),"immediate remove/reuse cannot inherit effects even in the same millisecond");
        state.Apply(Packet((0,3)));state.Apply(Npc(0,2));Check(state.NpcEffects.All(e=>e.NpcId!=0),"changed definition invalidates old presence");
        state.Apply(Packet((0,3)));state.Apply([2,206,1,1,3,255,255]);state.Apply(Npc(0,2));Check(state.NpcEffects.Length==0,"authoritative visibility removal clears old effects before ID reuse");
        state.TakeWorldEffectSounds();state.Apply(Packet((99,3)));state.Apply(Npc(99));Check(state.NpcEffects.Length==0,"late appearance does not replay an absent NPC effect");
        state.Apply(Packet((0,3)));
        state.Apply([35,220,..N(0,2),1,3,..N(0,2),1,2,..N(0,4),1]);
        Check(state.Npcs.First(n=>n.Id==0).DiedMilliseconds is not null,"authoritative NPC death retained briefly for rendering");
        state.Apply(Npc(0,2));Check(state.NpcEffects.Length==0,"replacement appearance after death cannot inherit effects");
        state.TakeWorldEffectSounds();
        state.Apply(Packet((99,0),(0,3)));Check(state.NpcEffects.Single().NpcId==0 && state.TakeWorldEffectSounds().Length==0,"original nonpositive effect is skipped without making later records audible");
        state.Apply([27,220,..N(0,2)]);state.Apply(Packet((99,64008),(99,3)));Check(state.NpcEffects.Single().NpcId==99 && state.TakeWorldEffectSounds().Length==0,"unknown first metadata does not make later metadata sound");
        for(var id=100;id<150;id++){state.Apply(Npc(id));state.Apply(Packet((id,3),(id,21)));}
        Check(state.NpcEffects.Length==64 && state.TakeWorldEffectSounds().Length==32,"global visual and audio limits are bounded");
        state.Apply([3,216,1]);Check(state.NpcEffects.Length==0 && state.TakeWorldEffectSounds().Length==0,"scene change clears all NPC effects and pending audio");
        state.Apply(Npc(0));state.Apply(packet);Check(state.NpcEffects.Length==0,"no effect appears during incomplete map entry");
        foreach(var duration in new long?[]{null,0,-1,6_400_001})
        {var invalid=new RechargedWorldState(42){WorldEffectDuration=_=>duration};invalid.Apply(Actor());invalid.Apply(Npc(0));invalid.Apply(Packet((0,3)));Check(invalid.NpcEffects.Length==0,"unknown/unbounded metadata cannot retain a stuck effect");}
        var expires=new RechargedWorldState(42){WorldEffectDuration=_=>1};expires.Apply(Actor());expires.Apply(Npc(0));expires.Apply(Packet((0,3),(0,3)));
        Thread.Sleep(10);Check(expires.NpcEffects.Length==0,"metadata expiry frees both effect slots");
        expires.WorldEffectDuration=_=>5000;expires.Apply(Packet((0,21)));Check(expires.NpcEffects.Single().EffectId==21,"new effects can follow expiry");
        if(root is not null)
        {
            var art=new WorldArtwork(root);var map=new WorldMap("Effect fixture",9,9,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray());var camera=new WorldCamera(4,4,300,300);
            var candidates=Enumerable.Range(1,art.Npcs.Count).Where(id=>art.Npcs.Graphic(id)>0 && art.Archive(24).HasVisibleBitmap((art.Npcs.Graphic(id)-1)*40+1));
            var small=candidates.OrderBy(id=>art.Archive(24).Bitmap((art.Npcs.Graphic(id)-1)*40+1).Height).First();
            var tall=candidates.OrderBy(id=>Math.Abs(art.Archive(24).Bitmap((art.Npcs.Graphic(id)-1)*40+1).Height-100)).First();
            foreach(var definition in new[]{small,tall})
            foreach(var direction in new[]{0,2})
            {
                var npc=new WorldNpc(0,definition,4,4,direction);var ordinaryPicking=new WorldPicking();
                var normal=WorldRenderer.Render(map,root,camera:camera,artwork:art,npcs:[npc],picking:ordinaryPicking);
                foreach(var id in new[]{3,21,53})
                {
                    var effect=new WorldNpcEffect(0,definition,id,Environment.TickCount64,art.Effects.Find(id)!.DurationMilliseconds);var picking=new WorldPicking();
                    var output=WorldRenderer.Render(map,root,camera:camera,artwork:art,npcs:[npc],picking:picking,npcEffects:[effect]);
                    Check(!normal.Rgba.SequenceEqual(output.Rgba),"original effect layers render on small/tall, front/rear NPCs");
                    Check(Enumerable.Range(0,100).All(y=>Enumerable.Range(0,100).All(x=>picking.ActorAt(x*3,y*3)==ordinaryPicking.ActorAt(x*3,y*3))),"effect pixels cannot enlarge NPC picking footprint");
                    Check(WorldRenderer.Render(map,root,camera:camera,artwork:art,npcs:[npc],npcEffects:[effect with {StartedMilliseconds=Environment.TickCount64-effect.DurationMilliseconds-1}]).Rgba.SequenceEqual(normal.Rgba),"expired effect leaves ordinary NPC pixels");
                    Check(WorldRenderer.Render(map,root,camera:camera,artwork:art,npcs:[npc],npcEffects:[effect with {DefinitionId=64008}]).Rgba.SequenceEqual(normal.Rgba),"stale definition cannot draw an attachment");
                }
                var motion=new WorldMotion();motion.Update([(true,0,3,4)],0);motion.Update([(true,0,4,4)],1);
                var moving=new WorldNpcEffect(0,definition,3,Environment.TickCount64,art.Effects.Find(3)!.DurationMilliseconds);
                Check(!WorldRenderer.Render(map,root,camera:camera,artwork:art,npcs:[npc],motion:motion,seconds:1.125,npcEffects:[moving]).Rgba.SequenceEqual(WorldRenderer.Render(map,root,camera:camera,artwork:art,npcs:[npc],motion:motion,seconds:2,npcEffects:[moving]).Rgba),"NPC attachment follows interpolated movement");
            }
        }
        return checks;
    }
}
