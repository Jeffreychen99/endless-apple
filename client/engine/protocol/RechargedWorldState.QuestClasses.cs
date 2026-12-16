namespace Endless.Apple.Protocol;
public sealed partial class RechargedWorldState
{
    public WorldQuestDialog? QuestClassOffer {get;private set;}
    private WorldQuestDialog? questClassContext;
    private long questClassProfileDeadline;
    private bool ExpireQuestClassProfile(long now)
    {
        if(questClassProfileDeadline==0)return false;
        if(QuestClassOffer is null || ConfirmedClassId is not null){questClassProfileDeadline=0;DialogueStatus=null;return true;}
        if(now<questClassProfileDeadline)return false;
        DismissDialogue();DialogueNotice="Character class unavailable. Open your paperdoll and try again.";return true;
    }
    private bool ApplyQuestClassOffer(ReadOnlySpan<byte> packet)
    {
        var context=QuestDialogue??questClassContext;
        if(context is null || dialogueNpc is not {} id || !npcs.TryGetValue(id,out var npc) || npc.DefinitionId!=context.NpcDefinitionId)return false;
        try
        {
            //591813..59192d: selector parameter short, replacement context
            // triple.710158 sends it as the normal reply's context short.
            if(packet.Length!=7)throw new InvalidDataException("Unsupported quest class offer.");
            EoWire.Number(packet.Slice(2,2));var token=EoWire.Number(packet.Slice(4,3));
            if(token<=0 || token>64008)throw new InvalidDataException("Unsupported quest class context.");
            QuestClassOffer=context with {ContextId=token};QuestDialogue=null;replyQueued=false;
            dialogueDeadline=dialogueWaitingAt=0;DialogueStatus=null;awaitingInitialDialogue=false;QuestNotificationIssue=null;
            if(ConfirmedClassId is null && questClassProfileDeadline==0)
            {
                questClassProfileDeadline=NowMilliseconds+10000;DialogueStatus="Loading character class…";
                if(!RequestPaperdoll(playerId)){DismissDialogue();DialogueNotice="Character class unavailable. Open your paperdoll and try again.";}
            }
        }
        catch(InvalidDataException){QuestNotificationIssue="An unsupported quest notice was skipped.";}
        return true;
    }
    public bool CanChooseQuestClass(int id)=>Entered && !CutsceneInputLocked && !TransitionPending && !InventoryTransferBusy && !MovePending
        && !replyQueued && QuestClassOffer is {} offer && ConfirmedClassId is {} current && id!=current && id is >0 and <=252
        && ClassResetAllowed?.Invoke(id)==true && dialogueNpc is {} npcId && npcs.TryGetValue(npcId,out var npc)
        && npc.DefinitionId==offer.NpcDefinitionId && npc.DiedMilliseconds is null;
    public bool RequestQuestClass(int id)
    {
        if(!CanChooseQuestClass(id))return false;
        if(!moves.Writer.TryWrite(new(CommandKind.QuestClass,id,QuestClassOffer,dialogueGeneration)))return false;
        replyQueued=true;return true;
    }
    private async Task DispatchQuestClass(WorldCommand command,Stream stream,RechargedSession session,CancellationToken token)
    {
        if(command.Generation!=dialogueGeneration || !ReferenceEquals(command.Dialogue,QuestClassOffer))return;
        replyQueued=false;
        if(!CanChooseQuestClass(command.Value)){DismissDialogue();DialogueNotice="Class choice is no longer available.";return;}
        var offer=QuestClassOffer!;QuestClassOffer=null;questClassContext=null;
        await stream.WriteAsync(session.ChooseQuestClass(offer,command.Value),token);
        dialogueDeadline=NowMilliseconds+WorldRequestTimeouts.DialogueMilliseconds;DialogueNotice="Class choice sent.";
        journalRefreshDue=NowMilliseconds+300;RequestPaperdoll(playerId);
    }
}
