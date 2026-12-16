namespace Endless.Apple.Protocol;

public readonly record struct MapMechanismState(bool Active,int Dial,int LifetimeUnits);

// The Windows map owns 1,000 numeric switch slots. Only the first 200 survive a map load.
// Physical lever/dial states form a separate map-local collection.
internal sealed class WorldMapSwitches
{
    private const int Count=1000,MapStart=200;
    private byte[] values=new byte[Count];
    public ReadOnlyMemory<byte> Snapshot=>values;
    private IReadOnlyDictionary<int,MapMechanismState> mechanisms=new System.Collections.ObjectModel.ReadOnlyDictionary<int,MapMechanismState>(new Dictionary<int,MapMechanismState>());
    public IReadOnlyDictionary<int,MapMechanismState> Mechanisms=>mechanisms;
    private readonly Dictionary<int,long> mechanismDeadlines=[];
    private long nextMechanismDeadline=long.MaxValue;
    private const int TimerSoundInterval=5*RechargedWorldState.ActorTickMilliseconds;
    private readonly Dictionary<int,long> mechanismSoundDeadlines=[];
    private long nextMechanismSound=long.MaxValue;
    internal IReadOnlyList<int> TakeTimerSoundIds(long now)
    {
        if(now<nextMechanismSound)return Array.Empty<int>();
        List<int>? due=null;
        foreach(var pair in mechanismSoundDeadlines.ToArray())
        {
            if(now<pair.Value)continue;
            var end=mechanismDeadlines.GetValueOrDefault(pair.Key,long.MinValue);
            // Consume elapsed ticks once, without replaying old sounds after suspension.
            if(now<end+RechargedWorldState.ActorTickMilliseconds)(due??=[]).Add(pair.Key);
            var next=pair.Value+((now-pair.Value)/TimerSoundInterval+1)*TimerSoundInterval;
            if(next>end)mechanismSoundDeadlines.Remove(pair.Key);else mechanismSoundDeadlines[pair.Key]=next;
        }
        nextMechanismSound=mechanismSoundDeadlines.Count==0?long.MaxValue:mechanismSoundDeadlines.Values.Min();
        return due is null?Array.Empty<int>():due;
    }
    private static long Deadline(int lifetime,long now)
    {
        // 468434 stores lifetime<<4 in a16-bit counter; 46efd8 decrements it
        // on the shared100ms map tick. Zero means no local reset.
        var ticks=unchecked((ushort)(lifetime<<4));
        return ticks==0?long.MaxValue:RechargedWorldState.ActorTickDeadline(now,ticks*(long)RechargedWorldState.ActorTickMilliseconds);
    }
    private void SetDeadline(int id,MapMechanismState state,long now)
    {
        var deadline=state.Active?Deadline(state.LifetimeUnits,now):long.MaxValue;
        if(deadline==long.MaxValue)mechanismDeadlines.Remove(id);else mechanismDeadlines[id]=deadline;
        nextMechanismDeadline=mechanismDeadlines.Count==0?long.MaxValue:mechanismDeadlines.Values.Min();
        if(deadline==long.MaxValue)mechanismSoundDeadlines.Remove(id);
        else
        {
            var ticks=unchecked((ushort)(state.LifetimeUnits<<4));
            mechanismSoundDeadlines[id]=deadline-((ticks-1)/5)*TimerSoundInterval;
        }
        nextMechanismSound=mechanismSoundDeadlines.Count==0?long.MaxValue:mechanismSoundDeadlines.Values.Min();
    }
    public bool ExpireMechanisms(long now)
    {
        if(now<nextMechanismDeadline)return false;
        Dictionary<int,MapMechanismState>? next=null;
        foreach(var pair in mechanismDeadlines)
        {
            if(now<pair.Value)continue;
            next??=new(mechanisms);
            next[pair.Key]=next[pair.Key] with {Active=false,LifetimeUnits=0};
        }
        if(next is null)return false;
        foreach(var pair in mechanismDeadlines.ToArray())if(now>=pair.Value)mechanismDeadlines.Remove(pair.Key);
        nextMechanismDeadline=mechanismDeadlines.Count==0?long.MaxValue:mechanismDeadlines.Values.Min();
        mechanisms=new System.Collections.ObjectModel.ReadOnlyDictionary<int,MapMechanismState>(next);
        return true;
    }
    public bool ApplyMechanism(ReadOnlySpan<byte> data,long now=0)
    {
        if(data.Length is not (3 or 5))return false;
        try
        {
            var r=new EoSpanReader(data);var id=r.ReadNumber(1);var active=r.ReadNumber(1)!=0;
            var dial=r.ReadNumber(1);var lifetime=r.Remaining==2?r.ReadNumber(2):0;
            var state=new MapMechanismState(active,dial,active?lifetime:0);
            SetDeadline(id,state,now);
            if(mechanisms.TryGetValue(id,out var old) && old==state)return true;
            var next=new Dictionary<int,MapMechanismState>(mechanisms){[id]=state};
            mechanisms=new System.Collections.ObjectModel.ReadOnlyDictionary<int,MapMechanismState>(next);return true;
        }
        catch(InvalidDataException){return false;}
    }

    public bool Apply(byte action,ReadOnlySpan<byte> data)
    {
        if(action==241 && (data.Length%3!=0 || data.Length>Count*3) || action==242 && data.Length>Count)return false;
        var next=(byte[])values.Clone();
        try
        {
            if(action==241)ReadPairs(next,data);
            else if(action==242)
            {
                for(int i=0;i<data.Length;i++)next[i]=(byte)EoWire.Number(data.Slice(i,1));
            }
            else return false;
        }
        catch(InvalidDataException){return false;}
        Publish(next);return true;
    }

    private static void ReadPairs(byte[] next,ReadOnlySpan<byte> data)
    {
        var r=new EoSpanReader(data);
        while(r.Remaining>0)
        {
            int id=r.ReadNumber(2),value=r.ReadNumber(1);
            if(id<Count)next[id]=(byte)value;
        }
    }
    public void EnterMap(ReadOnlySpan<byte> tail,long now=0)
    {
        var next=new byte[Count];values.AsSpan(0,MapStart).CopyTo(next);
        var objects=new Dictionary<int,MapMechanismState>();
        try
        {
            var r=new EoSpanReader(tail);
            if(r.Remaining>=2)
            {
                var count=r.ReadNumber(2);
                for(var i=0;i<count;i++)
                {
                    var id=r.ReadNumber(1);var active=r.ReadNumber(1)!=0;var dial=r.ReadNumber(1);var lifetime=r.ReadNumber(2);
                    objects[id]=new(active,dial,active?lifetime:0);
                }
            }
            if(r.Remaining>=2)r.Skip(r.ReadNumber(2)*2);
            if(r.Remaining>=2)ReadPairs(next,r.ReadBytes(r.ReadNumber(1)*3));
        }
        catch(InvalidDataException){Array.Clear(next,MapStart,Count-MapStart);values.AsSpan(0,MapStart).CopyTo(next);objects.Clear();}
        mechanismDeadlines.Clear();nextMechanismDeadline=long.MaxValue;
        mechanismSoundDeadlines.Clear();nextMechanismSound=long.MaxValue;
        foreach(var pair in objects)SetDeadline(pair.Key,pair.Value,now);
        mechanisms=new System.Collections.ObjectModel.ReadOnlyDictionary<int,MapMechanismState>(objects);
        Publish(next);
    }
    public void Set(int id,int value)
    {
        if(id is <0 or >=Count || value is <0 or >252 || values[id]==value)return;
        var next=(byte[])values.Clone();next[id]=(byte)value;values=next;
    }
    private void Publish(byte[] next){if(!next.AsSpan().SequenceEqual(values))values=next;}
}
public sealed partial class RechargedWorldState
{
    private WorldMapSwitches switches=new();
    public ReadOnlyMemory<byte> MapSwitchValues=>switches.Snapshot;
    public IReadOnlyDictionary<int,MapMechanismState> MapMechanismStates=>switches.Mechanisms;
}
