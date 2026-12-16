using Endless.Apple.Protocol;
using Endless.Apple.World;
namespace Endless.Apple.iOS;

/// <summary>Session-owned audio players and cue draining, independent of login and HUD controls.</summary>
internal sealed class WorldSessionAudio:IDisposable
{
    internal SceneSoundPlayer Sounds {get;}
    internal MapMusicPlayer Music {get;}
    internal MapAmbientLoopPlayer? Loops {get;}
    private int generation;
    private WeatherSoundCadence rain;
    internal void TickWeather(RechargedWorldState world,bool active)
    {
        if(Loops is null || !active || !world.Entered || world.TransitionPending)return;
        var weather=world.Weather;
        var now=Environment.TickCount64;
        if(rain.Sample(weather,true,now) is {} cue)Sounds.Play(cue);
        if(rain.SampleThunder(weather,true,now,Random.Shared) is {} thunder)Sounds.Play(thunder);

    }
    internal WorldSessionAudio(string root,int sceneGeneration,bool desktop=false)
    {Sounds=new(root);Music=new(root);Loops=desktop?new(root):null;generation=sceneGeneration;}
    internal void Drain(RechargedWorldState world,bool active)
    {
        if(generation!=world.CutsceneSoundGeneration)
        {generation=world.CutsceneSoundGeneration;Sounds.Stop();}
        var soundCues=world.TakeCutsceneSounds();
        var clientCues=world.TakeCutsceneClientSounds();
        var effectCues=world.TakeCutsceneEffectSoundCues();
        var worldEffectCues=world.TakeWorldEffectSoundCues();
        var itemCues=world.TakeItemSounds();
        var gameplayCues=world.TakeGameplaySounds();
        var notes=world.TakeInstrumentSounds();
        var controlCues=world.TakeControlSoundCues();
        var mechanismCues=world.TakeMechanismSoundCues();
        var npcStepCues=world.TakeNpcStepSoundCues();
        var npcDeathCues=world.TakeNpcDeathSoundCues();
        var npcAttackCues=world.TakeNpcAttackSoundCues();
        var chatAlerts=world.TakeChatAlertSounds();
        if(active && Loops is not null && chatAlerts.Length>0)Sounds.Play(chatAlerts);
        if(active){Sounds.Play(mechanismCues);Sounds.Play(notes);Sounds.Play(npcAttackCues);Sounds.Play(npcDeathCues,WorldSoundBank.Died);Sounds.Play(npcStepCues,WorldSoundBank.Walk);Sounds.Play(controlCues);Sounds.Play(soundCues);Sounds.Play(clientCues,WorldSoundBank.Client);Sounds.Play(effectCues,WorldSoundBank.Effect);Sounds.Play(worldEffectCues);Sounds.Play(itemCues);Sounds.Play(gameplayCues,WorldSoundBank.Client);}
    }
    public void Dispose(){Loops?.Dispose();Sounds.Dispose();Music.Dispose();}
}
