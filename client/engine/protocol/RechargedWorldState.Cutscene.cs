namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    public Func<int,WorldCutsceneScript>? LoadCutscene {get;set;}
    public Func<int,int?>? CutsceneNpcDefinition {get;set;}
    public Func<int,int?>? CutsceneNpcInstanceId {get;set;}
    public Func<int,int?>? CutsceneEffectSound {get;set;}
    private WorldCutscene? cutscene;
    private readonly WorldAmbientGroups ambientGroups=new();
    public IReadOnlySet<int> EnabledAmbientGroups=>ambientGroups.Enabled;
    private bool cutsceneInterruptedForCombat;
    public int CutsceneSoundGeneration {get;private set;}
    public int[] TakeCutsceneSounds()
    {
        var pending=cutscene?.TakeSounds()??[];
        return cutsceneInterruptedForCombat?[]:pending;
    }
    public int[] TakeCutsceneClientSounds()
    {var pending=cutscene?.TakeClientSounds()??[];return cutsceneInterruptedForCombat?[]:pending;}
    public int[] TakeCutsceneEffectSounds()=>TakeCutsceneEffectSoundCues().Select(cue=>cue.Id).ToArray();
    public WorldSoundCue[] TakeCutsceneEffectSoundCues()
    {var pending=cutscene?.TakeEffectSoundCues()??[];return cutsceneInterruptedForCombat?[]:pending;}
    public CutscenePresentation? Cutscene=>cutsceneInterruptedForCombat?null:cutscene?.Snapshot();
    public RechargedServerNotice? CutsceneWarning {get;private set;}
    public string? CutsceneIssue {get;private set;}
    public bool CutsceneInputLocked=>cutscene?.Playing==true && !cutsceneInterruptedForCombat || (cutscene is null && CutsceneIssue is not null);
    // Showtime27 requires walking away from the entry and following the magician.
    // Live server confirmation: movement during playback advances quest42 to stage7.
    // Other gestures and other scenes retain the normal lock.
    private bool CutsceneAllowsWalking=>cutscene is {Id:27,Playing:true,AwaitingReadiness:false} && !cutsceneInterruptedForCombat;
    public bool CutsceneMovementLocked=>CutsceneInputLocked && !CutsceneAllowsWalking;
    private bool ApplyCutscene(ReadOnlySpan<byte> packet)
    {
        if(packet.Length is <4 or >5)throw new InvalidDataException("Invalid scene start.");
        var id=EoWire.Number(packet.Slice(2,2));
        if(id==0){CutsceneWarning=null;CutsceneSoundGeneration++;cutscene?.Stop();cutsceneInterruptedForCombat=false;CutsceneIssue=null;return true;}
        if(cutscene is {Playing:true} current && current.Id==id)return true;
        CancelMovementIntent();Harvest.Cancel();DismissDialogue();DismissShop();
        CutsceneSoundGeneration++;cutscene=null;cutsceneInterruptedForCombat=false;CutsceneIssue=null;CutsceneWarning=null;
        try
        {
            var script=LoadCutscene?.Invoke(id)??throw new InvalidDataException("Scene assets unavailable.");
            cutscene=new(script,CutsceneNpcDefinition??(_=>null),packet.Length>4,NowMilliseconds,CutsceneEffectSound,switches.Set,ambientGroups.Set,
                DesktopActorTiming?npc=>{if(!cutsceneInterruptedForCombat)NpcAttackSound(npc);}:null,
                DesktopActorTiming?message=>{if(!cutsceneInterruptedForCombat)CutsceneWarning=new("Warning",message,0);}:null,
                CutsceneNpcInstanceId,npc=>npcs[npc.Id]=npc,id=>npcs.Remove(id));
        }
        catch(Exception e) when(e is IOException or InvalidDataException or ArgumentException)
        {CutsceneIssue="This scene could not be loaded. Reconnect to retry.";}
        return true;
    }
    private void ClearCutscene(){CutsceneWarning=null;ClearWorldEffects();itemSounds.Clear();CutsceneSoundGeneration++;cutscene=null;cutsceneInterruptedForCombat=false;CutsceneIssue=null;}
    private void ReleaseCutsceneForCombat()
    {
        // Server combat is authoritative even while local scene playback continues.
        // Hide its presentation and restore controls, but still acknowledge only at natural completion.
        if(cutscene is {Playing:true}){if(!cutsceneInterruptedForCombat)CutsceneSoundGeneration++;cutsceneInterruptedForCombat=true;CutsceneIssue=null;CutsceneWarning=null;cutscene.TakeSounds();cutscene.TakeClientSounds();cutscene.TakeEffectSounds();}
    }
}
