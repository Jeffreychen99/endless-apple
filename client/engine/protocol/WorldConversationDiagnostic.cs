namespace Endless.Apple.Protocol;

/// <summary>Only wire identifiers, lengths and relative times; never packet bytes or conversation text.</summary>
public sealed record WorldConversationDiagnostic(int MapId,int NpcInstanceId,int NpcDefinitionId,int QuestId,
    string Outcome,long ElapsedMilliseconds,long? WriteStartedMilliseconds,long? WriteCompletedMilliseconds,
    int IncomingPackets,int UnrecordedHeaderPackets,int DialoguePackets,int GenericNotices,string? LastDialogueDisposition,
    IReadOnlyList<WorldPacketHeader> Headers);

internal sealed class ConversationDiagnostic(int map,int npc,int definition,int quest,long queuedAt)
{
    private readonly PacketHeaderHistory headers=new();
    private string outcome="queued";
    private long? finishedAt,writeStarted,writeCompleted;
    private int dialogues,notices;
    private string? disposition;
    private long Elapsed(long now)=>Math.Max(0,now-queuedAt);
    public void WriteStarted(long now){if(finishedAt is null){writeStarted=Elapsed(now);outcome="writing";}}
    public void WriteCompleted(long now){if(finishedAt is null){writeCompleted=Elapsed(now);outcome="waiting";}}
    public void Packet(byte action,byte family,int length,long now)
    {
        if(finishedAt is not null)return;
        headers.Add(action,family,length,Elapsed(now));
    }
    public void Dialogue(string result){if(finishedAt is null){dialogues++;disposition=result;}}
    public void GenericNotice(){if(finishedAt is null)notices++;}
    public bool Finish(string result,long now)
    {
        if(finishedAt is not null)return false;
        outcome=result;finishedAt=now;return true;
    }
    public WorldConversationDiagnostic Snapshot(long now)=>new(map,npc,definition,quest,outcome,Elapsed(finishedAt??now),
        writeStarted,writeCompleted,headers.Incoming,headers.Unrecorded,dialogues,notices,disposition,headers.Snapshot());
}
