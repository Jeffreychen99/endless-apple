using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class WorldPresentationTests
{
    public static int Run(string? root)
    {
        var checks=0;void Check(bool value,string why){if(!value)throw new Exception("World presentation: "+why);checks++;}
        byte[] N(int n,int width=1)=>EoWire.Number(n,width);
        byte[] Actor(int id,int flags=0)
        {
            var data=Enumerable.Repeat((byte)1,52).ToArray();N(id,2).CopyTo(data,0);N(100,3).CopyTo(data,18);N(100,3).CopyTo(data,21);N(flags).CopyTo(data,10);
            return [13,224,..System.Text.Encoding.ASCII.GetBytes("Offline"+id),255,..data,255];
        }
        var filterTable=new List<byte>([69,68,83,5,2,..N(0,2),..N(3,2)]);
        void AddRuleField(string field)
        {
            var decoded=System.Text.Encoding.Latin1.GetBytes(field);
            var encoded=decoded.ToArray();
            for(var i=0;i+1<decoded.Length;i++)encoded[i]=unchecked((byte)(decoded[i]+decoded[i+1]-((i+1)%3==0?1:0)));
            filterTable.AddRange(N(encoded.Length));filterTable.AddRange(encoded);
        }
        foreach(var field in new[]{"xyz","ok","0","0","example","sample","2","0","MIXED","unused","0","0"})AddRuleField(field);
        var filter=DesktopChatFilter.Parse(filterTable.ToArray());
        Check(filter.Filter("XYZ example xyzz",new(0))=="XYZ example xyzz" &&
            filter.Filter("XYZ example xyzz",new(1))=="ok example xyzz" &&
            filter.Filter("XYZ example xyzz",new(3))=="ok sample xyzz","original filter levels, case and short token boundary");
        if(root is not null)
        {
            Check(DesktopChatFilter.Load(root).Filter("Hello",new(1))=="Hello","shipped base chat table parses");
            var english=DialogCatalog.Load(root);
            for(var language=1;language<=3;language++)
            {
                var translated=DialogCatalog.Load(root,language);
                Check(translated.Count==english.Count && translated.Find(1)!=english.Find(1) &&
                    translated.Label(922) is not null,"shipped dialog and label IDs retain their translated entries");
            }
        }
        Check(filter.Filter("ex.am.ple!",new(3,ReplacementMode:1,MatchMode:2))=="**",
            "server fuzzy mode can filter a punctuated pattern and replace its whole token");
        var fuzzyPolicy=new WorldChatFilterPolicy(3,ReplacementMode:1,MatchMode:2,GapLimit:1);
        Check(filter.Filter("x.y.z!",fuzzyPolicy)=="**" &&
            filter.Filter("x yz",fuzzyPolicy)=="x yz" &&
            filter.Filter("ex a m ple",fuzzyPolicy)=="ex a m ple",
            "Windows fuzzy matching ignores punctuation but counts spaces against its gap budget");
        Check(filter.Filter("MIXED Mixed mixed",new(1))=="MIXED Mixed mixed",
            "Windows folds ASCII in the message while retaining the shipped rule spelling");
        Check(filter.Filter("xyzz xyz",new(1))=="xyzz xyz" &&
            filter.Filter("xyz xyz",new(1,ReplacementMode:0,MatchMode:1))=="",
            "Windows checks the first literal short match and reevaluates a rule after each replacement");
        Check(filter.Filter("zzzzzzzzzzzzzzzzzz",new(0))=="" && filter.Filter("aaaa",new(0))=="",
            "desktop suppresses repetitive short and long chat even with the word rules off");
        var world=new RechargedWorldState(42){ChatFilterLevel=1,FilterChatText=filter.Filter};world.Apply(Actor(42));
        Check(world.Apply([21,200,..N(42,2),.. "XYZ"u8.ToArray()]) &&
            world.ChatEntries[^1] is {Message:"XYZ",DisplayMessage:"ok"} && world.Player?.Speech?.Message=="ok",
            "chat projection and balloon agree while retaining the raw echo identity");
        var stepMap=new WorldMap("Steps",8,8,0,[]) {TileTypes=new Dictionary<(int,int),int>
            {[(0,0)]=35,[(1,0)]=34,[(2,0)]=33}};
        Check(CharacterHop.DesktopStepCue(stepMap,0,0,1,0,false)==88 &&
            CharacterHop.DesktopStepCue(stepMap,0,0,1,0,true)==110 &&
            CharacterHop.DesktopStepCue(stepMap,1,0,2,0,false)==32 &&
            CharacterHop.DesktopStepCue(stepMap with {MutesPlayerSteps=true},0,0,1,0,true) is null,
            "terrain cue selection matches the distinct local and remote Windows walking paths");
        var surfaceMap=stepMap with {FillTile=1598,Layers=[[new(1,1,1599),new(2,1,1604),new(3,1,1607)]]};
        Check(CharacterHop.DesktopSurfaceCue(surfaceMap,1,1)==1 && CharacterHop.DesktopSurfaceCue(surfaceMap,2,1) is null &&
            CharacterHop.DesktopSurfaceCue(surfaceMap,3,1)==1 && CharacterHop.DesktopSurfaceCue(surfaceMap,4,1)==2 &&
            CharacterHop.DesktopSurfaceCue(surfaceMap,0,0) is null &&
            WorldSceneSound.RelativePath(1,WorldSoundBank.Footstep)=="sfx/fstep/sfx001.wav",
            "Windows local surface clips honor the excluded graphic, fill graphic and special tile precedence");
        var forcedTerrain=surfaceMap with {TerrainMovementMode=1};
        Check(CharacterHop.DesktopStepCue(forcedTerrain,4,1,3,1,false)==32 &&
            CharacterHop.DesktopStepCue(forcedTerrain,0,0,1,0,true)==32 &&
            CharacterHop.DesktopSurfaceCue(forcedTerrain,1,1) is null,
            "map-wide movement mode supersedes individual terrain and surface cues");
        world.Apply(Actor(43));
        world.RemoteStepSound=(x,y,tx,ty)=>CharacterHop.DesktopStepCue(stepMap,x,y,tx,ty,true);
        Check(world.Apply([21,206,..N(43,2),..N(3),..N(1),..N(0)]) &&
            world.TakeWorldEffectSoundCues() is [{Id:110,Bank:WorldSoundBank.Client,Gain:<1 and >0}],
            "remote terrain cue uses the client bank and distance gain");
        Check(world.Apply([21,206,..N(43,2),..N(3),..N(1),..N(0)]) &&
            world.TakeWorldEffectSoundCues().Length==0,"duplicate walking coordinates do not repeat the cue");
        world.SplashStepTile=(x,y)=>(x,y)==(4,0);
        world.WorldEffectDuration=effect=>effect==9?1000:null;
        Check(world.Apply([21,206,..N(43,2),..N(3),..N(4),..N(0)]) &&
            world.PlayerEffects is [{PlayerId:43,EffectId:9}] &&
            world.TakeWorldEffectSoundCues() is [{Id:88,Bank:WorldSoundBank.Client},{Id:33,Bank:WorldSoundBank.Client}],
            "splash attaches effect 9 and plays the independent sound alongside a leaving-terrain cue");
        world.FootprintTrailTile=(x,y)=>(x,y)==(4,0);
        for(var destination=5;destination<=9;destination++)
            Check(world.Apply([35,206,..N(43,2),..N(3),..N(destination),..N(0)]),"fixture walk receipt");
        var marks=world.WorldEffects.Where(e=>e.FootprintDirection is not null).ToArray();
        Check(marks.Select(e=>e.X).Order().SequenceEqual(new[]{4,5,6,7}) && marks.All(e=>e is {Y:0,FootprintDirection:3}) &&
            world.TakeWorldEffectSoundCues().Count(cue=>cue is {Id:3,Bank:WorldSoundBank.Footstep})==4 &&
            world.NextTerrainMarkChangeMilliseconds==marks.Min(e=>e.StartedMilliseconds)+WorldSceneEffect.FootprintLifetimeMilliseconds,
            "wet terrain leaves four directional marks on source tiles with four spatialized footsteps and an expiry");
        if(root is not null)
        {
            var map=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data","maps","00015.emf")));
            Check(map.FootprintGraphics is [{Graphic:710,Kind:1}],"official Aeven footprint rule is decoded from its graphics header");
            var artwork=new WorldArtwork(root){DesktopEnvironmentEffects=true};
            var camera=new WorldCamera(4,0,128,112);
            var now=marks[0].StartedMilliseconds;
            var plain=WorldRenderer.Render(map,root,camera:camera,artwork:artwork,presentationMilliseconds:now).Rgba;
            var marked=WorldRenderer.Render(map,root,camera:camera,artwork:artwork,effects:[marks[0]],presentationMilliseconds:now).Rgba;
            Check(!plain.SequenceEqual(marked),"the shipped footprint atlas changes pixels at the source tile");
            var expired=WorldRenderer.Render(map,root,camera:camera,artwork:artwork,effects:[marks[0]],
                presentationMilliseconds:now+WorldSceneEffect.FootprintLifetimeMilliseconds).Rgba;
            var expiredPlain=WorldRenderer.Render(map,root,camera:camera,artwork:artwork,
                presentationMilliseconds:now+WorldSceneEffect.FootprintLifetimeMilliseconds).Rgba;
            Check(expired.SequenceEqual(expiredPlain),"expired footprint no longer changes the rendered ground");
        }
        world.FootprintKind=(x,y)=>(x,y)==(10,0)?3:0;
        Check(world.Apply([35,206,..N(43,2),..N(3),..N(10),..N(0)]) &&
            world.WorldEffects.Single(e=>e.TerrainPress is not null).TerrainPress is {Held:true} pressure &&
            pressure.FrameAt(pressure.ChangedMilliseconds)==0 && pressure.FrameAt(pressure.ChangedMilliseconds+1500)==3 &&
            (pressure with {Held=false,ReleasedFrame=3}).FrameAt(pressure.ChangedMilliseconds+4000)==2 &&
            (pressure with {Held=false,ReleasedFrame=3}).FrameAt(pressure.ChangedMilliseconds+12000)==0,
            "pressure terrain uses the Windows three-frame compression and staged release");
        if(root is not null)
        {
            var map=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data","maps","00039.emf")));
            var tile=map.Layers[0].First(t=>map.FootprintKindForGraphic(t.Graphic)==3);
            var camera=new WorldCamera(tile.X,tile.Y,128,112);
            var artwork=new WorldArtwork(root){DesktopEnvironmentEffects=true};
            var mark=new WorldSceneEffect(0,tile.X,tile.Y,0){TerrainPress=new(0,true)};
            var plain=WorldRenderer.Render(map,root,camera:camera,artwork:artwork,presentationMilliseconds:1500).Rgba;
            var pressed=WorldRenderer.Render(map,root,camera:camera,artwork:artwork,effects:[mark],presentationMilliseconds:1500).Rgba;
            Check(!plain.SequenceEqual(pressed),"original pressure terrain uses the held frame of its ground graphic");
            var hits=artwork.TerrainChunks.Hits;
            var restored=WorldRenderer.Render(map,root,camera:camera,artwork:artwork,presentationMilliseconds:1500).Rgba;
            Check(artwork.TerrainChunks.Hits>hits && restored.SequenceEqual(plain),
                "pressure rendering leaves the idle terrain chunks reusable and pixel-identical");
        }
        world.NpcTrackStyle=id=>id==1?2:0;
        world.FootprintKind=(x,y)=>y==1?x switch {0=>1,1=>3,_=>0}:0;
        world.Apply([13,220,..N(7,2),..N(1,2),..N(0),..N(1),..N(3),255]);
        Check(world.Apply([21,220,..N(7,2),..N(1),..N(1),..N(3)]) &&
            world.WorldEffects.Any(e=>e is {X:0,Y:1,FootprintKind:1,FootprintDirection:3,TrackStyle:2}) &&
            world.WorldEffects.Any(e=>e is {X:1,Y:1,TerrainPress.Held:true}),
            "NPC walking leaves an original ground mark and activates a pressure tile");
        for(var kind=1;kind<=19;kind++)
        {
            Check(world.Apply([21,203,..N(42,2),..N(kind)]) && world.Player?.Emote?.Kind==kind,"current emote dispatch");
            var emote=world.Player!.Emote!;world.Apply(Actor(42));Check(ReferenceEquals(world.Player.Emote,emote),"ordinary refresh retains original emote clock");
            Check(emote.FrameAt(emote.StartedMilliseconds-1) is null && emote.FrameAt(emote.StartedMilliseconds)==0
                && emote.FrameAt(emote.StartedMilliseconds+300)==3 && emote.FrameAt(emote.StartedMilliseconds+400)==0
                && emote.FrameAt(emote.StartedMilliseconds+799)==3 && emote.FrameAt(emote.StartedMilliseconds+800) is null,"bounded four-frame animation, two cycles");
        }
        Check(Enumerable.Range(1,19).Select(WorldEmote.Row).Order().SequenceEqual(Enumerable.Range(0,19)),"all current rows mapped once");
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        foreach(var chair in new[]{false,true})foreach(var sit in new[]{false,true})
        {
            var body=RechargedSession.Transform(session.SetSitting(sit,3,4,chair).AsSpan(2),9,false);
            Check(body[0]==18 && body[1]==(chair?33:32) && body[3]==(sit?2:3)
                && body.Length==(sit?6:4),"current outgoing posture family and payload");
        }
        var desktopSession=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0459);
        var chairStand=RechargedSession.Transform(desktopSession.SetSitting(false,3,4,chair:true).AsSpan(2),9,false);
        Check(chairStand is [16,36,_,3],"Windows chair stand carries mode 2 without seat coordinates");
        var previous=world.Player;
        foreach(byte[] malformed in new byte[][]{[21,203],[21,203,..N(42,2),..N(0)],[21,203,..N(42,2),..N(20)],[21,203,..N(42,2),..N(1),1]})
        {world.Apply(malformed);Check(world.Player==previous,"optional malformed notice preserves actor");}
        world.Apply([21,203,..N(99,2),..N(1)]);world.Apply(Actor(99));Check(world.Actors.Single(a=>a.Id==99).Emote is null,"unknown presence does not replay emotes");
        world.Apply([2,211,..N(42,2),..N(3),..N(4),..N(2)]);
        Check(world.Player is {Sitting:true,ChairSitting:true,X:3,Y:4,Direction:2},"chair confirmation retains position and facing");
        Check(world.TakeGameplaySounds().SequenceEqual(new[]{13}) && world.TakeGameplaySounds().Length==0,"confirmed posture sound once");
        world.Apply([37,211,..N(42,2),..N(3),..N(4)]);Check(world.Player is {Sitting:false,ChairSitting:false},"chair stand clears both flags");world.TakeGameplaySounds();
        world.Apply([36,213,..N(4),..N(4)]);world.Apply([36,213,..N(4),..N(4)]);
        Check(world.TakeGameplaySounds().SequenceEqual(new[]{24}),"repeated open notices do not replay door cue");
        for(var i=0;i<40;i++)world.Apply([21,213,..N(i),..N(10),..N(1)]);
        Check(world.TakeGameplaySounds().Length==32,"bounded gameplay cue queue");
        var progression=Enumerable.Repeat((byte)1,63).ToArray();progression[0]=38;progression[1]=232;N(14,2).CopyTo(progression,2);
        N(100,3).CopyTo(progression,13);N(100,3).CopyTo(progression,21);
        world.Apply(progression);Check(world.Player?.Emote is {Kind:13} && world.TakeGameplaySounds().SequenceEqual(new[]{60}),"confirmed level increase starts original overhead animation and cue");
        var levelEmote=world.Player!.Emote;world.Apply(progression);
        Check(ReferenceEquals(levelEmote,world.Player.Emote) && world.TakeGameplaySounds().Length==0,"duplicate progression cannot replay level-up feedback");
        byte[] Ground(int id)=>[..N(2,2),..Enumerable.Repeat((byte)1,8),..N(id,2),..N(1,3),..N(3),..N(4)];
        world.Apply([13,100,..Ground(7),255]);Check(world.GroundItems.Single().AppearedMilliseconds is null,"initial map items stay settled");
        world.Apply([17,100,..Ground(8)]);var dropped=world.GroundItems.Single(i=>i.Id==8);
        Check(dropped.AppearedMilliseconds is not null,"new drop starts one appearance");world.Apply([17,100,..Ground(8)]);
        Check(world.GroundItems.Single(i=>i.Id==8).AppearedMilliseconds==dropped.AppearedMilliseconds,"duplicate drop does not restart animation");
        world.Apply([13,100,..Ground(8),255]);Check(world.GroundItems.Single(i=>i.Id==8).AppearedMilliseconds==dropped.AppearedMilliseconds,"refresh retains appearance clock");
        foreach(var type in Enumerable.Range(39,10))foreach(var side in new[]{(X:0,Y:-1,D:0),(X:1,Y:0,D:1),(X:0,Y:1,D:2),(X:-1,Y:0,D:3)})
        {
            var expected=type==46 || type==40 && side.D==0 || type==41 && side.D==1 || type==42 && side.D==2 || type==43 && side.D==3
                || type==44 && side.D is 0 or 3 || type==45 && side.D is 1 or 2;
            Check(WorldChairRules.CanSit(type,5,5,5+side.X,5+side.Y)==expected,"current chair approach sides");
        }
        var chairLayers=Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray();
        var chairMap=new WorldMap("Chair route",12,12,0,chairLayers){TileTypes=new Dictionary<(int,int),int>{{(5,5),40}},RestrictedTiles=new HashSet<(int,int)>{(5,5)}};
        var approach=new WorldApproachIntent(new(WorldObjectKind.Chair,0,5,5,7),5,4,0);var routeX=5;var routeY=4;var steps=0;var arrived=false;
        for(var i=0;i<12;i++)
        {
            var action=approach.Next(chairMap,7,routeX,routeY,0,i*250,true,(_,_,x,y)=>chairMap.CanWalk(x,y));
            if(action.Action==WorldApproachAction.Interact){arrived=true;break;}
            Check(action.Action==WorldApproachAction.Move,"wrong chair side routes around rather than attempting to sit");
            routeX+=action.Direction==1?-1:action.Direction==3?1:0;routeY+=action.Direction==2?-1:action.Direction==0?1:0;steps++;
            Check((routeX,routeY)!=(5,5),"chair approach never enters the blocked seat");
        }
        Check(arrived && (routeX,routeY)==(5,6) && steps==4,"chair path reaches the verified permitted side");
        Check(approach.Next(chairMap,8,routeX,routeY,0,100,true,(_,_,_,_)=>true).Action==WorldApproachAction.Canceled,"scene change cancels old chair approach");
        var openSides=chairMap with {AllowsAnyChairSide=true};
        var direct=new WorldApproachIntent(new(WorldObjectKind.Chair,0,5,5,7),5,4,0);
        Check(direct.Next(openSides,7,5,4,0,0,true,(_,_,_,_)=>true).Action==WorldApproachAction.Interact &&
            !openSides.CanSitOnChair(5,3,5,5) && !openSides.CanSitOnChair(5,4,6,4),
            "open chair sides skip the detour while preserving adjacent chair selection");
        var blocked=new WorldApproachIntent(new(WorldObjectKind.Chair,0,5,5,7),5,4,0);
        Check(blocked.Next(chairMap,7,5,4,0,0,true,(_,_,_,_)=>false).Action==WorldApproachAction.Canceled,"unreachable chair does not send a sitting request");
        var copy=new DictionarySnapshotCache<int,int>();var source=new Dictionary<int,int>{{1,4}};var first=copy.Capture(source);
        Check(ReferenceEquals(first,copy.Capture(source)),"unchanged dictionaries share immutable render input");source[1]=0;
        Check(copy.Capture(source)[1]==0 && first[1]==4,"depletion changes input without mutating queued frames");
        if(root is not null)
        {
            var art=new WorldArtwork(root);Check(art.EmoteSheet is {Width:200,Height:950},"current original emote atlas");
            var map=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data/maps/00197.emf")));var node=map.ResourceById(0)!;
            Check(node is {X:62,Y:17,ActiveObjectGraphic:23,ActiveShadowGraphic:1},"current resource fields parsed at their actual offsets");
            var camera=new WorldCamera(node.X,node.Y,320,320);var active=new Dictionary<int,int>{{node.Id,3}};
            var before=WorldRenderer.Render(map,root,[],camera,art);var available=WorldRenderer.Render(map,root,[],camera,art,resourceAmounts:active);
            Check(!before.Rgba.SequenceEqual(available.Rgba),"confirmed availability replaces depleted resource artwork");active[node.Id]=0;
            Check(WorldRenderer.Render(map,root,[],camera,art,resourceAmounts:active).Rgba.SequenceEqual(before.Rgba),"depletion restores static art from same cached plan");active[node.Id]=1;
            Check(WorldRenderer.Render(map,root,[],camera,art,resourceAmounts:active).Rgba.SequenceEqual(available.Rgba),"resource respawn changes art without rebuilding map");
            Check(!map.IsChair(29,30),"resource metadata takes precedence over a shared special tile value");
            var emptyLayers=Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray();
            var ore=new WorldMap("Ore fixture",8,8,1,emptyLayers){Resources=[new(0,4,4,3){ActiveObjectGraphic=1195}]};
            var oreCamera=new WorldCamera(4,4,256,256);var absent=WorldRenderer.Render(ore,root,[],oreCamera,art);
            Check(!WorldRenderer.Render(ore,root,[],oreCamera,art,resourceAmounts:new Dictionary<int,int>{{0,1}}).Rgba.SequenceEqual(absent.Rgba),"live ore renders even without a static object-layer entry");
            var plain=map with {Resources=[]};
            var actor=new WorldActor(42,"Offline",node.X,node.Y,0,0,0,1,0,100,100,[0,0,0,0,0]);
            var standing=WorldRenderer.Render(plain,root,[actor],camera,art);
            var emote=WorldRenderer.Render(plain,root,[actor with {Emote=new(13,Environment.TickCount64)}],camera,art);
            Check(!standing.Rgba.SequenceEqual(emote.Rgba),"level-up overhead art renders above actor");
            foreach(var gender in new[]{0,1})foreach(var direction in Enumerable.Range(0,4))
            {
                var layers=CharacterAppearance.ChairSitting(actor with {Gender=gender,Direction=direction});var body=layers.Single(l=>l.Archive==11);
                Check(body is {Graphic:5,Width:24,Height:52} && body.SourceX>=0 && body.SourceX+24<=96,"chair pose uses original crop for every facing/gender");
            }
            foreach(var id in new[]{13,20,21,24,32,60})
            {var sound=File.ReadAllBytes(Path.Combine(root,WorldSceneSound.RelativePath(id,WorldSoundBank.Client)!));Check(sound.AsSpan(0,4).SequenceEqual("RIFF"u8),"original gameplay WAV exists");}
        }
        return checks;
    }
}
