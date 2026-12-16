using Endless.Apple.Protocol;

namespace Endless.Apple.World;

/// <summary>Session-local presentation clock for current continuous and occasional NPC idle styles.</summary>
public sealed class WorldNpcIdleAnimation
{
    private sealed class Entry(int definition,long presence,int chance,long tick)
    {
        public readonly int Definition=definition;
        public readonly long Presence=presence;
        public readonly int Chance=chance;
        public long Tick=tick;
        public int Phase;
        public bool Paused;
    }
    private readonly Dictionary<int,Entry> entries=[];
    private readonly HashSet<int> present=[];
    private readonly List<int> removed=[];
    private readonly Func<int,int> random;
    private WorldMap? map;
    public WorldNpcIdleAnimation(Func<int,int>? random=null)=>this.random=random??Random.Shared.Next;
    public bool AlternateFrame(WorldNpc npc)=>entries.TryGetValue(npc.Id,out var entry)
        && entry.Definition==npc.DefinitionId && entry.Presence==npc.AnimationStartedMilliseconds && entry.Phase>=2;

    public void Update(WorldMap current,IReadOnlyCollection<WorldNpc> npcs,Func<int,int> style,long milliseconds,Func<int,bool>? walking=null)
        => UpdateCore(current,npcs,milliseconds,null,null,0,style,walking);

    internal void UpdateRendered(WorldMap current, IReadOnlyCollection<WorldNpc> npcs, WorldArtwork artwork,
        long milliseconds, WorldMotion? motion, double seconds)
        => UpdateCore(current,npcs,milliseconds,artwork,motion,seconds,null,null);

    private void UpdateCore(WorldMap current, IReadOnlyCollection<WorldNpc> npcs, long milliseconds,
        WorldArtwork? artwork, WorldMotion? motion, double seconds, Func<int,int>? style, Func<int,bool>? walking)
    {
        // Environment-only map copies retain the loaded layer definitions.
        // A genuine map load creates new definitions and resets presentation.
        if(map is null || !ReferenceEquals(map.Layers,current.Layers)){entries.Clear();map=current;}
        present.Clear();
        var tick=milliseconds/100;
        foreach(var npc in npcs)
        {
            int idleStyle = artwork is null ? style!(npc.DefinitionId) : artwork.Npcs.IdleStyle(npc.DefinitionId);
            var chance=idleStyle switch {1=>1,2=>10,3=>25,4=>50,_=>0};
            if(chance==0 || npc.DiedMilliseconds is not null || present.Count>=1024)continue;
            present.Add(npc.Id);
            var paused=npc.ScenePose?.Active(milliseconds)==true || npc.StatusMode==4 || npc.AttackPhase(milliseconds)>=0 ||
                (artwork is null ? walking?.Invoke(npc.Id)==true : motion?.WalkingFrame(true,npc.Id,seconds) is not null);
            if(!entries.TryGetValue(npc.Id,out var entry) || entry.Definition!=npc.DefinitionId || entry.Presence!=npc.AnimationStartedMilliseconds || entry.Chance!=chance)
            {
                entries[npc.Id]=new(npc.DefinitionId,npc.AnimationStartedMilliseconds,chance,tick)
                    {Paused=paused,Phase=chance==1 && !paused && milliseconds>=npc.AnimationStartedMilliseconds?(int)((milliseconds-npc.AnimationStartedMilliseconds)/100%5):0};
                continue;
            }
            var elapsed=tick-entry.Tick;
            // The desktop advances on its100ms update, not every draw. Discard
            // hidden/background gaps rather than rolling thousands of random
            // actions on return; ordinary skipped render frames catch up at most1s.
            if(!paused && !entry.Paused && elapsed is >0 and <=10)
                for(var i=0L;i<elapsed;i++)
                    if(entry.Phase>0)entry.Phase=entry.Phase==4?0:entry.Phase+1;
                    else if(chance==1 || random(chance)==0)entry.Phase=1;
            entry.Tick=tick;entry.Paused=paused;
        }
        removed.Clear();foreach(var id in entries.Keys)if(!present.Contains(id))removed.Add(id);
        foreach(var id in removed)entries.Remove(id);
    }
}
