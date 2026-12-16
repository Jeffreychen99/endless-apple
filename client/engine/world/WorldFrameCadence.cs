using Endless.Apple.Protocol;
namespace Endless.Apple.World;

/// <summary>Presentation-only deadlines. Never delays input, networking or server actions.</summary>
public sealed class WorldFrameCadence(Func<int,int> npcIdleStyle,Func<int,long?>? effectDuration=null,int localFrameMilliseconds=33,bool desktopLifeEffects=false,Func<long,bool>? castAnimating=null)
{
    public bool Animating {get;private set;}
    private WorldFrameInput? previous;
    private WorldMap? profileMap;
    private int mapInterval=250;
    private long due,settleUntil,lastRenderedAt,localAnimationUntil;
    public void SetMapInterval(WorldMap map,int milliseconds)
    {
        profileMap=map;mapInterval=milliseconds;
        // Rendering can discover a newly active environment fade. Pull its
        // first deadline forward without postponing actor/input deadlines.
        if(milliseconds!=int.MaxValue && previous is {} rendered && ReferenceEquals(rendered.Map,map))
            due=Math.Min(due,lastRenderedAt+milliseconds);
    }
    public void Invalidate(){previous=null;due=0;}
    public int DelayMilliseconds(long now)=>due==long.MaxValue?1000:(int)Math.Clamp(due-now,1,1000);
    public bool ShouldRender(WorldFrameInput input,long now,bool force=false)
    {
        var old=previous;
        if(localFrameMilliseconds!=33 && (input.MovementHeld || input.Destination is not null || HasLocalDash(input,now)))
            localAnimationUntil=now+500;
        var minimumFrameInterval=now<localAnimationUntil?localFrameMilliseconds:33;
        var changed=old is null || !Same(old,input);
        if(old is null || !ReferenceEquals(old.Actors,input.Actors) || !ReferenceEquals(old.Npcs,input.Npcs)
            || old.Destination!=input.Destination || old.MovementHeld!=input.MovementHeld || old.MovementCorrectionRevision!=input.MovementCorrectionRevision)
            settleUntil=now+800;
        if(!changed && !force && now<due)return false;
        // Coalesce background snapshot bursts; local input and camera changes stay immediate.
        if(changed && !force && old is not null && now<lastRenderedAt+minimumFrameInterval && !LocalChanged(old,input))
        {
            due=Math.Min(due,lastRenderedAt+minimumFrameInterval);
            return false;
        }
        previous=input;
        lastRenderedAt=now;
        var interval=ReferenceEquals(profileMap,input.Map)?mapInterval:250;
        if(now<settleUntil || input.MovementHeld || input.Destination is not null || input.Cutscene is not null
            || HasActiveEffects(input,now))
            interval=33;
        if(input.ArenaBoundaries is {Count:>0})interval=Math.Min(interval,100);
        if(input.GroundDevices?.Any(d=>d.Kind==GroundDeviceKind.Portal || d.Kind==GroundDeviceKind.Deployment && d.Graphic is 8 or 9)==true)interval=Math.Min(interval,250);
        long overlayDeadline=long.MaxValue;
        foreach(var actor in input.Actors)
        {
            overlayDeadline=SpeechDeadline(overlayDeadline,actor.Speech,now);
            if(actor.HealthBarUntilMilliseconds is {} end && end>now)overlayDeadline=Math.Min(overlayDeadline,end);
            if(actor.Sitting && !actor.Dead && actor.Fishing is not null)interval=Math.Min(interval,100);
            if(desktopLifeEffects && (actor.Downed || CharacterLifePresentation.RecoveryTicks(actor.RecoveryStartedMilliseconds,now)>0))interval=Math.Min(interval,100);
            if(Recent(actor.AttackStartedMilliseconds,1000,now) || Recent(actor.CastStartedMilliseconds,CharacterCastPresentation.DurationMilliseconds,now)
                || Recent(actor.DashPresentation?.StartedMilliseconds,WorldMotion.DashMilliseconds,now) || Recent(actor.DeathStartedMilliseconds,1200,now) || actor.Emote?.FrameAt(now) is not null || HasRecentHit(actor.Hits,now))interval=33;
        }
        foreach(var npc in input.Npcs)
        {
            overlayDeadline=SpeechDeadline(overlayDeadline,npc.Speech,now);
            if(npc.HealthBarUntilMilliseconds is {} end && end>now)overlayDeadline=Math.Min(overlayDeadline,end);
            if(Recent(npc.AttackStartedMilliseconds,1000,now) || npc.ScenePose?.Active(now)==true || HasRecentHit(npc.Hits,now))interval=33;
            if(npc.DiedMilliseconds is {} died && now<npc.DeathDeadline(died))
                interval=Math.Min(interval,npc.DesktopDeathTiming?100:33);
            else if(desktopLifeEffects && npc.Alert?.Active(now)==true || npc.StatusMode==4 || npc.DiedMilliseconds is null && npcIdleStyle(npc.DefinitionId)>0)interval=Math.Min(interval,100);
        }
        foreach(var item in input.Items)
            if(item.Id==70001 && Recent(item.AppearedMilliseconds,5500,now)){interval=33;break;}
        if(desktopLifeEffects && castAnimating?.Invoke(now)==true)interval=Math.Min(interval,33);
        if(now<localAnimationUntil)interval=localFrameMilliseconds;
        Animating=interval<=33;
        due=interval==int.MaxValue?long.MaxValue:now+(interval==250?250-(input.AnimationClockMilliseconds??now)%250:interval is 50 or 100 or 500?interval-now%interval:interval);
        due=Math.Min(due,overlayDeadline);
        if(input.NpcImpactUntil>now)due=Math.Min(due,input.NpcImpactUntil);
        if(input.SnapshotDeadlineMilliseconds is {} deadline && deadline>now)due=Math.Min(due,deadline);
        return true;
    }

    private bool HasActiveEffects(WorldFrameInput input,long now)
    {
        if(input.Effects.Count>0)
            foreach(var effect in input.Effects)
                if(effect.FootprintDirection is null && effect.TerrainPress is null && Live(effect.StartedMilliseconds,effectDuration is null?long.MaxValue:effectDuration(effect.EffectId)??0,now))return true;
        if(input.PlayerEffects.Count>0)
            foreach(var effect in input.PlayerEffects)
                if(Live(effect.StartedMilliseconds,effect.DurationMilliseconds,now))return true;
        if(input.NpcEffects.Count>0)
            foreach(var effect in input.NpcEffects)
                if(Live(effect.StartedMilliseconds,effect.DurationMilliseconds,now))return true;
        if(input.RangedTraces is {Count:>0} traces)
            foreach(var trace in traces)
                if(trace.Active(now))return true;
        return false;
    }
    private static bool HasLocalDash(WorldFrameInput input,long now)
    {
        foreach(var actor in input.Actors)
            if(actor.Id==input.PlayerId && actor.DashPresentation is {} dash &&
                Live(dash.StartedMilliseconds,WorldDashPresentation.DurationMilliseconds,now))return true;
        return false;
    }
    private static bool HasRecentHit(IReadOnlyList<CombatHit> hits,long now)
    {
        for(var i=0;i<hits.Count;i++)
            if(Live(hits[i].StartedMilliseconds,1200,now))return true;
        return false;
    }
    private static long SpeechDeadline(long deadline,WorldSpeech? speech,long now)
        =>speech?.Active(now)==true?Math.Min(deadline,speech.StartedMilliseconds+speech.DurationMilliseconds):deadline;
    private static bool Recent(long? started,int duration,long now)=>started is {} at && Live(at,duration,now);
    private static bool Live(long at,long duration,long now)=>now>=at && now-at<duration;
    private static bool LocalChanged(WorldFrameInput a,WorldFrameInput b)
    {
        if(!ReferenceEquals(a.Map,b.Map) || a.SceneRevision!=b.SceneRevision || a.ViewRevision!=b.ViewRevision
            || a.Width!=b.Width || a.Height!=b.Height || a.Scale!=b.Scale || a.PlayerId!=b.PlayerId
            || a.MovementHeld!=b.MovementHeld || a.Destination!=b.Destination || a.Inspection!=b.Inspection
            || !Equals(a.MapView,b.MapView) || !Equals(a.Cutscene,b.Cutscene) || a.MapFollowsPlayer!=b.MapFollowsPlayer
            || a.LocalStepStartedMilliseconds!=b.LocalStepStartedMilliseconds || a.LocalPrediction!=b.LocalPrediction || a.MovementVia!=b.MovementVia || a.MovementDirection!=b.MovementDirection
            || a.MovementCorrectionRevision!=b.MovementCorrectionRevision || a.MovementLatencyId!=b.MovementLatencyId
            || a.AttackLatencyId!=b.AttackLatencyId || a.SpellHighlight!=b.SpellHighlight || a.ShowMapShadows!=b.ShowMapShadows)return true;
        WorldActor? before=null,after=null;
        foreach(var actor in a.Actors)if(actor.Id==a.PlayerId){before=actor;break;}
        foreach(var actor in b.Actors)if(actor.Id==b.PlayerId){after=actor;break;}
        return !Equals(before,after);
    }
    private static bool Same(WorldFrameInput a,WorldFrameInput b)=>ReferenceEquals(a.Map,b.Map) && a.SceneRevision==b.SceneRevision && a.ViewRevision==b.ViewRevision
        && a.Width==b.Width && a.Height==b.Height && a.Scale==b.Scale && ReferenceEquals(a.Actors,b.Actors) && ReferenceEquals(a.Npcs,b.Npcs)
        && ReferenceEquals(a.Items,b.Items) && ReferenceEquals(a.Doors,b.Doors) && Equals(a.Cutscene,b.Cutscene)
        && ReferenceEquals(a.Effects,b.Effects) && ReferenceEquals(a.PlayerEffects,b.PlayerEffects) && ReferenceEquals(a.NpcEffects,b.NpcEffects)
        && a.EntityCoverage==b.EntityCoverage && a.PlayerId==b.PlayerId && a.MovementHeld==b.MovementHeld && a.Destination==b.Destination && a.Inspection==b.Inspection
        && Equals(a.MapView,b.MapView) && a.MapFollowsPlayer==b.MapFollowsPlayer && a.LocalStepStartedMilliseconds==b.LocalStepStartedMilliseconds && a.LocalPrediction==b.LocalPrediction && a.MovementVia==b.MovementVia
        && a.MovementDirection==b.MovementDirection && a.MovementCorrectionRevision==b.MovementCorrectionRevision
        && ReferenceEquals(a.GroundDevices,b.GroundDevices) && ReferenceEquals(a.ArenaBoundaries,b.ArenaBoundaries) && ReferenceEquals(a.Resources,b.Resources) && ReferenceEquals(a.RangedTraces,b.RangedTraces) && ReferenceEquals(a.QuestNpcDefinitions,b.QuestNpcDefinitions)
        && a.ViewerAdministrativeRank==b.ViewerAdministrativeRank && a.NpcImpactUntil==b.NpcImpactUntil && a.ShowMapShadows==b.ShowMapShadows && a.SpellHighlight==b.SpellHighlight && a.SpellTargetViewportY==b.SpellTargetViewportY && a.MovementLatencyId==b.MovementLatencyId && a.AttackLatencyId==b.AttackLatencyId;
}
