namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    private readonly Dictionary<(int X,int Y,int Kind),WorldSceneEffect> footprints=new();
    private readonly Dictionary<(int X,int Y),WorldSceneEffect> terrainPresses=new();
    public Func<int,int,bool>? FootprintTrailTile {get;set;}
    public Func<int,int>? NpcTrackStyle {get;set;}
    public Func<int,int,int>? FootprintKind {get;set;}
    public WorldSceneEffect[] WorldEffects
    {
        get
        {
            var now=NowMilliseconds;
            PruneFootprints(now);
            foreach(var pair in terrainPresses)
                if(pair.Value.TerrainPress is {Held:false} press && press.FrameAt(now)==0)terrainPresses.Remove(pair.Key);
            if(footprints.Count==0 && terrainPresses.Count==0)return worldEffects.ToArray();
            return [..worldEffects,..footprints.Values.DistinctBy(mark=>(mark.X,mark.Y)),..terrainPresses.Values];
        }
    }
    public long? NextTerrainMarkChangeMilliseconds
    {
        get
        {
            var now=NowMilliseconds;
            long? first=null;
            foreach(var mark in footprints.Values)
            {
                var expiry=mark.StartedMilliseconds+WorldSceneEffect.FootprintLifetimeMilliseconds;
                if(mark.FootprintKind==1)
                {
                    var age=now-mark.StartedMilliseconds;
                    expiry=age<WorldSceneEffect.FootprintFadeStartMilliseconds?mark.StartedMilliseconds+WorldSceneEffect.FootprintFadeStartMilliseconds:
                        age<WorldSceneEffect.FootprintFadeEndMilliseconds?mark.StartedMilliseconds+WorldSceneEffect.FootprintFadeEndMilliseconds:expiry;
                }
                if(first is null || expiry<first)first=expiry;
            }
            foreach(var mark in terrainPresses.Values)
                if(mark.TerrainPress?.NextChange(now) is {} due && (first is null || due<first))first=due;
            return first;
        }
    }
    private void UpdateTerrainPress(int fromX,int fromY,int toX,int toY)
    {
        if(FootprintKind is not {} kind)return;
        var now=NowMilliseconds;
        if(terrainPresses.TryGetValue((fromX,fromY),out var previous) && previous.TerrainPress is {} press)
        {
            var frame=press.FrameAt(now);
            if(frame==0)terrainPresses.Remove((fromX,fromY));
            else terrainPresses[(fromX,fromY)]=previous with {TerrainPress=new(now,false,frame)};
        }
        if(kind(toX,toY)!=3)return;
        if(terrainPresses.Count>=256 && !terrainPresses.ContainsKey((toX,toY)))
            terrainPresses.Remove(terrainPresses.MinBy(pair=>pair.Value.TerrainPress!.ChangedMilliseconds).Key);
        terrainPresses[(toX,toY)]=new(0,toX,toY,now){TerrainPress=new(now,true)};
    }
    private void PruneFootprints(long now)
    {
        // Dictionary enumeration permits removals on .NET 8 and later.
        foreach(var pair in footprints)
            if(now-pair.Value.StartedMilliseconds>=WorldSceneEffect.FootprintLifetimeMilliseconds)footprints.Remove(pair.Key);
    }
    private void PresentFootprint(int id,int x,int y,int direction)
    {
        if(FootprintTrailTile is null && FootprintKind is null || !actors.TryGetValue(id,out var actor))return;
        var steps=FootprintTrailTile?.Invoke(x,y)==true?4:actor.FootprintSteps;
        var kind=steps>0?2:FootprintKind?.Invoke(x,y)??0;
        if(kind is not (1 or 2))return;
        if(steps>0)
        {
            actors[id]=actor with {FootprintSteps=steps-1};
            QueueWorldEffectSound(3,x,y,WorldSoundBank.Footstep);
        }
        AddFootprint(x,y,direction,kind);
    }
    private void PresentNpcTerrainStep(WorldNpc previous,WorldNpc current)
    {
        if(FootprintKind is not {} terrainKind)return;
        var kind=terrainKind(previous.X,previous.Y);
        if(kind is 1 or 2)AddFootprint(previous.X,previous.Y,current.Direction,kind,NpcTrackStyle?.Invoke(current.DefinitionId)??0);
        UpdateTerrainPress(previous.X,previous.Y,current.X,current.Y);
    }
    private void AddFootprint(int x,int y,int direction,int kind,int trackStyle=0)
    {
        var now=NowMilliseconds;
        PruneFootprints(now);
        var tile=(x,y,kind);
        if(footprints.Count>=256 && !footprints.ContainsKey(tile))
            footprints.Remove(footprints.MinBy(pair=>pair.Value.StartedMilliseconds).Key);
        footprints[tile]=new(0,x,y,now){FootprintDirection=direction,FootprintKind=kind,TrackStyle=trackStyle};
    }
    private void ClearTerrainMarks()
    {
        footprints.Clear();terrainPresses.Clear();
        if(FootprintTrailTile is null)return;
        foreach(var (id,actor) in actors)
            if(actor.FootprintSteps!=0)actors[id]=actor with {FootprintSteps=0};
    }
}
