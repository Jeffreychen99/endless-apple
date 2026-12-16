namespace Endless.Apple.Protocol;

/// <summary>Bounded metadata only. No payload, text, credentials, answers or context tokens.</summary>
public sealed record WorldPacketHeader(byte Action,byte Family,int Length,int Count,long FirstMilliseconds,long LastMilliseconds);
internal sealed class PacketHeaderHistory(int limit=32)
{
    private readonly List<WorldPacketHeader> headers=[];
    public int Incoming {get;private set;}
    public int Unrecorded {get;private set;}
    public void Add(byte action,byte family,int length,long elapsed)
    {
        Incoming++;var index=headers.FindIndex(h=>h.Action==action && h.Family==family && h.Length==length);
        if(index>=0)headers[index]=headers[index] with {Count=headers[index].Count+1,LastMilliseconds=elapsed};
        else if(headers.Count<limit)headers.Add(new(action,family,length,1,elapsed,elapsed));else Unrecorded++;
    }
    public WorldPacketHeader[] Snapshot()=>headers.ToArray();
}
