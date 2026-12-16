using Endless.Apple.Protocol;
using Endless.Apple.World;
internal static class MapLoopTests
{
    internal static int Run(string root)
    {
        var checks=0;void Check(bool value,string why){if(!value)throw new Exception(why);checks++;}
        WorldMap Load(int id)=>WorldMap.Load(File.ReadAllBytes(Path.Combine(root,$"data/maps/{id:00000}.emf")));
        var aeven=Load(15);var intro=Load(1);
        var theatre=Load(660);
        Check(theatre.NpcPlacements.Any(n=>n.DefinitionId==875 && n.InstanceKey==1 && n.X==30 && n.Y==20)
            && theatre.SceneNpcInstanceId(875)==60001,"official Theatre NPC placement retains interaction key1");

        var header=File.ReadAllBytes(Path.Combine(root,"data/maps/00015.emf"));
        header[77]=2;header[78]=7;header[79]=5;
        Check(WorldMap.Load(header) is {TerrainMovementMode:1,RestrictsInvitationsInGhostMode:true,BlocksGroundDrops:true,BlocksFastTravel:false},
            "EMF byte78 distinguishes invitation, drop and travel restrictions");
        Check(WorldMap.Load(header).AllowsPlayerGhostWalk,"EMF byte79 bit2 enables the player-only ghost mode");
        header[79]=3;header[80]=2;
        Check(WorldMap.Load(header) is {MutesPlayerSteps:true,AllowsPlayerGhostWalk:false,AllowsAnyChairSide:true},
            "EMF byte79 bit1 mutes step sounds; byte80 bit0 relaxes chair approach sides");
        header[79]=9;header[80]=33;
        Check(WorldMap.Load(header) is {MutesPlayerSteps:false,AllowsAnyChairSide:false},
            "unrelated EMF bits do not alter step sounds or chair sides");
        Check(!WorldMap.Load(header).AllowsPlayerGhostWalk,"EMF byte79 bit3 alone does not affect collision");
        Check(aeven.MusicId==8 && aeven.MusicControl==0 && aeven.AmbientLoops==new MapLoopSounds(12,13,16),"official Aeven selects MIDI8/control0 and three ambient loops");
        Check(intro.MusicId==0 && intro.MusicControl==0 && intro.AmbientLoops==new MapLoopSounds(8,0,0),"MIDI track/control are independent from the following loop bytes");
        var map=aeven with{AmbientLoops=new(1,2,3,4),TileTypes=new Dictionary<(int,int),int>{[(5,5)]=89,[(16,16)]=89,[(8,5)]=90,[(5,8)]=92,[(5,6)]=88}};
        var mix=MapLoopMixer.Resolve(map,5,5,75);
        Check(mix.First==new MapLoopTarget(1,-600) && mix.Second==new MapLoopTarget(2,-1050) && mix.Third==default && mix.Fourth==new MapLoopTarget(4,-1050),"four native slots use only matching hotspots and the exact volume formula");
        Check(MapLoopMixer.Resolve(map,16,16,100).First==new MapLoopTarget(1,0),"nearest hotspot wins within one loop slot");
        Check(MapLoopMixer.Resolve(map,37,16,100).First==new MapLoopTarget(1,-3500) && MapLoopMixer.Resolve(map,38,16,100).First==default,"native hotspot range excludes distance22");
        Check(MapLoopMixer.Resolve(map,5,5,0)==default && MapLoopMixer.Resolve(map with{AmbientLoops=default},5,5,100)==default,"muting or no loop slots avoids mixing");
        Check(MapLoopMixer.AdvanceLevel(-1000,-800,false)==-800 && MapLoopMixer.AdvanceLevel(-1000,-1100,false)==-1100 &&
            MapLoopMixer.AdvanceLevel(-1000,-4600,true)==-1600,"the mixer uses native200-unit changes and faster600-unit release");
        Check(Math.Abs(MapLoopMixer.Gain(-2000)-.1f)<.00001f && MapLoopMixer.Gain(100)==1,"DirectSound hundredths of a decibel map to amplitude");
        var before=GC.GetAllocatedBytesForCurrentThread();
        for(var i=0;i<1000;i++)MapLoopMixer.Resolve(map,5,5,75);
        Check(GC.GetAllocatedBytesForCurrentThread()==before,"indexed hotspot selection allocates nothing after preparation");
        var audibleMaps=0;var loops=new HashSet<int>();
        foreach(var file in Directory.EnumerateFiles(Path.Combine(root,"data/maps"),"*.emf"))
        {
            var current=WorldMap.Load(File.ReadAllBytes(file));var audible=false;
            Check(current.MusicControl is >=0 and <=6,"every shipped map has a valid official MIDI policy");
            if(current.MusicId>0)Check(File.Exists(Path.Combine(root,$"mfx/client/mfx{current.MusicId:000}.mid")),"every shipped map MIDI reference resolves to a real track");
            foreach(var tile in current.TileTypes)
            {
                var slot=tile.Value-89;if((uint)slot>=MapLoopMixer.SlotCount)continue;
                var id=current.AmbientLoops[slot];if(id<=0)continue;
                var target=MapLoopMixer.Resolve(current,tile.Key.Item1,tile.Key.Item2,100)[slot];
                Check(target==new MapLoopTarget(id,0),"a shipped hotspot resolves its original loop ID at full gain");
                loops.Add(id);audible=true;
            }
            if(audible)audibleMaps++;
        }
        foreach(var id in loops)Check(File.Exists(Path.Combine(root,WorldSceneSound.RelativePath(id,WorldSoundBank.Loop)!)),"a selected original loop asset exists");
        Check(audibleMaps>0 && loops.Count>0,"official corpus contains playable loop hotspots");
        Console.WriteLine($"Native ambient loops: {audibleMaps} original maps, {loops.Count} unique referenced waves.");
        return checks;
    }
}
