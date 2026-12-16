using Foundation;
namespace Endless.Apple.iOS;

/// <summary>Device preferences only; no account data or session ownership.</summary>
internal static class AudioSettings
{
    private static readonly NSUserDefaults store=NSUserDefaults.StandardUserDefaults;
    private static bool ReadBool(string key,bool fallback)=>store[key] is null?fallback:store.BoolForKey(key);
    private static float ReadVolume(string key,float fallback)
    {var value=store[key] is null?fallback:store.FloatForKey(key);return float.IsFinite(value)?Math.Clamp(value,0,1):fallback;}
    private static bool effects=ReadBool("audio.effects.enabled",true),music=ReadBool("audio.music.enabled",true);
#if MACCATALYST
    private const float DefaultMusicVolume=.30f;
    private const string NpcSoundsKey="audio.npc.steps.enabled",InstrumentKey="audio.instruments.enabled",
        PersonalAlertKey="audio.personal-alert.enabled",GuildAlertKey="audio.guild-alert.enabled";
    private static bool npcSounds=ReadBool(NpcSoundsKey,true),instruments=ReadBool(InstrumentKey,true),
        personalAlert=ReadBool(PersonalAlertKey,true),guildAlert=ReadBool(GuildAlertKey,true);
    private static void SetEnabled(ref bool field,bool value,string key)
    {
        if(value==field)return;
        Volatile.Write(ref field,value);store.SetBool(value,key);Changed?.Invoke();
    }
    internal static bool NpcSoundsEnabled {get=>Volatile.Read(ref npcSounds);set=>SetEnabled(ref npcSounds,value,NpcSoundsKey);}
    internal static bool InstrumentsEnabled {get=>Volatile.Read(ref instruments);set=>SetEnabled(ref instruments,value,InstrumentKey);}
    internal static bool PersonalAlertEnabled {get=>Volatile.Read(ref personalAlert);set=>SetEnabled(ref personalAlert,value,PersonalAlertKey);}
    internal static bool GuildAlertEnabled {get=>Volatile.Read(ref guildAlert);set=>SetEnabled(ref guildAlert,value,GuildAlertKey);}
#else
    private const float DefaultMusicVolume=.35f;
    internal static bool NpcSoundsEnabled=>true;
#endif
    private static float effectsVolume=ReadVolume("audio.effects.volume",.75f),musicVolume=ReadVolume("audio.music.volume",DefaultMusicVolume);
    internal static event Action? Changed;
    public static bool EffectsEnabled {get=>Volatile.Read(ref effects);set{if(value==effects)return;Volatile.Write(ref effects,value);store.SetBool(value,"audio.effects.enabled");Changed?.Invoke();}}
    public static bool MusicEnabled {get=>Volatile.Read(ref music);set{if(value==music)return;Volatile.Write(ref music,value);store.SetBool(value,"audio.music.enabled");Changed?.Invoke();}}
    public static float EffectsVolume {get=>Volatile.Read(ref effectsVolume);set{value=float.IsFinite(value)?Math.Clamp(value,0,1):.75f;if(value==effectsVolume)return;Volatile.Write(ref effectsVolume,value);store.SetFloat(value,"audio.effects.volume");Changed?.Invoke();}}
    public static float MusicVolume {get=>Volatile.Read(ref musicVolume);set{value=float.IsFinite(value)?Math.Clamp(value,0,1):DefaultMusicVolume;if(value==musicVolume)return;Volatile.Write(ref musicVolume,value);store.SetFloat(value,"audio.music.volume");Changed?.Invoke();}}
}
