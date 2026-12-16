namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    // Listening means the subscribe write completed, not that membership or
    // message delivery was acknowledged. A valid List separately confirms history.
    public bool GlobalChatListening {get;private set;}
    public bool GlobalChatPending {get;private set;}
    public bool CanSendGlobalChat=>GlobalChatListening && globalQueuedId is null;
    public string? GlobalChatStatus {get;private set;}
    private long globalRequestId,globalHistoryDeadline,globalHistoryCutoff;
    private long? globalQueuedId;
    private long? globalDispatchingId;
    private bool globalDesiredOpen;
    public bool RequestGlobalChat(bool open=true)
    {
        if(!Entered || TransitionPending || CutsceneInputLocked)return false;
        if(open && globalDesiredOpen && (globalQueuedId is not null || GlobalChatPending))return false;
        // Coalesce unsent tab changes in the one-slot command queue. Once a
        // write starts, a later choice must get its own ordered command.
        if(globalQueuedId is null || globalQueuedId==globalDispatchingId)
        {
            var id=++globalRequestId;
            if(!moves.Writer.TryWrite(new(CommandKind.GlobalChat,0,Generation:SceneRevision,ChatId:id)))
            {GlobalChatStatus="Busy. Reopen Global to retry.";return false;}
            globalQueuedId=id;
        }
        globalDesiredOpen=open;GlobalChatPending=open;globalHistoryDeadline=NowMilliseconds+10000;
        GlobalChatStatus=open?"Loading recent messages…":null;ChatRevision++;return true;
    }
    private void InterruptGlobalChatQueue()
    {
        if(globalQueuedId is null)return;
        globalQueuedId=null;globalDesiredOpen=GlobalChatListening;GlobalChatPending=false;globalHistoryDeadline=0;
        GlobalChatStatus="Channel change not sent. Reopen Global to retry.";ChatRevision++;
    }
    private void EndGlobalChat()
    {
        InterruptGlobalChatQueue();GlobalChatListening=false;GlobalChatPending=false;globalHistoryDeadline=0;
        GlobalChatStatus="Disconnected.";ChatRevision++;
    }
    private bool ExpireGlobalChat(long now)
    {
        if(globalHistoryDeadline==0 || now<globalHistoryDeadline)return false;
        if(globalQueuedId is not null)InterruptGlobalChatQueue();
        else {GlobalChatPending=false;globalHistoryDeadline=0;GlobalChatStatus="Recent messages did not respond. Reopen Global to retry.";ChatRevision++;}
        return true;
    }
    private async Task DispatchGlobalChat(WorldCommand command,Stream stream,RechargedSession session,CancellationToken token)
    {
        if(globalQueuedId!=command.ChatId)return;
        if(command.Generation!=SceneRevision || !Entered || TransitionPending || CutsceneInputLocked)
        {InterruptGlobalChatQueue();return;}
        try
        {
            var open=globalDesiredOpen;globalDispatchingId=command.ChatId;
            await stream.WriteAsync(session.SetGlobalChat(open),token);
            GlobalChatListening=open;
            if(globalQueuedId==command.ChatId)
            {
                if(open)globalHistoryCutoff=chatId;
                else {GlobalChatPending=false;globalHistoryDeadline=0;}
            }
        }
        catch {GlobalChatStatus="Channel change unconfirmed. Reconnect to retry.";GlobalChatPending=false;globalHistoryDeadline=0;throw;}
        finally {if(globalQueuedId==command.ChatId)globalQueuedId=null;globalDispatchingId=null;ChatRevision++;}
    }
    private bool ApplyGlobalChatHistory(ReadOnlySpan<byte> packet)
    {
        // Ignore late history after close/timeout; never let an unsolicited batch
        // replace the session's retained log or complete a queued, unsent request.
        if(!GlobalChatListening || !GlobalChatPending || globalQueuedId is not null)return true;
        try
        {
            IReadOnlyList<(string Speaker,string Message)> rows=WorldChat.ParseBackfill(packet).Where(row=>!SocialDirectory.Ignores(row.Speaker)).ToArray();
            var recent=chatEntries.Where(e=>e.Channel==WorldChatChannel.Global && e.Id>globalHistoryCutoff && e.Delivery==WorldChatDelivery.Received).ToArray();
            bool Same((string Speaker,string Message) row,WorldChatEntry e)=>row.Message==e.Message && string.Equals(row.Speaker,e.Speaker,StringComparison.OrdinalIgnoreCase);
            // A live message can arrive while the snapshot is in flight. Remove
            // only its ordered overlap; repeated messages inside history remain.
            var overlap=Math.Min(rows.Count,recent.Length);
            while(overlap>0 && !Enumerable.Range(0,overlap).All(i=>Same(rows[rows.Count-overlap+i],recent[i])))overlap--;
            var duplicates=recent.Take(overlap).Select(e=>e.Id).ToHashSet();
            var historyRows=rows.ToList();var confirmedSends=new HashSet<long>();
            var previous=chatEntries.Where(e=>e.Channel==WorldChatChannel.Global && e.Id<=globalHistoryCutoff && e.Delivery==WorldChatDelivery.Received).ToArray();
            var oldOverlap=Math.Min(rows.Count,previous.Length);
            while(oldOverlap>0 && !Enumerable.Range(0,oldOverlap).All(i=>Same(rows[i],previous[previous.Length-oldOverlap+i])))oldOverlap--;
            historyRows.RemoveRange(0,oldOverlap);
            var history=historyRows.Select(row=>
            {
                var sent=chatEntries.FirstOrDefault(e=>e.Channel==WorldChatChannel.Global && e.Delivery==WorldChatDelivery.SentToServer
                    && !confirmedSends.Contains(e.Id) && Same(row,e));
                if(sent is null)return WithChatPresentation(new(++chatId,WorldChatChannel.Global,row.Speaker,row.Message));
                confirmedSends.Add(sent.Id);return sent with {Delivery=WorldChatDelivery.Received};
            }).ToArray();
            var retained=chatEntries.Where(e=>
            {
                if(e.Channel!=WorldChatChannel.Global)return true;
                if(e.Delivery==WorldChatDelivery.Received && e.Id>globalHistoryCutoff)return false;
                if(confirmedSends.Contains(e.Id))return false;
                return true; // Keep failed, pending and unmatched outgoing lines.
            }).ToArray();
            chatEntries=retained.Concat(history).Concat(recent.Where(e=>!duplicates.Contains(e.Id))).TakeLast(WorldChat.HistoryLimit).ToArray();
            GlobalChatStatus=rows.Count==0?"No recent global messages.":null;
        }
        catch(InvalidDataException){GlobalChatStatus="Recent messages unavailable. Reopen Global to retry.";}
        GlobalChatPending=false;globalHistoryDeadline=0;ChatRevision++;return true;
    }
}
