using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class TileEffectTests
{
    public static int Run(string? root)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception("Tile effect: "+why);checks++;}
        byte[] Packet(params int[] values)=>[22,80,..values.Chunk(3).SelectMany(v=>(byte[])[..EoWire.Number(v[0],1),..EoWire.Number(v[1],1),..EoWire.Number(v[2],2)])];
        var valid=Packet(4,5,3,8,9,21);var decoded=WorldTileEffect.Parse(valid);
        Check(decoded.SequenceEqual(new[]{new WorldTileEffect(4,5,3),new WorldTileEffect(8,9,21)}),"current repeated X/Y/effect layout");
        Check(WorldTileEffect.Parse(Packet(0,249,64008)).Single()==new WorldTileEffect(0,249,64008),"coordinate/short boundaries");
        var session=new RechargedSession([255,255,2,8,9,..EoWire.Number(6,2),..EoWire.Number(7,2),..EoWire.Number(42,2),..EoWire.Number(1,3),4],12345,RechargedWireVersion.Current0458);
        Check(session.Decode(RechargedSession.Transform([19,12,..valid[2..]],6,true)).SequenceEqual(valid),"current raw19/12 normalizes to22/80");
        RechargedWorldState State()
        {
            var state=new RechargedWorldState(42){CutsceneEffectSound=id=>id==3?2:id==21?16:null};
            var actor=Enumerable.Repeat((byte)1,52).ToArray();EoWire.Number(42,2).CopyTo(actor,0);EoWire.Number(100,3).CopyTo(actor,18);EoWire.Number(100,3).CopyTo(actor,21);
            state.Apply([13,224,.."Preview"u8.ToArray(),255,..actor,255]);return state;
        }
        var state=State();var before=state.Player;var inventory=state.Inventory;var journal=state.QuestJournal;
        Check(state.Apply(valid) && state.WorldEffects.Select(e=>(e.EffectId,e.X,e.Y)).SequenceEqual(new[]{(3,4,5),(21,8,9)}),"validated batch enters presentation only");
        Check(ReferenceEquals(before,state.Player) && ReferenceEquals(inventory,state.Inventory) && ReferenceEquals(journal,state.QuestJournal) && state.GroundItems.Count==0,"no fabricated actor, vital, bag, quest or ground changes");
        var cues=state.TakeWorldEffectSoundCues();
        Check(cues.Select(c=>c.Id).SequenceEqual(new[]{2,16}) && cues[0].Gain==WorldSoundCue.DistanceGain(4,5,state.Player!.X,state.Player.Y) && cues[1].Gain==WorldSoundCue.DistanceGain(8,9,state.Player.X,state.Player.Y) && state.TakeWorldEffectSounds().Length==0,"effect sound retains source distance and drains once");
        Check(WorldSoundCue.DistanceGain(4,5,4,5)==1 && Math.Abs(WorldSoundCue.DistanceGain(5,5,4,5)-0.7943282f)<0.000001f && Math.Abs(WorldSoundCue.DistanceGain(9,10,4,5)-0.1f)<0.000001f,"desktop -2dB per Manhattan tile converted to linear amplitude");
        Check(WorldSoundCue.DistanceGain(-9,-10,-4,-5)==WorldSoundCue.DistanceGain(9,10,4,5) && WorldSoundCue.DistanceGain(int.MinValue,int.MinValue,int.MaxValue,int.MaxValue)==0 && WorldSoundCue.DistanceGain(50,0,0,0)==0,"distance is symmetric, bounded and overflow-safe");
        var existing=state.WorldEffects;
        foreach(var bad in Enumerable.Range(2,valid.Length-2).Where(length=>(length-2)%4!=0 || length==2).Select(length=>valid[..length])
            .Concat(new[]{Packet(250,4,3),Packet(4,252,3),Packet(4,5,0),[..valid,255],Packet(4,5,3,252,1,3)}))
        {
            Check(state.Apply(bad) && state.WorldEffectIssue is not null && state.WorldEffects.SequenceEqual(existing) && state.TakeWorldEffectSounds().Length==0,"malformed later record preserves previous visuals and queues no audio");
        }
        state.Apply(valid);Check(state.WorldEffectIssue is null && state.WorldEffects.Length==4,"new identical valid events remain distinct, no cross-packet deduplication");
        for(var i=0;i<70;i++)state.Apply(Packet(i%20,i/20,3));
        Check(state.WorldEffects.Length==64 && state.WorldEffects[0].X==6 && state.WorldEffects[^1].X==9 && state.TakeWorldEffectSounds().Length==32,"bounded recent effects and sound queue");
        var absent=new RechargedWorldState(42);Check(absent.Apply(valid) && absent.WorldEffects.Length==0,"no absent-player scene presentation");
        state.Apply([3,216,1]);
        Check(state.TransitionPending && state.WorldEffects.Length==0 && state.TakeWorldEffectSounds().Length==0,"transition clears old visuals/audio");
        state.Apply(valid);Check(state.WorldEffects.Length==0 && state.TakeWorldEffectSounds().Length==0,"source effects cannot leak across incomplete map entry");
        if(root is not null)
        {
            var art=new WorldArtwork(root);var map=new WorldMap("Effect fixture",9,9,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray());
            var camera=new WorldCamera(4,4,240,240);var normal=WorldRenderer.Render(map,root,[],camera,art);
            var effect=new WorldSceneEffect(3,4,4,Environment.TickCount64);var output=WorldRenderer.Render(map,root,[],camera,art,effects:[effect]);
            Check(!normal.Rgba.SequenceEqual(output.Rgba),"shared renderer presents ordinary world effects without a cutscene");
            Check(WorldRenderer.Render(map,root,[],camera,art,effects:[effect with {StartedMilliseconds=Environment.TickCount64-900}]).Rgba.SequenceEqual(normal.Rgba),"ordinary effects expire using original metadata");
        }
        return checks;
    }
}
