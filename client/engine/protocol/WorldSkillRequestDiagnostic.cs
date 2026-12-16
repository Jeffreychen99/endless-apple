namespace Endless.Apple.Protocol;

public sealed record WorldSkillRequestDiagnostic(string Kind,int MapId,int SceneRevision,int? SkillId,string Outcome,
    long ElapsedMilliseconds,long? WriteStartedMilliseconds,long? WriteCompletedMilliseconds,int IncomingPackets,
    int UnrecordedHeaderPackets,IReadOnlyList<WorldPacketHeader> Headers);
internal sealed class SkillRequestDiagnostic(string kind,int map,int scene,int? skill,long queuedAt)
{
    private readonly PacketHeaderHistory headers=new();
    private string outcome="queued";
    private long? ended,writing,written;
    public bool Active=>ended is null;
    private long Elapsed(long now)=>Math.Max(0,now-queuedAt);
    public void Writing(long now){if(Active){writing=Elapsed(now);outcome="writing";}}
    public void Written(long now){if(Active){written=Elapsed(now);outcome="waiting";}}
    public void Packet(byte action,byte family,int length,long now){if(Active)headers.Add(action,family,length,Elapsed(now));}
    public bool Finish(string result,long now){if(!Active)return false;outcome=result;ended=now;return true;}
    public WorldSkillRequestDiagnostic Snapshot(long now)=>new(kind,map,scene,skill,outcome,Elapsed(ended??now),writing,written,
        headers.Incoming,headers.Unrecorded,headers.Snapshot());
}
