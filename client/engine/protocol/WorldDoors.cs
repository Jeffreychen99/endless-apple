using System.Collections.Frozen;
namespace Endless.Apple.Protocol;

/// <summary>Server-confirmed door state, owned by the world session reader.</summary>
public sealed class WorldDoors(Func<long>? clock = null)
{
    private readonly Dictionary<(int X,int Y),long> open = new();
    private long Now => clock?.Invoke() ?? Environment.TickCount64;
    public bool IsOpen(int x,int y,bool initiallyOpen=false) => open.TryGetValue((x,y),out var until) ? until > Now : initiallyOpen;
    private FrozenSet<(int X,int Y)> snapshot=FrozenSet<(int X,int Y)>.Empty;
    private long snapshotExpires=long.MinValue;
    private bool snapshotDirty=true;
    public IReadOnlySet<(int X,int Y)> Snapshot()
    {
        var now=Now;
        if(!snapshotDirty && now<snapshotExpires)return snapshot;
        var active=open.Where(p=>p.Value>now).Select(p=>p.Key).ToArray();
        if(!snapshot.SetEquals(active))snapshot=active.ToFrozenSet();
        snapshotExpires=open.Values.Where(until=>until>now).DefaultIfEmpty(long.MaxValue).Min();
        snapshotDirty=false;return snapshot;
    }
    public void Clear(){open.Clear();snapshot=FrozenSet<(int X,int Y)>.Empty;snapshotDirty=false;snapshotExpires=long.MaxValue;}

    public long? NextVisualChangeMilliseconds {get{Snapshot();return snapshotExpires==long.MaxValue?null:snapshotExpires;}}

    public int NewlyOpened {get;private set;}
    public bool Apply(ReadOnlySpan<byte> packet)
    {
        NewlyOpened=0;
        if (packet.Length<2 || packet[1]!=213 || packet[0] is not (21 or 36)) return false;
        var stride=packet[0]==21 ? 3 : 2;
        if ((packet.Length-2)%stride!=0 || (packet.Length-2)/stride>1024)
            throw new InvalidDataException("Invalid door update batch.");
        var updates=new List<(int X,int Y,bool Open)>();
        for(var offset=2;offset<packet.Length;offset+=stride)
        {
            var x=EoWire.Number(packet.Slice(offset,1));
            var y=EoWire.Number(packet.Slice(offset+1,1));
            var state=stride==3 ? EoWire.Number(packet.Slice(offset+2,1)) : 1;
            // Current524dab..524e66 retains the whole state char;468102
            // stores it without a binary restriction. Zero alone is closed.
            if(x>249 || y>249) throw new InvalidDataException("Invalid door state.");
            updates.Add((x,y,state>0));
        }
        var now=Now;
        snapshotDirty=true;
        if(open.Count+updates.Select(p=>(p.X,p.Y)).Distinct().Count(p=>!open.ContainsKey(p))>1024)
            throw new InvalidDataException("Too many open doors.");
        foreach(var update in updates)
        {
            var key=(update.X,update.Y);
            if(update.Open && !IsOpen(update.X,update.Y))NewlyOpened++;
            if(!update.Open) open[key]=long.MinValue;
            // 21/213 sets persistent state; 36/213 starts a 40-tick timer only
            // on a closed door. Current782fec initializes hold=4 seconds;
            //468130 sets40 countdown ticks, advanced by46f216 at100ms.
            else if(stride==3) open[key]=long.MaxValue;
            else if(!IsOpen(update.X,update.Y)) open[key]=now+4000;
        }
        return updates.Count>0;
    }
}
