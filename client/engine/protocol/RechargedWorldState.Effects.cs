namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    // Keep at most64 recent visual identities. Expired frames are omitted by
    // the original metadata timeline; never treat this as game/entity state.
    private readonly List<WorldSceneEffect> worldEffects=[];
    private readonly Queue<WorldSoundCue> worldEffectSounds=[];
    public string? WorldEffectIssue {get;private set;}
    public int[] TakeWorldEffectSounds()=>TakeWorldEffectSoundCues().Select(cue=>cue.Id).ToArray();
    public WorldSoundCue[] TakeWorldEffectSoundCues()=>QueueSnapshot.Drain(worldEffectSounds);
    private void QueueWorldEffectSound(int sound,int x,int y,WorldSoundBank bank=WorldSoundBank.Effect)
    {
        if(sound is <1 or >999 || worldEffectSounds.Count>=32 || Player is not {} listener)return;
        worldEffectSounds.Enqueue(new(sound,WorldSoundCue.DistanceGain(x,y,listener.X,listener.Y)){Bank=bank});
    }
    private void ClearWorldEffects(){worldEffects.Clear();ClearTerrainMarks();rangedTraces.Clear();rangedTraceSnapshot=null;controlSounds.Clear();lifeDeathNotices.Clear();ClearNpcSounds();mechanismSounds.Clear();gameplaySounds.Clear();playerEffects.Clear();ClearPlayerVisibilityChanges();npcEffects.Clear();worldEffectSounds.Clear();WorldEffectIssue=null;}
    // Windows 52c285 handles raw27/70: bank1, ID2, optional X/Y and pitch.
    private bool ApplyServerSound(ReadOnlySpan<byte> data)
    {
        if(data.Length is not (3 or 5 or 6) || TransitionPending || Player is not {} listener || worldEffectSounds.Count>=32)return true;
        try
        {
            WorldSoundBank? bank=EoWire.Number(data[..1]) switch
            {
                0=>WorldSoundBank.Client,1=>WorldSoundBank.Custom,2=>WorldSoundBank.Npc,
                3=>WorldSoundBank.Effect,4=>WorldSoundBank.Voice,_=>null
            };
            var id=EoWire.Number(data.Slice(1,2));
            if(bank is null || id is <1 or >999)return true;
            float gain=1;int frequency=0;
            if(data.Length>=5)
            {
                var x=EoWire.Number(data.Slice(3,1));var y=EoWire.Number(data.Slice(4,1));
                if(x>249 || y>249)return true;
                gain=WorldSoundCue.DistanceGain(x,y,listener.X,listener.Y);
                if(data.Length==6)
                {
                    var pitch=EoWire.Number(data[5..]);
                    if(pitch>0)frequency=22000+pitch*100;
                }
            }
            if(gain>0)worldEffectSounds.Enqueue(new(id,gain){Bank=bank.Value,Frequency=frequency});
        }
        catch(InvalidDataException){} // Audio metadata is optional.
        return true;
    }
    private bool ApplyTileEffects(ReadOnlySpan<byte> packet)
    {
        IReadOnlyList<WorldTileEffect> effects;
        try{effects=WorldTileEffect.Parse(packet);}
        catch(InvalidDataException){WorldEffectIssue="An unsupported visual effect was skipped.";return true;}
        if(TransitionPending || Player is null)return true;
        var now=NowMilliseconds;
        foreach(var effect in effects)
        {
            if(worldEffects.Count>=64)worldEffects.RemoveAt(0);
            worldEffects.Add(new(effect.EffectId,effect.X,effect.Y,now));
            if(CutsceneEffectSound?.Invoke(effect.EffectId) is int sound)QueueWorldEffectSound(sound,effect.X,effect.Y);
        }
        WorldEffectIssue=null;return true;
    }
}
