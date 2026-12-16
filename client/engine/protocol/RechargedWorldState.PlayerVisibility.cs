namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    internal const byte PlayerHideAction=249,PlayerRevealAction=250;
    private readonly record struct PlayerVisibilityChange(int Id,long Presence,bool Hide,long Due);
    private readonly List<PlayerVisibilityChange> playerVisibilityChanges=[];
    private long nextActorPositionRevision;

    // 51ba0d–51bd54: instance short, X/Y and facing chars. Reset the
    // interpolation anchors and clear invisibility only for this actor.
    private bool ReceivePlayerReposition(ReadOnlySpan<byte> body)
    {
        if(body.Length!=5 || TransitionPending)return false;
        try
        {
            var id=EoWire.Number(body[..2]);
            var x=EoWire.Number(body.Slice(2,1));var y=EoWire.Number(body.Slice(3,1));
            var facing=EoWire.Number(body.Slice(4,1));
            if(id==0 || x>249 || y>249 || facing>3)return false;
            if(!actors.TryGetValue(id,out var actor))
            {
                if(missingPlayers.Length<1024 && Array.IndexOf(missingPlayers,id)<0)missingPlayers=[..missingPlayers,id];
                return true;
            }

            playerVisibilityChanges.RemoveAll(change=>change.Id==id);
            ApplyAuthoritativePosition(actor,actor with
            {
                X=x,Y=y,Direction=facing,Invisible=false,VisibilityChanging=false,
                CastStartedMilliseconds=null,AttackStartedMilliseconds=null,DashPresentation=null,
                PositionRevision=++nextActorPositionRevision
            });
            return true;
        }
        catch(InvalidDataException){return false;}
    }

    private bool ReceivePlayerVisibility(bool hide,ReadOnlySpan<byte> body)
    {
        if(!DesktopActorTiming || TransitionPending || body.Length!=2)return false;
        int id;
        try{id=EoWire.Number(body);}
        catch(InvalidDataException){return false;}
        if(!actors.TryGetValue(id,out var actor) || !playerPresences.TryGetValue(id,out var presence))return false;
        var now=NowMilliseconds;
        // 5b6628 and 5b6658 use the actor clock and start effect 25.
        var due=ActorTickDeadline(now,(hide?9:2)*ActorTickMilliseconds);
        playerVisibilityChanges.RemoveAll(change=>change.Id==id);
        playerVisibilityChanges.Add(new(id,presence,hide,due));
        actors[id]=actor with {VisibilityChanging=true};
        PrunePlayerEffects(now);
        AddPlayerEffect(id,25,now);
        return true;
    }

    private void ClearPlayerVisibilityChanges()
    {
        foreach(var change in playerVisibilityChanges)
            if(playerPresences.GetValueOrDefault(change.Id)==change.Presence &&
                actors.TryGetValue(change.Id,out var actor))
                actors[actor.Id]=actor with {VisibilityChanging=false};
        playerVisibilityChanges.Clear();
    }

    internal bool TickPlayerVisibility(long now)
    {
        var updated=false;
        for(var i=playerVisibilityChanges.Count-1;i>=0;i--)
        {
            var change=playerVisibilityChanges[i];
            if(!actors.TryGetValue(change.Id,out var actor) ||
                playerPresences.GetValueOrDefault(change.Id)!=change.Presence)
            {playerVisibilityChanges.RemoveAt(i);continue;}
            if(now<change.Due)continue;

            playerVisibilityChanges.RemoveAt(i);
            actors[actor.Id]=actor with
            {
                VisibilityChanging=false,
                Invisible=change.Hide && AdministrativeRank>0,
                Faded=actor.Faded || change.Hide && AdministrativeRank==0
            };
            updated=true;
        }
        return updated;
    }
}
