namespace Endless.Apple.Protocol;

/// <summary>World-session frame bytes, including EO length headers. No packet contents are retained.</summary>
public sealed class WorldTrafficMeter
{
    private long received,sent;
    private volatile bool enabled;
    public bool Enabled {get=>enabled;set=>enabled=value;}
    public (long Received,long Sent) Totals=>(Interlocked.Read(ref received),Interlocked.Read(ref sent));
    internal void Receive(int bytes){if(enabled)Interlocked.Add(ref received,bytes);}
    internal void Send(int bytes){if(enabled)Interlocked.Add(ref sent,bytes);}
}
