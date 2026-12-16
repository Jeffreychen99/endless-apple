namespace Endless.Apple.Playtest;

/// <summary>Search viewpoints covering every tile within the current13-tile item view.</summary>
public static class PlaytestGroundSearch
{
    public const int ViewRange=13;
    public static IEnumerable<(int Id,int X,int Y)> Points(int width,int height)
    {
        for(var row=0;row<(height+ViewRange-1)/ViewRange;row++)
            for(var column=0;column<(width+ViewRange-1)/ViewRange;column++)
            {
                var x=Math.Min(width-1,column*ViewRange+ViewRange/2);
                var y=Math.Min(height-1,row*ViewRange+ViewRange/2);
                yield return(y*width+x,x,y);
            }
    }
}
