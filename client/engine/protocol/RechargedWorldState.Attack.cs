namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    // Mobile input grace, not an extra swing or a predicted movement/outcome.
    // One press during an outstanding step survives only until that exact step
    // is confirmed promptly. A new intent, scene, correction or late reply drops it.
    // Current official 0.4.59: attack blocks on actor +EC/+ED; the 100 ms
    // updater releases its recovery after five updates. Use the full 500 ms
    // window, avoiding dependence on the desktop timer's phase (400–500 ms).
    public const int AttackIntervalMilliseconds=500;
    private int queuedAttacks;
    /// <summary>Mark only a frame actually presented from its immutable captured feedback IDs.</summary>
    public void RecordActionPresentation(long movementId,long attackId)
    {
        if(ActionLatency is not {} latency)return;
        var now=NowMilliseconds;latency.Presented(movementId,now);latency.Presented(attackId,now);
    }
    /// <summary>Held input is sampled on updates, but only ready input enters the writer queue.</summary>
    public bool CanRepeatAttack => Player?.Fishing is not null?CanReelFishing:!HumanVerificationRequired && queuedAttacks==0 && bufferedAttack is null && queuedMovementGeneration is null
        && !MovePending && NowMilliseconds-lastAttack>=AttackIntervalMilliseconds
        && Entered && !TransitionPending && !CutsceneInputLocked && !CombatTransferBusy
        && !PosturePending && !EquipmentPending && !ItemUsePending
        && shopNpc is null && QuestDialogue is null && DialogueStatus is null && Player is {Hp:>0,Sitting:false,Downed:false} player
        && AttackRestriction?.Invoke(player) is null;
    private bool QueueAttack(WorldCommand command)
    {
        var freshTrace=command.TraceId==0;
        if(freshTrace && ActionLatency is {} latency)command=command with {TraceId=latency.Begin(WorldTimedAction.Attack,SceneRevision,NowMilliseconds)};
        if(!moves.Writer.TryWrite(command)){if(freshTrace)ActionLatency?.Cancel(command.TraceId);return false;}
        queuedAttacks++;return true;
    }
    private (int Generation,int Scene,int X,int Y,long Expires,long TraceId)? bufferedAttack;
    private bool BufferAttackUntilMovement(long traceId=0)
    {
        if(PendingMoveDestination is not {} destination)return false;
        var trace=bufferedAttack?.TraceId??(traceId>0?traceId:ActionLatency?.Begin(WorldTimedAction.Attack,SceneRevision,NowMilliseconds)??0);
        bufferedAttack=(movementGeneration,SceneRevision,destination.X,destination.Y,NowMilliseconds+620,trace);
        return true;
    }
    internal bool FlushBufferedAttack()
    {
        if(bufferedAttack is not {} attack)return false;
        if(attack.Generation!=movementGeneration || attack.Scene!=SceneRevision || NowMilliseconds>=attack.Expires)
        {ActionLatency?.Cancel(attack.TraceId);bufferedAttack=null;return false;}
        if(MovePending)return false;
        if(Player is not {Hp:>0,Sitting:false,Downed:false} player || (player.X,player.Y)!=(attack.X,attack.Y)
            || !Entered || TransitionPending || CutsceneInputLocked || CombatTransferBusy || PosturePending
            || EquipmentPending || ItemUsePending || AttackRestriction?.Invoke(player) is not null)
        {ActionLatency?.Cancel(attack.TraceId);bufferedAttack=null;return false;}
        // The ordinary dispatcher still owns cadence, facing and every write.
        if(!QueueAttack(new(CommandKind.Attack,0,Generation:attack.Generation,Expires:attack.Expires,TraceId:attack.TraceId)))return false;
        bufferedAttack=null;return true;
    }
}
