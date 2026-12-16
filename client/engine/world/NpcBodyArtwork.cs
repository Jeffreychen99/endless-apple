namespace Endless.Apple.World;

/// <summary>Keep a known NPC visible when optional action/orientation art is blank.</summary>
public static class NpcBodyArtwork
{
    public static int? VisibleGraphic(int basis,bool back,int requested,Func<int,bool> visible)
    {
        if(visible(requested))return requested;
        var standing=basis+(back?2:0);
        if(standing!=requested && visible(standing))return standing;
        var opposite=basis+(back?0:2);
        return opposite!=requested && visible(opposite)?opposite:null;
    }
}
