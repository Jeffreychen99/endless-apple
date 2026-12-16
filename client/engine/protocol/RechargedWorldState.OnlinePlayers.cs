namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    public WorldOnlinePlayers? OnlinePlayers {get;private set;}
    public bool OnlinePlayersPending {get;private set;}
    public string? OnlinePlayersStatus {get;private set;}
    private long onlinePlayersDeadline;
    private int onlinePlayersGeneration;
    public bool RequestOnlinePlayers()
    {
        if(!Entered || TransitionPending || CutsceneInputLocked || OnlinePlayersPending)return false;
        if(!moves.Writer.TryWrite(new(CommandKind.OnlinePlayers,0,Generation:SceneRevision,IntentGeneration:++onlinePlayersGeneration)))return false;
        OnlinePlayersPending=true;OnlinePlayersStatus="Refreshing online players…";onlinePlayersDeadline=NowMilliseconds+10000;return true;
    }
    private void InterruptOnlinePlayers()
    {if(OnlinePlayersPending){OnlinePlayersPending=false;onlinePlayersDeadline=0;OnlinePlayersStatus="Refresh to update online players.";}}
    private bool ExpireOnlinePlayers(long now)
    {
        if(!OnlinePlayersPending || now<onlinePlayersDeadline)return false;
        OnlinePlayersPending=false;onlinePlayersDeadline=0;OnlinePlayersStatus="No response. Refresh to retry.";return true;
    }
    private bool ApplyOnlinePlayers(ReadOnlySpan<byte> packet)
    {
        if(!Entered || TransitionPending)return false;
        try{OnlinePlayers=WorldOnlinePlayers.Parse(packet);OnlinePlayersStatus=null;}
        catch(InvalidDataException){OnlinePlayersStatus="Online players could not be refreshed.";}
        OnlinePlayersPending=false;onlinePlayersDeadline=0;return true;
    }
}
