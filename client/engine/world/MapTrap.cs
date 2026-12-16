using Endless.Apple.Protocol;

namespace Endless.Apple.World;

/// <summary>Timed map object from the original sparse trap layer.</summary>
public sealed record MapTrap(int X,int Y,int Kind,int Phase,int Length,int Repetitions,int Mirror,int Mode,int Operand)
{
    internal static MapTrap Decode(int x,int y,int kind,int timing,int mode)
    {
        var repetitions=8>>Math.Min(3,timing%96/16);
        return new(x,y,kind,timing%16,mode%16,repetitions,mode%64/16,timing/96,mode/64);
    }

    // 788f84: some records additionally open on the reverse half of the cycle.
    public bool Active(int variant)=>Evaluate(variant,out _);
    internal bool Evaluate(int variant,out bool? hold)
    {
        // The mirrored early returns deliberately preserve the previous latch.
        hold=null;
        if(Mirror==1)
        {
            if(Repetitions==1)
            {
                if(variant<9 ? variant==Phase : variant<16 && Phase==16-variant)return true;
            }
            else
            {
                var folded=variant>7?variant-8:variant;
                if(folded<5 ? folded==Phase : folded<8 && Phase==8-folded)return true;
            }
        }
        hold=Length>0 && Regular(variant) && Regular(variant+1);
        return Regular(variant);
    }

    // 40f5bd–40f6c0. A sustained mode-zero phase holds its object
    // through the inter-packet gap; modes two and three use player occupancy alone.
    public bool Visible(int variant,bool pulse,bool playerPresent,bool phaseReceived=true,bool? held=null)=>Mode switch
    {
        0=>phaseReceived && (pulse && Active(variant) || (held??(Length>0 && Regular(variant) && Regular(variant+1)))),
        1=>pulse && Active(variant) && playerPresent,
        2 or 3=>playerPresent,
        _=>false
    };
    private bool Regular(int variant)=>((variant-Phase)&15)%(16/Repetitions)<=Length;

    public static bool PlayerPresent(IEnumerable<WorldActor> actors,int x,int y,bool positiveId=false)
    {
        if(actors is IReadOnlyList<WorldActor> list)
        {
            for(var i=0;i<list.Count;i++)
            {
                var actor=list[i];
                if(actor.X==x && actor.Y==y && (!positiveId || actor.Id>0))return true;
            }
            return false;
        }
        foreach(var actor in actors)
            if(actor.X==x && actor.Y==y && (!positiveId || actor.Id>0))return true;
        return false;
    }

    public static WorldSoundCue[] Sounds(WorldMap map,int variant,int x,int y,IReadOnlyCollection<WorldActor> actors)
    {
        if(map.Traps.Count==0)return [];
        Span<int> levels=stackalloc int[10];
        levels.Fill(-3000);
        foreach(var trap in map.Traps)
        {
            if((uint)trap.Kind>=levels.Length || trap.Mode>1 || !trap.Active(variant))continue;
            var distance=Math.Abs(trap.X-x)+Math.Abs(trap.Y-y);
            if(distance>=13)continue;
            if(trap.Mode==1 && !PlayerPresent(actors,trap.X,trap.Y,positiveId:true))continue;
            levels[trap.Kind]=Math.Max(levels[trap.Kind],-1000-160*distance);
        }
        List<WorldSoundCue>? cues=null;
        for(var kind=0;kind<levels.Length;kind++)
        {
            if(levels[kind]<=-3000)continue;
            var id=kind switch {1=>127,3=>126,_=>36};
            (cues??=[]).Add(new(id,MapLoopMixer.Gain(levels[kind])){Bank=WorldSoundBank.Client});
        }
        return cues?.ToArray()??[];
    }
}
