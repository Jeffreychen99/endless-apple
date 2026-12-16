namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    public int GhostingNoticeRevision {get;private set;}
    private readonly PlayerGhosting playerGhosting=new();
    private bool serverPlayerGhostWalk;
    public Func<bool>? MapAllowsPlayerGhostWalk {get;set;}
    public Func<bool>? MapRestrictsInvitationsInGhostMode {get;set;}
    public bool MapInvitationsRestricted=>serverPlayerGhostWalk && MapRestrictsInvitationsInGhostMode?.Invoke()==true;
    public Func<int,int?>? WalkingNpcCollisionMode {get;set;}
    public Func<int,int?>? WalkingNpcType {get;set;}
    public bool GhostableNpcs {get;set;}

    private bool AllowsPlayerGhostWalk=>MapAllowsPlayerGhostWalk is not null &&
        (serverPlayerGhostWalk || MapAllowsPlayerGhostWalk());

    private bool IsWalkOccupied(int x,int y,bool playerGhostWalk)
    {
        if(!playerGhostWalk && WalkingNpcCollisionMode is null)return IsOccupied(x,y);
        if(!playerGhostWalk)
            foreach(var actor in actors.Values)
                if(actor.Id!=playerId && actor.X==x && actor.Y==y)return true;
        return IsWalkBlockedByNpc(x,y);
    }

    public bool IsWalkOccupied(int x,int y)=>IsWalkOccupied(x,y,AllowsPlayerGhostWalk);

    private bool IsWalkBlockedByNpc(int x,int y)
    {
        foreach(var npc in npcs.Values)
        {
            if(npc.DiedMilliseconds is not null || npc.X!=x || npc.Y!=y)continue;
            var mode=WalkingNpcCollisionMode?.Invoke(npc.DefinitionId);
            if(mode==1)return false;
            if(!GhostableNpcs || mode is null or 2 || WalkingNpcType?.Invoke(npc.DefinitionId) is not (1 or 2))
                return true;
        }
        return false;
    }

    internal const byte PlayerGhostModeAction=240;
    internal const byte PlayerGhostModeFamily=206;
    private bool ApplyPlayerGhostMode(ReadOnlySpan<byte> payload)
    {
        if(payload.Length!=1 || payload[0] is 0 or 255)return false;
        var enabled=EoWire.Number(payload)==1;
        if(enabled==serverPlayerGhostWalk)return false;
        serverPlayerGhostWalk=enabled;
        playerGhosting.Clear();
        return MapAllowsPlayerGhostWalk is not null;
    }
    private bool CanGhostPlayer(int x,int y,int direction)
    {
        WorldActor? blocker=null;
        foreach(var actor in actors.Values)
        {
            if(actor.Id==playerId || actor.X!=x || actor.Y!=y)continue;
            if(blocker is null || actor.Id<blocker.Id)blocker=actor;
        }
        if(blocker is null || IsWalkBlockedByNpc(x,y)
            || Player is not {Hp:>0,Sitting:false,Downed:false} player)
        {playerGhosting.Clear();return false;}
        var ready=playerGhosting.Push(SceneRevision,player.X,player.Y,blocker.Id,x,y,direction,NowMilliseconds,playerPresences.GetValueOrDefault(blocker.Id));
        if(playerGhosting.NoticeDue)GhostingNoticeRevision++;
        return ready;
    }
    private void ReconcileGhostingHold()
    {
        if(playerGhosting.TargetId is not {} id)return;
        if(Player is not {Hp:>0,Sitting:false,Downed:false} player || !actors.TryGetValue(id,out var blocker)
            || !playerGhosting.IsCurrent(SceneRevision,player.X,player.Y,id,blocker.X,blocker.Y,playerPresences.GetValueOrDefault(id)))
            playerGhosting.Clear();
    }
    /// <summary>D-pad input replaces routes but retains the same uninterrupted blocked-player hold.</summary>
    public bool RequestManualMove(int direction)
    {
        CancelMovementIntentCore(preserveGhosting:true);
        return QueueMovement(direction,allowGhosting:true);
    }
}
