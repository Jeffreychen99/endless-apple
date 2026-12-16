namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    // Current raw14/78 (official5915c9..59180a) clears one scene tile.
    // Hosts adapt the immutable map; no asset/cache mutation or inferred passage.
    public event Action<int,int>? SceneTileCleared;
    private bool ApplyQuestTileClear(ReadOnlySpan<byte> packet)
    {
        if(packet.Length is not (4 or 6) || TransitionPending)return false;
        int x,y;
        try{x=EoWire.Number(packet.Slice(2,1));y=EoWire.Number(packet.Slice(3,1));}
        catch(InvalidDataException){return false;}
        if(x>=250 || y>=250)return false;
        SceneTileCleared?.Invoke(x,y);return true;
    }
    private bool ApplyQuestPacket(ReadOnlySpan<byte> packet)
    {
        if(packet[0]==15 && packet[1]==57)return ApplyQuestTileClear(packet);
        // The journal snapshot is authoritative; quest notifications only request a refresh.
        if(packet[0]==13 && packet[1]==57)return ApplyQuestMapItems(packet);
        if(packet[0]==24 && packet[1]==57)return ApplyQuestTaskNotice(packet);
        if(packet[1]==57 && packet[0] is 22 or 27 or 37)return ApplyQuestUpdate(packet);
        if(packet[0]==31 && packet[1]==57)return ApplyQuestLimit(packet);
        if(packet[0] is 241 or 244 && packet[1]==57)return ApplyQuestRepository(packet);
        if(packet[0]==38 && packet[1]==57)
        {
            int page;
            try
            {
                if(packet.Length<3)throw new InvalidDataException("Missing journal page.");
                page=EoWire.Number(packet.Slice(2,1));
            }
            catch(InvalidDataException)
            {
                // An unidentifiable page is not an empty snapshot and must not
                // terminate the game or alter objectives/cancellation state.
                QuestJournalStatus="Quest journal unavailable.";journalRequested=false;journalDeadline=0;
                QuestHistoryStatus="Completed quests unavailable. Refresh to retry.";QuestHistoryPending=false;historyDeadline=0;return true;
            }
            if(page==2)return ApplyQuestHistory(packet);
            if(page!=1)return false;
            try
            {
                QuestJournal=WorldQuestJournal.Parse(packet);questJournalStale=false;QuestJournalStatus=null;RefreshPendingConversationFeedback();
                ReconcileQuestRepository();
                if(PendingAbandonQuestId is {} abandoning && abandonSent)
                {
                    if(!QuestJournal.Entries.Any(q=>q.QuestId==abandoning))
                    {PendingAbandonQuestId=null;abandonDeadline=0;abandonSent=false;QuestJournalStatus="Quest abandoned.";}
                    else QuestJournalStatus="Waiting for quest cancellation…";
                }
            }
            catch(InvalidDataException){QuestJournalStatus="Quest journal unavailable.";}
            journalRequested=false;journalDeadline=0;return true;
        }
        if(packet[0]==240 && packet[1]==57)return ApplyQuestClassOffer(packet);
        if(packet[1]==57 && packet[0] is 16 or 242 or 243)return ApplyQuestNotification(packet);
        if(packet[0]==53 && packet[1]==57)return ApplyNpcSpeech(packet);
        if(packet[0]==46 && packet[1]==57)return ApplyQuestLimit(packet);
        if(packet[0]==50 && packet[1]==57)
        {
            if(dialogueNpc is null || dialogueNpcDefinition is not {} requestedDefinition)return false;
            WorldQuestDialog dialog;
            try { dialog=WorldQuestDialog.Parse(packet); }
            catch(InvalidDataException error)
            {
                DialogueParseFailure=error.Message;
                DialogueReplyIssue="unsupported-format";
                conversationDiagnostic?.Dialogue("unsupported-format");
                FinishConversationDiagnostic("unsupported-format");
                DismissDialogue();DialogueNotice="Received NPC dialogue, but could not display it.";return true;
            }
            if(requestedDefinition!=dialog.NpcDefinitionId)
            {
                // Preserve correlation: a late reply for another NPC must not replace this conversation.
                DialogueReplyIssue="npc-mismatch";conversationDiagnostic?.Dialogue("npc-mismatch");return false;
            }
            DialogueReplyIssue=null;
            QuestClassOffer=null;questClassContext=null;questClassProfileDeadline=0;
            conversationDiagnostic?.Dialogue("matched");FinishConversationDiagnostic("received");
            QuestDialogue=dialog;replyQueued=false;DialogueStatus=null;dialogueDeadline=dialogueWaitingAt=0;awaitingInitialDialogue=false;return true;
        }
        return false;
    }
}
