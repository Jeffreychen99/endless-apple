namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    private readonly Queue<int> gameplaySounds=[];
    private readonly Queue<WorldSoundCue> controlSounds=[];
    public Func<WorldActor,int?>? WeaponSound {get;set;}
    public int[] TakeControlSounds()=>TakeControlSoundCues().Select(cue=>cue.Id).ToArray();
    public WorldSoundCue[] TakeControlSoundCues()=>QueueSnapshot.Drain(controlSounds);
    private void AttackSound(WorldActor actor)
    {if(WeaponSound?.Invoke(actor) is >=1 and <=999 and var id && controlSounds.Count<32 && Player is {} listener)controlSounds.Enqueue(new(id,WorldSoundCue.DistanceGain(actor.X,actor.Y,listener.X,listener.Y)){Bank=WorldSoundBank.Control});}
    private long nextEmote;
    private bool emoteQueued;
    private bool EmoteEligible=>Entered && !TransitionPending && !CutsceneInputLocked && !MovePending && !InventoryTransferBusy
        && !EquipmentPending && !ItemUsePending && !PosturePending && PendingSkillUse is null && Player is {Hp:>0,Dead:false};
    public bool RequestEmote(int kind)
    {
        if(kind is <1 or >11 && kind!=14 || emoteQueued || !EmoteEligible || NowMilliseconds<nextEmote)return false;
        if(!moves.Writer.TryWrite(new(CommandKind.Emote,kind,Generation:SceneRevision)))return false;
        emoteQueued=true;return true;
    }

    public int[] TakeGameplaySounds()=>QueueSnapshot.Drain(gameplaySounds);
    public Func<int,int,int,int,int?>? StepSound {get;set;}
    public Func<int,int,int,int,int?>? RemoteStepSound {get;set;}
    public Func<int,int,int?>? LocalSurfaceSound {get;set;}
    private void PresentSurfaceStep(int x,int y)
    {
        if(LocalSurfaceSound?.Invoke(x,y) is not int cue || worldEffectSounds.Count>=32)return;
        // Windows varies clip 1 by 0–14 steps of 100 Hz above 22 kHz.
        var pitch=cue==1?Random.Shared.Next(15):0;
        worldEffectSounds.Enqueue(new(cue,1){Bank=WorldSoundBank.Footstep,Frequency=pitch==0?0:22000+pitch*100});
    }
    public Func<int,int,bool>? SplashStepTile {get;set;}
    private void PresentSplashStep(int id,int x,int y)
    {
        if(SplashStepTile?.Invoke(x,y)!=true)return;
        var now=NowMilliseconds;
        PrunePlayerEffects(now);
        AddPlayerEffect(id,9,now,playMetadataSound:false);
        if(id==playerId)Sound(33);
        else QueueWorldEffectSound(33,x,y,WorldSoundBank.Client);
    }
    private void Sound(int id){if(id is >=1 and <=999 && gameplaySounds.Count<32)gameplaySounds.Enqueue(id);}
    private bool ApplyEmote(ReadOnlySpan<byte> packet)
    {
        try
        {
            var notice=WorldEmote.Parse(packet);
            if(actors.TryGetValue(notice.PlayerId,out var actor) && !actor.Dead)
                {
                // An own-player echo must not restart the locally dispatched animation.
                if(actor.Id!=playerId || actor.Emote?.Kind!=notice.Kind || actor.Emote.FrameAt(NowMilliseconds) is null)
                    actors[actor.Id]=actor with {Emote=new(notice.Kind,NowMilliseconds)};
            }
        }
        catch(InvalidDataException){} // Optional presentation never invalidates gameplay state.
        return true;
    }
}
