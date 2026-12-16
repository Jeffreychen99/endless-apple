using Endless.Apple.Protocol;
namespace Endless.Apple.World;

/// <summary>Verified official route crops, using the mobile confirmed-segment presentation lifetime.</summary>
public static class DashTrailPresentation
{
    private static readonly CharacterLayer[] layers=Enumerable.Range(0,12).Select(i=>
        new CharacterLayer(3,13,-16,-64,false,1+33*(i%3),155+75*(i/3),32,74,60)).ToArray();
    public static bool TryGet(WorldActor actor,long now,out int direction,out int distance)
    {
        direction=distance=0;
        if(actor.Dead || actor.Sitting || actor.DashPresentation is not {} dash
            || actor.X!=dash.ToX || actor.Y!=dash.ToY)return false;
        var age=now-dash.StartedMilliseconds;
        distance=Math.Abs(dash.ToX-dash.FromX)+Math.Abs(dash.ToY-dash.FromY);
        if(age<0 || age>=WorldMotion.DashMilliseconds || distance is <1 or >3
            || dash.FromX!=dash.ToX && dash.FromY!=dash.ToY)return false;
        direction=dash.ToX<dash.FromX?1:dash.ToX>dash.FromX?3:dash.ToY<dash.FromY?2:0;
        return true;
    }
    public static bool HasReached(WorldActor actor,int index,ScenePosition body)
    {
        if(actor.DashPresentation is not {} dash)return false;
        var distance=Math.Abs(dash.ToX-dash.FromX)+Math.Abs(dash.ToY-dash.FromY);
        var travelled=(body.X-dash.FromX)*Math.Sign(dash.ToX-dash.FromX)
            +(body.Y-dash.FromY)*Math.Sign(dash.ToY-dash.FromY);
        return index>=0 && index<=distance && travelled>0 && index<=travelled;
    }
    public static int Part(int direction,int index,int distance)
    {
        if(direction is <0 or >3 || distance is <1 or >3 || index<0 || index>distance)throw new ArgumentOutOfRangeException();
        // Official5a8cc0..5a8cf0: endpoints reverse for up/right; every interior tile is1.
        return index==0?(direction<=1?2:0):index==distance?(direction<=1?0:2):1;
    }
    // Official4b4dc0 and4105d4: original gfx003/13, cyan key, strength60.
    public static CharacterLayer Layer(int direction,int part)
    {
        if(direction is <0 or >3 || part is <0 or >2)throw new ArgumentOutOfRangeException();
        return layers[direction*3+part];
    }
}
