using Endless.Apple.Protocol;
using Endless.Apple.World;
using System.Threading.Channels;

internal static class CutsceneTests
{
    public static int Run(string? assetRoot=null)
    {
        var count=0;
        void Check(bool value,string message){if(!value)throw new Exception(message);count++;}
        byte[] Fixture()
        {
            byte[] text="Hello"u8.ToArray();
            for(var i=0;i<text.Length;i++)text[i]-=(byte)(i%2==0?2:1);
            byte[] body=[11,..EoWire.Number(314,2),..EoWire.Number(text.Length,2),..text,2,..EoWire.Number(2,2),102];
            var checksum=body.Sum(b=>(int)unchecked((sbyte)b));
            for(var i=1;i+1<body.Length;i+=2)(body[i],body[i+1])=(body[i+1],body[i]);
            return [.."ESS"u8.ToArray(),1,254,1,254,..EoWire.Number(3,2),1,1,1,1,..EoWire.Number(checksum,4),1,..body];
        }
        var bytes=Fixture();var parsed=WorldCutsceneScript.Parse(17,bytes);
        Check(parsed.Events.Count==3 && parsed.Events[0].Text=="Hello","ESS interleaving and text");
        for(var length=0;length<bytes.Length;length++)
        {try{WorldCutsceneScript.Parse(17,bytes[..length]);throw new Exception("truncated ESS accepted");}catch(InvalidDataException){count++;}}
        var runtime=new WorldCutscene(parsed,_=>744,true,0);
        Check(!runtime.Advance(1000,[],null),"deferred until NPC readiness");runtime.Ready(1000);
        Check(runtime.Advance(1000,[],null) && runtime.Snapshot().Caption=="Hello","dialogue visible before wait");
        var spokenScene=runtime.Snapshot();
        Check(spokenScene.Speech is {Message:"Hello",StartedMilliseconds:1000} && spokenScene.SpeakerDefinition==744,"scene speech belongs to the mapped speaker and event clock");
        Check(ReferenceEquals(spokenScene.Speech,runtime.Snapshot().Speech),"snapshot does not restart scene speech lifetime");
        Check(!runtime.Advance(1799,[],null),"official 400ms wait unit");
        Check(runtime.Advance(1800,[],null) && !runtime.Playing,"natural end");
        Check(runtime.Snapshot().Speech is null && runtime.Snapshot().Npcs.Length==0 && runtime.Snapshot().HiddenDefinitions.Length==0,"completion clears presentation overrides");
        Check(runtime.TakeCompletion()==17 && runtime.TakeCompletion()==null,"exactly one completion");
        runtime=new(parsed,_=>744,true,0);runtime.Stop();Check(runtime.TakeCompletion() is null,"cancelled deferred scene cannot acknowledge unseen playback");
        var original=new WorldNpc(1,744,4,5,0);
        runtime=new(new(18,[new(4,314),new(11,314,3),new(10,314,Text:"A longer caption"),new(1,1),new(3,314),new(1,1)]),_=>744,false,0);
        runtime.Advance(0,[original],null);
        Check(original.X==4 && WorldCutscene.PresentNpcs([original],runtime.Snapshot()).Single().X==5,"movement is presentation only");
        runtime.Advance(400,[original],null);
        Check(WorldCutscene.PresentNpcs([original],runtime.Snapshot()).Length==0,"script removal hides server actor");
        var retained=new Dictionary<int,WorldNpc>();
        var localScene=new WorldCutscene(new(27,[new(2,60000,43,19),new(11,60000,1),new(1,1)]),_=>875,false,0,
            sceneNpcInstance:_=>60001,retainSceneNpc:n=>retained[n.Id]=n,removeSceneNpc:id=>retained.Remove(id));
        localScene.Advance(0,[],null);
        Check(retained[60001] is {DefinitionId:875,X:42,Y:19},"ESS actor uses map instance key and follows scene movement");
        localScene.Advance(400,retained.Values,null);
        Check(!localScene.Playing && localScene.Snapshot().Npcs.Length==0 && retained[60001].X==42,
            "natural scene end drops overrides but preserves the interaction actor");
        var removingScene=new WorldCutscene(new(28,[new(3,60000),new(1,1)]),_=>875,false,0,
            retainSceneNpc:n=>retained[n.Id]=n,removeSceneNpc:id=>retained.Remove(id));
        removingScene.Advance(0,retained.Values,null);
        Check(retained.Count==0,"explicit scene removal removes the retained actor");
        var mapIdentity=new WorldMap("Fixture",50,50,0,Enumerable.Range(0,10).Select(_=>Array.Empty<MapTile>()).ToArray())
            {NpcPlacements=[new(30,20,875,1),new(35,17,879,2),new(7,45,872,0)]};
        Check(mapIdentity.SceneNpcInstanceId(875)==60001 && mapIdentity.SceneNpcInstanceId(879)==60002 && mapIdentity.SceneNpcInstanceId(872) is null,
            "authored local keys are not NPC definitions or zero-key server actors");
        var warnings=new List<string>();
        var warningScene=new WorldCutscene(new(18,[new(91,2,Text:"Narration"),new(92,Text:"Warning text"),new(1,1),new(91,6,Text:"Continued"),new(1,1)]),
            _=>null,false,0,showWarning:warnings.Add);
        warningScene.Advance(0,[],null);
        Check(warnings is ["Warning text"] && warningScene.Snapshot().Narration=="Narration",
            "desktop warning is separate from the narration");
        Check(!warningScene.Advance(299,[],null) && warningScene.Snapshot().Narration=="Narration",
            "narration remains through its final tick");
        Check(warningScene.Advance(300,[],null) && warningScene.Snapshot().Narration is null,
            "narration expires during a script wait");
        warningScene.Advance(400,[],null);
        Check(warnings.Count==1 && warningScene.Snapshot().Narration=="Continued",
            "desktop warning dispatch does not pause playback or repeat");
        Check(warningScene.Advance(800,[],null) && !warningScene.Playing && warningScene.Snapshot().Narration=="Continued",
            "script completion does not truncate a timed HUD message");
        Check(warningScene.Advance(1100,[],null) && warningScene.Snapshot().Narration is null,
            "the HUD message expires even after scene completion");
        var contacts=new List<WorldNpc>();
        var attacking=new WorldCutscene(new(18,[new(13,314,3),new(1,2)]),_=>744,false,0,playNpcAttack:contacts.Add);
        attacking.Advance(0,[original],null);
        Check(attacking.Snapshot().Npcs.Single().AttackPhase(100)==0 && contacts.Count==0,
            "script attack starts on the desktop actor tick without premature audio");
        Check(!attacking.Advance(199,[original],null) && attacking.Advance(200,[original],null) &&
            contacts is [{Direction:3}],"scene sound occurs at contact even while the script is waiting");
        Check(!attacking.Advance(300,[original],null) && contacts.Count==1,"contact cue plays once");
        var deferredWorld=new RechargedWorldState(1){LoadCutscene=_=>parsed,CutsceneNpcDefinition=_=>744};
        deferredWorld.Apply([3,216,1]);
        deferredWorld.Apply([160,57,..EoWire.Number(17,2),1]);
        Check(deferredWorld.Cutscene?.Status=="Loading scene…","arrival prelude waits for destination readiness");
        deferredWorld.Apply([22,216,1]);
        Check(deferredWorld.Cutscene?.Status=="Scene in progress" && deferredWorld.CutsceneInputLocked,"map completion starts prelude without requiring another NPC packet");
        var followingWorld=new RechargedWorldState(1){LoadCutscene=id=>new(id,[new(1,3)])};
        followingWorld.Apply([3,216,1]);followingWorld.Apply([160,57,..EoWire.Number(27,2),1]);
        Check(followingWorld.CutsceneMovementLocked,"deferred follow scene waits for map readiness");
        followingWorld.Apply([22,216,1]);
        Check(!followingWorld.CutsceneMovementLocked && followingWorld.CutsceneInputLocked,"ready follow scene unlocks only movement");
        var destinationWorld=new RechargedWorldState(1){LoadCutscene=_=>parsed,CutsceneNpcDefinition=_=>744};
        destinationWorld.Apply([3,216,..EoWire.Number(2,1),..EoWire.Number(1204,2),..EoWire.Number(0,2),..EoWire.Number(0,2),..EoWire.Number(135,3),..EoWire.Number(1,2)]);
        destinationWorld.Apply([160,57,..EoWire.Number(17,2),1]);
        destinationWorld.Apply([22,216,..EoWire.Number(2,1),..EoWire.Number(1204,2),..Enumerable.Repeat((byte)1,14)]);
        Check(destinationWorld.CurrentMapId==1204 && destinationWorld.Cutscene?.Status=="Scene in progress","cross-map completion releases prelude after earlier NPC snapshot");
        var world=new RechargedWorldState(1){LoadCutscene=_=>parsed,CutsceneNpcDefinition=_=>744};
        world.Apply([160,57,..EoWire.Number(17,2)]);
        Check(world.CutsceneInputLocked && !world.RequestMove(0) && !world.RequestAttack(),"scene locks movement and combat");
        world.Apply([160,57,..EoWire.Number(17,2)]);
        Check(world.Cutscene?.Id==17,"duplicate start preserves scene");
        world.Apply([160,57,1,254]);
        Check(!world.CutsceneInputLocked,"server stop releases input");
        var combatActor=Enumerable.Repeat((byte)1,52).ToArray();
        EoWire.Number(1,2).CopyTo(combatActor,0);EoWire.Number(100,3).CopyTo(combatActor,18);
        world.Apply([13,224,.."Preview"u8.ToArray(),255,..combatActor,255]);
        world.Apply([160,57,..EoWire.Number(17,2)]);
        var strike=(byte[])[35,220,..EoWire.Number(5,2),..EoWire.Number(3,1),..EoWire.Number(1,1),
            ..EoWire.Number(1,2),..EoWire.Number(50,1),..EoWire.Number(1,1),..EoWire.Number(10,4),1];
        world.Apply(strike);
        Check(world.Player?.Hp==90 && !world.CutsceneInputLocked && world.Cutscene is null,
            "incoming damage releases controls and hides the scene without losing authoritative HP");
        world.Apply([160,57,1,254]);
        Check(!world.CutsceneInputLocked && world.CutsceneIssue is null,"server stop clears combat interruption");
        world.Apply([3,216,1]);
        Check(world.Cutscene is null && world.CutsceneIssue is null,"map transition clears old scene and completion");
        var audio=new WorldCutscene(new(1,[new(81,0,5),new(1,1),new(81,9,5),new(1,1),new(82,2,5),new(1,1)]),_=>null,false,0);
        audio.Advance(0,[],null);Check(audio.TakeClientSounds().SequenceEqual(new[]{71}) && audio.TakeClientSounds().Length==0,"screen-effect sound uses clamped low intensity and drains once");
        audio.Advance(400,[],null);Check(audio.TakeClientSounds().SequenceEqual(new[]{74}),"high intensity selects original client74");
        audio.Advance(800,[],null);Check(audio.TakeClientSounds().SequenceEqual(new[]{103}),"second screen-effect route uses original client103");
        audio=new(new(1,Enumerable.Range(0,40).Select(_=>new CutsceneEvent(81,2,5)).Append(new(1,1)).ToArray()),_=>null,false,0);
        audio.Advance(0,[],null);Check(audio.TakeClientSounds().Length==32,"screen-effect cues share the bounded scene sound budget");
        audio=new(new(1,[new(81,2,5),new(1,1)]),_=>null,false,0);audio.Advance(0,[],null);audio.Stop();
        Check(audio.TakeClientSounds().Length==0,"explicit scene stop discards unplayed screen-effect cues");
        foreach(var intensity in new[]{0,1,2,3,4,9})
        {
            var shake=new SceneScreenShake(intensity,5,1000);
            var limit=Math.Clamp(intensity,1,4) switch {1=>2,2=>5,3=>10,_=>20};
            Check(shake.Offset(999)==0 && shake.Offset(1000)==0 && shake.Offset(1099)==0,"shake begins on first100ms update");
            for(var t=1100;t<1500;t+=100)
                Check(Math.Abs(shake.Offset(t))<limit && shake.Offset(t)==shake.Offset(t+99),"shake amplitude and stable100ms cadence");
            Check(shake.Offset(1500)==0 && shake.Offset(long.MaxValue)==0,"shake expires without stale displacement");
        }
        var shaking=new WorldCutscene(new(1,[new(81,9,0),new(1,1),new(82,2,5),new(1,1)]),_=>null,false,0);
        shaking.Advance(0,[],null);
        Check(shaking.Snapshot().Shake is {Intensity:4,Ticks:5,StartedMilliseconds:0},"shake retains clamped operands without bright flash");
        shaking.Advance(400,[],null);
        Check(shaking.Snapshot().Shake is not null && shaking.Snapshot().Distortion is {Intensity:2,Ticks:5},"independent screen events can overlap");
        shaking.Stop();Check(shaking.Snapshot().Shake is null && shaking.Snapshot().Distortion is null,"stop clears camera displacement and distortion");
        var distortion=new SceneScreenDistortion(4,5,1000);
        var shifted=0;
        for(var x=0;x<30;x++)for(var y=0;y<30;y++)
        {
            var offset=distortion.Offset(x,y,4,1100);
            Check(offset.X is >=0 and <6 && offset.Y is >=0 and <6 && offset==distortion.Offset(x,y,4,1199),"distortion is bounded and independent of repeated rendering");
            if(offset!=(0,0))shifted++;
        }
        Check(shifted is >150 and <450,"distortion remains sparse across tiles");
        Check(distortion.Offset(3,4,0,999)==(0,0) && distortion.Offset(3,4,0,1500)==(0,0),"distortion is absent before start and after expiry");
        Check(Enumerable.Range(0,100).Any(x=>new SceneScreenDistortion(1,5,1000).Offset(x,4,0,1100)!=(0,0)),"lowest original distortion intensity still displaces pixels");
        var bad=new RechargedWorldState(1);bad.Apply([160,57,..EoWire.Number(17,2)]);
        Check(bad.CutsceneIssue is not null && bad.Cutscene is null,"missing asset never completes scene");
        if(assetRoot is not null)
        {
            var catalog=NpcCatalog.Load(assetRoot);
            Check(catalog.SceneDefinition(316)==744,"scene actor references resolve through NPC service metadata");
            foreach(var file in Directory.GetFiles(Path.Combine(assetRoot,"data","scene"),"*.ess"))
            {
                var id=int.Parse(Path.GetFileNameWithoutExtension(file)[3..]);
                var scene=WorldCutsceneScript.Parse(id,File.ReadAllBytes(file));
                if(id==67)
                    Check(scene.Events.Count==571 && scene.Events.Where(e=>e.Kind is 88 or 89)
                        .Select(e=>(e.Kind,e.A)).SequenceEqual([(88,0),(89,1),(88,1)]),"Gnomini scene control alignment");
                if(id==48)
                {
                    Check(scene.Events.Count==194 && scene.Events[^1].Kind==237,"exact shipped scene48 terminal no-op");
                    try{WorldCutsceneScript.Parse(49,File.ReadAllBytes(file));throw new Exception("Scene48 exception applied to another scene");}
                    catch(InvalidDataException){count++;}
                }
                var play=new WorldCutscene(scene,catalog.SceneDefinition,false,0);
                for(long now=0;play.Playing && now<3000L*26000000;now+=26000000)play.Advance(now,[],null);
                Check(!play.Playing && play.TakeCompletion()==id && play.TakeCompletion()==null,$"asset {id} completes once");
            }
        }
        return count;
    }
    public static async Task<int> RunSessionAsync()
    {
        var count=0;
        void Check(bool ok,string why){if(!ok)throw new Exception(why);count++;}
        var world=new RechargedWorldState(42){LoadCutscene=id=>new(id,[new(21,3),new(10,1,Text:"Hello"),new(1,1),new(21,4),new(101)])};
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(3));using var stream=new PeerStream();
        void Send(byte[] body,int key=6)=>stream.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));
        var actor=Enumerable.Repeat((byte)1,52).ToArray();EoWire.Number(42,2).CopyTo(actor,0);EoWire.Number(100,3).CopyTo(actor,18);
        Send([12,49,.."Preview"u8.ToArray(),255,..actor,255]);Send([5,7,3,4,1,254,254,1,254,254,1,255]);
        var started=false;var locked=false;var hitSent=false;var moveReleased=false;var acknowledgements=0;long completed=0;var sounds=new List<int>();
        stream.Written=bytes=>
        {
            var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);
            if(body[0]!=57 || body[1]!=78)return;
            acknowledgements++;completed=Environment.TickCount64;
            Check(body.Length==5 && EoWire.Number(body.AsSpan(3,2))==17,"current completion wire opcode and scene ID");
            Check(!world.CutsceneInputLocked,"natural end releases gameplay input");
        };
        try
        {
            await world.RunAsync(stream,session,new RechargedWelcome(1,55,1,2,100){SessionId=42},w=>
            {
                sounds.AddRange(w.TakeCutsceneSounds());
                if(w.Entered && !started){started=true;Send([57,78,..EoWire.Number(17,2)],20);}
                if(w.Cutscene is {Playing:true})
                {
                    locked=true;Check(!w.RequestMove(0) && !w.RequestAttack() && !w.RequestFace(0) && !w.RequestSit(true),"live session gates all gameplay gestures");
                    if(!hitSent && sounds.Contains(3))
                    {
                        hitSent=true;
                        Send([30,45,..EoWire.Number(5,2),..EoWire.Number(3,1),..EoWire.Number(1,1),
                            ..EoWire.Number(42,2),..EoWire.Number(90,1),..EoWire.Number(1,1),..EoWire.Number(10,4),1],20);
                    }
                }
                if(hitSent && !moveReleased && w.Player is {Hp:90} && !w.CutsceneInputLocked)
                    moveReleased=w.RequestMove(0);
            },stop.Token,tick:w=>{if(completed>0 && Environment.TickCount64-completed>250)stop.Cancel();});
        }
        catch(OperationCanceledException)when(stop.IsCancellationRequested){}
        Check(locked && moveReleased && acknowledgements==1,"incoming damage restores a move request while scene still completes once");
        Check(sounds.SequenceEqual(new[]{3}) && world.CutsceneSoundGeneration>=3,"scene sound occurs once and combat interruption suppresses subsequent cues");
        Check(world.Cutscene is null && !world.CutsceneInputLocked,"disconnect clears presentation and locks");
        count+=await RunSceneNpcConversationAsync();
        count+=await RunFollowWalkingAsync();
        count+=await RunRefreshMarkerAsync();
        return count;
    }
    private static async Task<int> RunSceneNpcConversationAsync()
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        var world=new RechargedWorldState(42,canTalk:id=>id==875)
        {LoadCutscene=id=>new(id,[new(2,60000,3,4),new(1,1)]),CutsceneNpcDefinition=_=>875,CutsceneNpcInstanceId=_=>60001};
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(3));using var peer=new PeerStream();
        void Send(byte[] body,int key=6)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));
        var actor=Enumerable.Repeat((byte)1,52).ToArray();EoWire.Number(42,2).CopyTo(actor,0);EoWire.Number(100,3).CopyTo(actor,18);
        Send([12,49,.."Fixture"u8.ToArray(),255,..actor,255]);Send([5,7,3,4,1,254,254,1,254,254,1,255]);
        var started=false;var requested=false;var talks=0;
        peer.Written=bytes=>
        {
            var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);var talk=RechargedIdentifiers.Outgoing(35,57);
            if((body[0],body[1])!=(talk.Action,talk.Family))return;
            talks++;Check(EoWire.Number(body.AsSpan(3,2))==60001 && EoWire.Number(body.AsSpan(5,2))==0,
                "retained local NPC opens the normal conversation with exact map identity");stop.Cancel();
        };
        try
        {
            await world.RunAsync(peer,session,new RechargedWelcome(1,660,3,5,100){SessionId=42},w=>
            {
                if(w.Entered && !started){started=true;Send([57,78,..EoWire.Number(27,2)],20);}
                if(w.Cutscene is {Playing:false} && !requested)
                {requested=true;Check(w.Npcs.Single().Id==60001,"NPC remains selectable after scene completion");Check(w.RequestTalk(60001),"normal talk admits the retained scene NPC");}
            },stop.Token);
        }
        catch(OperationCanceledException)when(stop.IsCancellationRequested){}
        Check(talks==1,"scene NPC conversation dispatches exactly once");
        // Private stages may introduce the same authored local identity in a server appearance.
        world.Apply([27,220,..EoWire.Number(60001,2)]);
        world.Apply([13,220,..EoWire.Number(60001,2),..EoWire.Number(875,2),..EoWire.Number(3,1),..EoWire.Number(4,1),1,255]);
        var protectedNpc=world.Npcs.Single();
        world.Apply([WorldNpc.SingleAppearanceAction,220,..EoWire.Number(60001,2),..EoWire.Number(875,2),..EoWire.Number(30,1),..EoWire.Number(30,1),1]);
        Check(ReferenceEquals(protectedNpc,world.Npcs.Single()),"single network creation cannot reposition a protected scene actor");
        world.Apply([13,220,..EoWire.Number(20,2),..EoWire.Number(1,2),1,1,1,255]);
        world.Apply([2,206,1,1,..EoWire.Number(2,1),255,255]);
        Check(world.Npcs.Single().Id==60001,"network visibility prunes server NPCs without removing map-local actors");
        world.Apply([3,216,1]);Check(world.Npcs.Single().Id==60001,"same-map stairs preserve map-local NPCs");
        world.Apply([22,216,1]);
        world.Apply([13,224,.."Fixture"u8.ToArray(),255,..actor,255]);
        world.Apply([3,216,..EoWire.Number(2,1),..EoWire.Number(660,2),..EoWire.Number(0,2),..EoWire.Number(0,2),..EoWire.Number(135,3),..EoWire.Number(1,2)]);
        Check(world.Npcs.Single().Id==60001,"full reload of the same map also preserves local NPCs");
        world.Apply([22,216,..EoWire.Number(2,1),..EoWire.Number(660,2),..Enumerable.Repeat((byte)1,14)]);
        world.Apply([13,224,.."Fixture"u8.ToArray(),255,..actor,255]);
        world.Apply([3,216,..EoWire.Number(2,1),..EoWire.Number(1204,2),..EoWire.Number(0,2),..EoWire.Number(0,2),..EoWire.Number(135,3),..EoWire.Number(1,2)]);
        Check(world.Npcs.Count==0,"different-map transition clears old local NPCs");
        return checks;
    }
    private static async Task<int> RunFollowWalkingAsync()
    {
        var checks=0;
        void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        var world=new RechargedWorldState(42){LoadCutscene=id=>new(id,[new(1,3)])};
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(3));using var peer=new PeerStream();
        void Send(byte[] body,int key=6)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));
        var actor=Enumerable.Repeat((byte)1,52).ToArray();EoWire.Number(42,2).CopyTo(actor,0);EoWire.Number(100,3).CopyTo(actor,18);
        Send([12,49,.."Fixture"u8.ToArray(),255,..actor,255]);Send([5,7,3,4,1,254,254,1,254,254,1,255]);
        var started=false;var requested=false;var walks=0;var completions=0;var confirmed=false;
        peer.Written=bytes=>
        {
            var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);
            var walk=RechargedIdentifiers.Outgoing(21,206);
            if((body[0],body[1])==(walk.Action,walk.Family))
            {
                walks++;Check(world.Cutscene is {Id:27,Playing:true},"follow walk reaches wire during active scene27");
                Send([2,31,..EoWire.Number(1,1),..EoWire.Number(0,1),1],20);
            }
            if(body[0]==57 && body[1]==78)
            {
                completions++;Check(EoWire.Number(body.AsSpan(3,2))==27,"follow scene completes with its own ID");
                stop.Cancel();
            }
        };
        try
        {
            await world.RunAsync(peer,session,new RechargedWelcome(1,55,0,0,100){SessionId=42},w=>
            {
                if(w.Entered && !started){started=true;Send([57,78,..EoWire.Number(27,2)],20);}
                if(w.Cutscene is {Id:27,Playing:true} && !requested)
                {
                    requested=true;
                    Check(w.CutsceneInputLocked && !w.RequestAttack() && !w.RequestSit(true),"follow scene keeps nonmovement gestures locked");
                    Check(!w.RequestMove(4),"follow scene preserves direction validation");
                    Check(w.RequestMove(3),"follow scene accepts ordinary walking");
                }
                if(requested && w.Player is {X:1,Y:0} && !w.MovePending)confirmed=true;
            },stop.Token,(_,_)=>true);
        }
        catch(OperationCanceledException)when(stop.IsCancellationRequested){}
        Check(walks==1 && confirmed,$"follow walk is confirmed once without autonomous continuation (walks={walks}, confirmed={confirmed}, completed={completions})");
        Check(completions==1,"walking does not skip or duplicate natural scene completion");
        return checks;
    }
    private static async Task<int> RunRefreshMarkerAsync()
    {
        var checks=0;
        void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        var world=new RechargedWorldState(42)
        {
            DesktopActorTiming=true,
            LoadCutscene=id=>new(id,[new(1,1),new(101),new(1,1),new(91,6,Text:"After refresh"),new(92,Text:"Keep clear, %NAME%."),new(1,1)])
        };
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0459);
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(5));using var stream=new PeerStream();
        void Send(byte action,byte family,int key,byte[] payload)
        {
            var raw=RechargedIdentifiers0459.Outgoing(action,family);
            stream.Receive(EoWire.Frame(RechargedSession.Transform([raw.Action,raw.Family,..payload],key,true)));
        }
        var actor=Enumerable.Repeat((byte)1,52).ToArray();EoWire.Number(42,2).CopyTo(actor,0);
        EoWire.Number(100,3).CopyTo(actor,18);
        byte[] appearance=[.."Preview"u8.ToArray(),255,..actor,255];
        Send(13,224,6,appearance);
        Send(5,30,6,[3,4,1,254,254,1,254,254,1,255]);
        var started=false;var refreshes=0;var afterRefresh=false;var completed=false;
        var completion=RechargedIdentifiers0459.Outgoing(160,57);
        stream.Written=frame=>
        {
            var raw=RechargedSession.Transform(frame.AsSpan(2),9,false);
            if(raw[0]==1 && raw[1]==4)
            {
                refreshes++;
                Check(raw.Length==4 && raw[3]==255 && world.Cutscene is {Playing:true},"script refresh uses original F12 request before the scene ends");
                Send(27,4,20,[1]);
                Send(13,224,20,appearance);
            }
            else if(raw[0]==completion.Action && raw[1]==completion.Family)
            {
                completed=true;
                Check(world.CutsceneWarning is {Title:"Warning",Text:"Keep clear, Preview."},"warning stays available after playback completes");
                Check(refreshes==1 && afterRefresh && EoWire.Number(raw.AsSpan(3,2))==17,"scene completion follows the refresh and remaining dialogue");
                stop.Cancel();
            }
        };
        try
        {
            await world.RunAsync(stream,session,new RechargedWelcome(1,55,1,2,100){SessionId=42},w=>
            {
                if(w.Entered && !started){started=true;Send(160,57,20,EoWire.Number(17,2));}
                if(w.Cutscene?.Narration=="After refresh")afterRefresh=true;
            },stop.Token);
        }
        catch(OperationCanceledException)when(completed){}
        Check(completed && refreshes==1 && world.WorldRefreshRequestsSent==1,"one scripted world refresh with no replay");
        Check(world.CutsceneWarning is null,"disconnect clears the scene warning");
        return checks;
    }
    private sealed class PeerStream:Stream
    {
        private readonly Channel<byte> input=Channel.CreateUnbounded<byte>();
        public Action<byte[]>? Written;
        public void Receive(byte[] bytes){foreach(var b in bytes)input.Writer.TryWrite(b);}
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken cancellationToken=default)
        {
            if(buffer.Length==0)return 0;
            var value=await input.Reader.ReadAsync(cancellationToken);buffer.Span[0]=value;return 1;
        }
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer,CancellationToken cancellationToken=default)
        {cancellationToken.ThrowIfCancellationRequested();Written?.Invoke(buffer.ToArray());return ValueTask.CompletedTask;}
        public override bool CanRead=>true;public override bool CanWrite=>true;public override bool CanSeek=>false;
        public override long Length=>throw new NotSupportedException();
        public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
        public override void Flush(){}
        public override int Read(byte[] buffer,int offset,int count)=>throw new NotSupportedException();
        public override void Write(byte[] buffer,int offset,int count)=>throw new NotSupportedException();
        public override long Seek(long offset,SeekOrigin origin)=>throw new NotSupportedException();
        public override void SetLength(long value)=>throw new NotSupportedException();
    }
}
