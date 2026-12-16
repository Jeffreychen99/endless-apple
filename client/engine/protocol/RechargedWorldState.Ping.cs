namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    private int pingPending;
    private volatile bool pingLate;
    private long? pingStarted;
    private int statusPingPending;
    private long statusPingSent=-1,nextStatusPingAt;
    private int statusPingResult;
    internal const int StatusPingIntervalMilliseconds=2000;
    public long? DesktopStatusLatency=>Volatile.Read(ref statusPingSent) is >=0 and var sent && NowMilliseconds-sent>=StatusPingIntervalMilliseconds
        ?NowMilliseconds-sent:Volatile.Read(ref statusPingResult) is >0 and var result?result:LastDesktopPingMilliseconds;
    public int PingRevision {get;private set;}
    public string? PingNotice {get;private set;}
    public long? LastDesktopPingMilliseconds {get;private set;}

    public string RequestDesktopPing()
    {
        if(!Entered || TransitionPending || HumanVerificationRequired || worldWireVersion!=RechargedWireVersion.Current0459)return "Ping requires an active world session.";
        if(pingLate)return "The previous ping has no reply yet.";
        if(Interlocked.CompareExchange(ref pingPending,1,0)!=0)return "Ping already in progress.";
        if(moves.Writer.TryWrite(new(CommandKind.Ping,0)))return "Pinging server…";
        Interlocked.Exchange(ref pingPending,0);return "Could not queue a ping.";
    }
    public bool RequestDesktopStatusPing()
    {
        if(!Entered || TransitionPending || HumanVerificationRequired || worldWireVersion!=RechargedWireVersion.Current0459 ||
            NowMilliseconds<Volatile.Read(ref nextStatusPingAt) || Interlocked.CompareExchange(ref statusPingPending,1,0)!=0)return false;
        if(moves.Writer.TryWrite(new(CommandKind.StatusPing,0)))return true;
        CancelQueuedStatusPing();return false;
    }
    private void CancelQueuedStatusPing()=>Interlocked.Exchange(ref statusPingPending,0);
    private byte[]? DispatchStatusPing(RechargedSession session)
    {
        if(!Entered || TransitionPending || HumanVerificationRequired){CancelQueuedStatusPing();return null;}
        var now=NowMilliseconds;
        Volatile.Write(ref statusPingSent,now);
        Volatile.Write(ref nextStatusPingAt,now+StatusPingIntervalMilliseconds);
        return session.RequestDesktopStatusPing(Volatile.Read(ref statusPingResult));
    }
    private bool ReceiveStatusPing()
    {
        var started=Interlocked.Exchange(ref statusPingSent,-1);
        if(started<0)return false;
        Volatile.Write(ref statusPingResult,(int)Math.Clamp(NowMilliseconds-started,1,30000));
        CancelQueuedStatusPing();return true;
    }
    private void ResetStatusPing()
    {
        Volatile.Write(ref statusPingSent,-1);Volatile.Write(ref nextStatusPingAt,0);Volatile.Write(ref statusPingResult,0);
        CancelQueuedStatusPing();
    }
    private void ResetPing(){pingStarted=null;pingLate=false;PingNotice=null;LastDesktopPingMilliseconds=null;Interlocked.Exchange(ref pingPending,0);}
    private void ReportPing(string text)
    {
        PingNotice=text;PingRevision++;
        AddChat(new(++chatId,WorldChatChannel.System,"Server",text));
    }
    private bool CheckPingDeadline()
    {
        if(pingStarted is not {} start || pingLate || NowMilliseconds-start<10000)return false;
        // Replies have no request ID. Reserve this probe until its reply or disconnect.
        pingLate=true;ReportPing("No ping reply after 10 seconds.");return true;
    }
    private bool ReceivePing()
    {
        if(pingStarted is not {} start)return false;
        var elapsed=Math.Max(0,NowMilliseconds-start);
        LastDesktopPingMilliseconds=elapsed;
        pingStarted=null;pingLate=false;Interlocked.Exchange(ref pingPending,0);ReportPing($"Ping: {elapsed} ms");return true;
    }
}

public sealed partial class RechargedSession
{
    internal byte[] RequestDesktopStatusPing(int latency)=>wireVersion==RechargedWireVersion.Current0459
        ?Packet(242,3,EoWire.Number(Math.Clamp(latency,1,30000),2)):throw new InvalidOperationException("Unsupported status probe.");
    internal byte[] RequestDesktopPing()=>wireVersion==RechargedWireVersion.Current0459
        ?Packet(241,3,EoWire.Number(2,1)):throw new InvalidOperationException("Unsupported ping request.");
}
