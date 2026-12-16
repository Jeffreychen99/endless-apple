using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class MapMechanismAudioTests
{
    public static int Run(string? assets)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        MapMechanism[] linked=[new(2,0,7,0,0,0,0,3),new(8,0,7,0,0,0,0,10),new(0,0,7,32,0,0,0,11),new(0,0,8,0,0,0,0,12)];
        var on=MapMechanismAudio.Receipt(linked,7,1,0,0);
        Check(on is {Id:10,Bank:WorldSoundBank.Switch},"last audible definition chooses override, not nearest or silent/unrelated definition");
        Check(on?.Gain==WorldSoundCue.DistanceGain(2,0,0,0),"linked switch gain follows nearest eligible location");
        Check(MapMechanismAudio.Receipt(linked,7,0,0,0)?.Id==2,"release always uses switch2");
        Check(MapMechanismAudio.Receipt(linked,7,2,0,0)?.Id==1,"non-one active value uses default activation cue");
        Check(MapMechanismAudio.Receipt([linked[0] with {Operand3=0}],7,1,0,0)?.Id==1,"default activation cue");
        Check(MapMechanismAudio.Receipt([linked[2]],7,1,0,0) is null,"silent metadata suppresses cue");
        Check(MapMechanismAudio.Receipt(linked,99,1,0,0) is null,"unknown ID silent");
        Check(MapMechanismAudio.Receipt([linked[0] with {X=50}],7,1,0,0) is null,"inaudible boundary silent");
        Check(MapMechanismAudio.Receipt([linked[0] with {X=49}],7,1,0,0) is {Gain:>0},"last audible tile");
        Check(WorldSceneSound.RelativePath(1,WorldSoundBank.Switch)=="sfx/switch/sfx001.wav","original bank path");
        if(assets is not null)foreach(var id in new[]{1,2,3,10,11,12})Check(File.Exists(Path.Combine(assets,WorldSceneSound.RelativePath(id,WorldSoundBank.Switch)!)),"original switch sound exists");
        Check(MapMechanismAudio.Countdown(linked,[7],0,0) is {Id:124,Gain:1,Bank:WorldSoundBank.Client},"countdown includes silent-activation location and uses client124");
        Check(MapMechanismAudio.Countdown(linked,[99],0,0) is null,"unrelated timer silent");
        if(assets is not null)Check(File.Exists(Path.Combine(assets,WorldSceneSound.RelativePath(124,WorldSoundBank.Client)!)),"original countdown cue exists");
        var switches=new WorldMapSwitches();
        byte[] Active(int id,int lifetime)=>[..EoWire.Number(id,1),..EoWire.Number(1,1),..EoWire.Number(0,1),..EoWire.Number(lifetime,2)];
        switches.ApplyMechanism(Active(7,1),150); // sixteen ticks, deadline1700; first cue200.
        Check(switches.TakeTimerSoundIds(199).Count==0,"no countdown cue before first decrement");
        Check(switches.TakeTimerSoundIds(200).SequenceEqual([7]),"first decrement reaches fifteen remaining ticks");
        Check(switches.TakeTimerSoundIds(200).Count==0 && switches.TakeTimerSoundIds(699).Count==0,"countdown cue exactly once");
        Check(switches.TakeTimerSoundIds(700).SequenceEqual([7]),"five ticks between cues");
        Check(switches.TakeTimerSoundIds(1700).SequenceEqual([7]),"missed ticks coalesced with final cue");
        Check(switches.ExpireMechanisms(1700) && switches.TakeTimerSoundIds(1800).Count==0,"reset produces no extra activation cue");
        switches.ApplyMechanism(Active(7,1),2000);switches.ApplyMechanism(Active(8,1),2000);
        Check(switches.TakeTimerSoundIds(2100).Order().SequenceEqual([7,8]),"simultaneous IDs combine into one cue admission");
        switches.ApplyMechanism(Active(7,1),2200);
        Check(switches.TakeTimerSoundIds(2300).SequenceEqual([7]),"renewed lifetime restarts countdown");
        switches.ApplyMechanism([..EoWire.Number(7,1),..EoWire.Number(0,1),..EoWire.Number(0,1)]);
        Check(!switches.TakeTimerSoundIds(2800).Contains(7),"deactivation cancels countdown");
        switches.EnterMap([]);Check(switches.TakeTimerSoundIds(4000).Count==0,"map entry clears old sounds");
        switches.ApplyMechanism(Active(7,1),5000);
        Check(switches.TakeTimerSoundIds(7000).Count==0,"long suspension does not replay expired cues");
        switches.ApplyMechanism(Active(7,4096),8000);
        Check(switches.TakeTimerSoundIds(9000).Count==0,"wrapped zero lifetime is untimed");
        return checks;
    }
}
