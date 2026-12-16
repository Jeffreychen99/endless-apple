namespace Endless.Apple.World;

/// <summary>A visible identity to mark, separate from protocol target consent.</summary>
public sealed record WorldSpellHighlight(bool Npc,int Id,string Name,int? DefinitionId=null);

/// <summary>Temporary spell-review framing; never changes the retained inspection camera.</summary>
public static class WorldTargetFraming
{
    public static WorldCamera Frame(WorldCamera normal,ScenePosition target,double scale,double groundFraction)
    {
        if(!double.IsFinite(scale) || scale<=0 || !double.IsFinite(groundFraction))return normal;
        var shift=(.5-Math.Clamp(groundFraction,0,1))*normal.Height/(32*scale);
        return new(target.X+shift,target.Y+shift,normal.Width,normal.Height);
    }
}
