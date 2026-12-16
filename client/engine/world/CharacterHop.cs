using Endless.Apple.Protocol;

namespace Endless.Apple.World;

/// <summary>Desktop stepping-stone presentation, adapted to current map metadata and continuous ground travel.</summary>
public static class CharacterHop
{
    // Current0.4.58: 4e51f2/50bea9 select movement mode1 for tile33;
    // 5a6ed2 raises the character. Classic MonoGame calls its tile29 Jump.
    public static bool IsHopTile(WorldMap map,int x,int y)=>map.TileTypes.GetValueOrDefault((x,y))==33;

    public static int DesktopStepTile(WorldMap map,int x,int y)=>map.TerrainMovementMode is >=1 and <=3
        ?32+map.TerrainMovementMode:map.TileTypes.GetValueOrDefault((x,y));

    public static int? DesktopStepCue(WorldMap map,int fromX,int fromY,int toX,int toY,bool remote)
    {
        if(map.MutesPlayerSteps)return null;
        var destination=StepMode(toX,toY);
        // Local 4e6d8b reads the destination. Remote 50dc06–50dd20
        // checks both tiles, with the later special mode taking precedence.
        var mode=remote?Math.Max(destination,StepMode(fromX,fromY)):destination;
        return mode switch {1=>32,2=>88,3=>110,_=>null};
        int StepMode(int x,int y)=>DesktopStepTile(map,x,y) switch {33=>1,34=>2,35=>3,_=>0};
    }

    public static int? DesktopSurfaceCue(WorldMap map,int x,int y)
    {
        if(DesktopStepTile(map,x,y) is 30 or >=33 and <=35)return null;
        return map.GroundGraphicAt(x,y) switch {1598=>2,>=1599 and <=1607 and not 1604=>1,_=>null};
    }

    public static int Height(WorldMap map,WorldMotion? motion,WorldActor actor,double seconds,long now,bool desktop=false)
    {
        if(actor.Sitting || actor.Dead || actor.DashPresentation is {} dash && now-dash.StartedMilliseconds is >=0 and <WorldMotion.DashMilliseconds || CharacterCastPresentation.Visible(actor,now)
            || actor.AttackStartedMilliseconds is {} attack && now-attack is >=0 and <400
            || motion?.WalkingEdge(false,actor.Id,seconds) is not {} edge)return 0;
        bool IsHop(ScenePosition point)=>desktop?DesktopStepTile(map,(int)point.X,(int)point.Y)==33:IsHopTile(map,(int)point.X,(int)point.Y);
        if(!IsHop(edge.From) && !IsHop(edge.To))return 0;
        // Adapt Ethan's 0/8/16/16/8/0 profile to the existing tile cadence.
        // Ground distance keeps the arc continuous through acknowledgements,
        // held joins, corner retention and the compressed release settlement.
        var phase=edge.Progress*5;
        return (int)Math.Round(phase<2?phase*8:phase<=3?16:(5-phase)*8);
    }
}
