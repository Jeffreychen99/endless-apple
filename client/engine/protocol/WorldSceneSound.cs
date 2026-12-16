namespace Endless.Apple.Protocol;

/// <summary>Current scene kind21 uses the custom WAV bank, not classic SFX IDs.</summary>
public enum WorldSoundBank { Custom,Client,Effect,Control,Walk,Died,Attack,Instrument,Switch,Loop,Weather,PersonalAlert,GuildAlert,Footstep,Npc,Voice }
public static class WorldSceneSound
{
    public static string? RelativePath(int id,WorldSoundBank bank=WorldSoundBank.Custom,int variant=1)=>id is >=1 and <=999?bank switch
    {WorldSoundBank.Weather when id==7 && variant is >=0 and <=3=>$"sfx/weather/sfx007-{variant}.wav",WorldSoundBank.Loop=>$"sfx/loops/sfx{id:000}.wav",WorldSoundBank.Switch=>$"sfx/switch/sfx{id:000}.wav",WorldSoundBank.Instrument when id<=8=>$"sfx/instr/ifx{id:000}.wav",WorldSoundBank.Attack=>$"sfx/attack/sfx{id:000}.wav",WorldSoundBank.Died=>$"sfx/died/sfx{id:000}.wav",WorldSoundBank.Walk=>$"sfx/walk/sfx{id:000}.wav",WorldSoundBank.Footstep=>$"sfx/fstep/sfx{id:000}.wav",WorldSoundBank.Npc=>$"sfx/npc/sfx{id:000}.wav",WorldSoundBank.Voice=>$"sfx/voice/sfx{id:000}.wav",WorldSoundBank.Custom=>$"sfx/custom/sfx{id:000}.wav",WorldSoundBank.Client or WorldSoundBank.PersonalAlert or WorldSoundBank.GuildAlert=>$"sfx/client/sfx{id:000}.wav",WorldSoundBank.Effect=>$"sfx/effect/efx{id:000}.wav",WorldSoundBank.Control when variant is >=1 and <=4=>$"sfx/ctrl/sfx{id:000}-{variant}.wav",_=>null}:null;
}

/// <summary>One-shot gain captured at admission, independent of the user's volume slider.</summary>
public readonly record struct WorldSoundCue(int Id,float Gain)
{
    public int Variant {get;init;}=1;
    public int Frequency {get;init;}
    public WorldSoundBank Bank {get;init;}=WorldSoundBank.Custom;
    // Current43103c returns -200 hundredths of a decibel per Manhattan tile;
    // 430682 applies it through TDx_SoundBuffer.FSetVolume (6a41e8).
    public static float DistanceGain(int x,int y,int listenerX,int listenerY)
    {
        var distance=Math.Abs((long)x-listenerX)+Math.Abs((long)y-listenerY);
        return distance>=50?0:(float)Math.Pow(10,-distance/10.0);
    }
}
