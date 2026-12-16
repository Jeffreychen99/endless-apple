using System.Text.Json;
using Endless.Apple.Protocol;
using Endless.Apple.World;

if(args.Length==1 && args[0]=="--lookup-mailbox-test")return await PlaytestLookupChecks.RunAsync();

if (args.Length == 0 || args.Contains("--help"))
{
    Console.WriteLine("Endless Apple compatibility probe\n--lookup-mailbox-test checks local read-only IPC offline without logging in.\nUsage: probe --official | --host HOST --port PORT --version X.Y.Z --dialect classic|recharged\nBy default sends one initialization packet, then disconnects. Credentials are sent only with --login-file PATH (official server only).\n--session-check sends a connection acknowledgement and observes one packet for up to 20 seconds and answers a recognized synchronization request (Recharged only).\n--session-watch observes for 45 seconds and answers known synchronization/keepalive packets.\n--select-character with --login-file selects the sole returned character, reads one response, then disconnects.\n--woodcutting-test approaches one available wood node with an already-equipped axe and attempts one harvest (90 seconds maximum).\n--pickup-test attempts at most one adjacent ground-item pickup, without moving, and observes for eight seconds.\n--npc-dialogue-test requests one visible NPC dialogue without walking or choosing a reply; --npc-name NAME selects a matching NPC.\n--quest-acknowledge acknowledges one choice-free dialogue from --npc-name and compares the confirmed journal/reward state; never selects a branch.\n--walk-to X,Y walks to one same-map ordinary-floor target before the chosen NPC test; never traverses a portal.\n--shop-roundtrip buys one offered item costing at most 50 currency units and resells only its confirmed unit; no retries.\n--shop-test reads one visible merchant listing without buying or selling; --npc-name NAME selects a merchant.\n--remote-paperdoll-test reads one nearby player’s profile without sending a message or trade invite.\n--paperdoll-test requests the current player’s read-only profile and checks its identity/equipment.\n--door-test opens and enters one ordinary unlocked door (90 seconds maximum); --door-destination ID restricts the destination.\n--portal-test traverses one reachable plain portal and verifies a step and return after arrival (90 seconds maximum).\n--combat-test approaches a nearby named starter creature and attempts up to three attacks, stopping if health falls or after 30 seconds.\n--walk-test additionally attempts one ordinary-floor step and return, requiring server confirmation.\n--enter-world enters the world and observes it for eight seconds, using --assets.\n--assets DIR --world-preview PNG renders verified cached scenery after selection.\n--render-map ID --assets DIR --world-preview PNG renders a cached map offline, without credentials or a server connection.\n--json emits a sanitized report. Success means initialization only, not playable compatibility.");
    return 0;
}
try
{
    var options = new Dictionary<string, string>();
    var official = false;
    var json = false;
    var sessionCheck = false;
    var watch = false;var benchmark=false;
    string? loginFile = null;
    string? assets = null, previewPath = null, npcName = null;
    int? renderMap = null, doorDestination = null;
    (int X,int Y)? walkTo=null;
    var selectCharacter = false;
    var enterWorld = false;
    var walkTest = false;
    var attackTest = false;
    var faceTest = false;
    var combatTest = false;
    var portalTest = false;
    var doorTest = false;
    var shopRoundTrip=false;var questAcknowledge=false;
    var pickupTest=false;var harvestTest=false;var dialogueTest=false;var shopTest=false;
    var paperdollTest=false;var remotePaperdollTest=false;
    for (var i = 0; i < args.Length; i++)
    {
        if(args[i]=="--render-benchmark"){benchmark=true;continue;}
        if (args[i] == "--render-map" && i+1 < args.Length) { renderMap = int.Parse(args[++i]); continue; }
        if (args[i] == "--assets" && i+1 < args.Length) { assets = args[++i]; continue; }
        if (args[i] == "--world-preview" && i+1 < args.Length) { previewPath = args[++i]; continue; }
        if (args[i] == "--login-file" && i + 1 < args.Length) { loginFile = args[++i]; continue; }
        if(args[i]=="--remote-paperdoll-test"){remotePaperdollTest=true;enterWorld=true;selectCharacter=true;continue;}
        if(args[i]=="--woodcutting-test"){harvestTest=true;enterWorld=true;selectCharacter=true;continue;}
        if(args[i]=="--door-destination" && i+1<args.Length){doorDestination=int.Parse(args[++i]);continue;}
        if(args[i]=="--walk-to" && i+1<args.Length)
        {
            var xy=args[++i].Split(',').Select(int.Parse).ToArray();
            if(xy.Length!=2 || xy.Any(n=>n<0 || n>252))throw new ArgumentException("Expected --walk-to X,Y.");
            walkTo=(xy[0],xy[1]);enterWorld=true;selectCharacter=true;continue;
        }
        if(args[i]=="--quest-acknowledge"){questAcknowledge=true;dialogueTest=true;enterWorld=true;selectCharacter=true;continue;}
        if(args[i]=="--npc-name" && i+1<args.Length){npcName=args[++i];continue;}
        if(args[i]=="--shop-roundtrip"){shopRoundTrip=true;shopTest=true;enterWorld=true;selectCharacter=true;continue;}
        if(args[i]=="--shop-test"){shopTest=true;enterWorld=true;selectCharacter=true;continue;}
        if(args[i]=="--npc-dialogue-test"){dialogueTest=true;enterWorld=true;selectCharacter=true;continue;}
        if(args[i]=="--pickup-test"){pickupTest=true;enterWorld=true;selectCharacter=true;continue;}
        if(args[i]=="--paperdoll-test"){paperdollTest=true;enterWorld=true;selectCharacter=true;continue;}
        if (args[i] == "--door-test") {doorTest=true; portalTest=true; enterWorld=true; selectCharacter=true; continue;}
        if (args[i] == "--portal-test") {portalTest=true; enterWorld=true; selectCharacter=true; continue;}
        if (args[i] == "--combat-test") {combatTest=true; enterWorld=true; selectCharacter=true; continue;}
        if (args[i] == "--face-test") {faceTest=true; enterWorld=true; selectCharacter=true; continue;}
        if (args[i] == "--attack-test") {attackTest=true; enterWorld=true; selectCharacter=true; continue;}
        if (args[i] == "--walk-test") {walkTest=true; enterWorld=true; selectCharacter=true; continue;}
        if (args[i] == "--enter-world") { enterWorld = true; selectCharacter = true; continue; }
        if (args[i] == "--select-character") { selectCharacter = true; continue; }
        if (args[i] == "--official") { official = true; continue; }
        if (args[i] == "--session-watch") { sessionCheck = true; watch = true; continue; }
        if (args[i] == "--session-check") { sessionCheck = true; continue; }
        if (args[i] == "--json") { json = true; continue; }
        if (args[i] is not ("--host" or "--port" or "--version" or "--dialect") || i + 1 >= args.Length)
            throw new ArgumentException($"Unknown or incomplete option: {args[i]}");
        options.Add(args[i], args[++i]);
    }
    if (renderMap != null)
    {
        if (assets == null || previewPath == null || renderMap <= 0 || renderMap > 64008 || loginFile != null || official || options.Count > 0)
            throw new ArgumentException("Offline rendering requires --render-map ID --assets DIR --world-preview PNG, without connection options.");
        var map = WorldMap.Load(await File.ReadAllBytesAsync(Path.Combine(assets,"data","maps",$"{renderMap:D5}.emf")),WorldMapCache.UsesResourceReferences(assets));
        if(benchmark)
        {
            var art=new WorldArtwork(assets);var camera=new WorldCamera(map.Width/2.0,map.Height/2.0,390,700);
            for(var warm=0;warm<5;warm++)WorldRenderer.Render(map,assets,camera:camera,artwork:art);
            var samples=new List<double>();var before=GC.GetAllocatedBytesForCurrentThread();
            for(var frame=0;frame<60;frame++)
            {
                var clock=System.Diagnostics.Stopwatch.StartNew();
                WorldRenderer.Render(map,assets,camera:camera,artwork:art,animationFrame:frame%4);
                samples.Add(clock.Elapsed.TotalMilliseconds);
            }
            var allocated=GC.GetAllocatedBytesForCurrentThread()-before;samples.Sort();
            Console.WriteLine(JsonSerializer.Serialize(new {status="render-benchmark",medianMs=samples[30],p95Ms=samples[56],bytesPerFrame=allocated/60}));
        }
        var raster = WorldRenderer.Render(map,assets,presentationMilliseconds:0);
        await File.WriteAllBytesAsync(previewPath,WorldRenderer.Png(raster));
        Console.WriteLine(JsonSerializer.Serialize(new { status = "offline-map-rendered", map.Name, map.Portals, map.Width, map.Height, terrainTiles = map.Layers[0].Count }));
        return 0;
    }
    if (official && options.Count > 0) throw new ArgumentException("Use --official or an explicit profile, not both.");
    var profile = ServerProfile.Official;
    if (!official)
    {
        var v = options["--version"].Split('.').Select(int.Parse).ToArray();
        if (v.Length != 3) throw new ArgumentException("Version must be X.Y.Z.");
        var dialect = options["--dialect"] switch { "classic" => ProtocolDialect.Classic, "recharged" => ProtocolDialect.Recharged, _ => throw new ArgumentException("Unknown dialect.") };
        profile = new(options["--host"], int.Parse(options["--port"]), v[0], v[1], v[2], dialect);
    }
    if (loginFile != null && (!official || sessionCheck))
        throw new ArgumentException("--login-file requires --official and cannot be combined with session checks.");
    if (selectCharacter && loginFile == null) throw new ArgumentException("--select-character requires --login-file.");
    if (previewPath != null && (assets == null || !selectCharacter)) throw new ArgumentException("--world-preview requires --assets and --select-character.");
    if(questAcknowledge && npcName is null)throw new ArgumentException("--quest-acknowledge requires --npc-name.");
    if (enterWorld && assets == null) throw new ArgumentException("--enter-world requires --assets.");
    // A stable per-installation ID; never fingerprint or expose the user's hardware serial.
    var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EndlessApple");
    Directory.CreateDirectory(folder);
    var identityPath = Path.Combine(folder, "installation-id");
    if (!File.Exists(identityPath)) await File.WriteAllTextAsync(identityPath, System.Security.Cryptography.RandomNumberGenerator.GetInt32(100000000, int.MaxValue).ToString());
    var identity = (await File.ReadAllTextAsync(identityPath)).Trim();
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(loginFile != null ? (portalTest || harvestTest || walkTo is not null?115:combatTest?55:35) : watch ? 60 : sessionCheck ? 35 : 12));
    if (loginFile != null)
    {
        char[] account = [], password = [];
        try
        {
            using (var reader = new StreamReader(loginFile))
            {
                account = (await reader.ReadLineAsync() ?? "").ToCharArray();
                password = (await reader.ReadLineAsync() ?? "").ToCharArray();
                if (account.Length == 0 || password.Length == 0)
                    throw new ArgumentException("Credential file must contain username and password on separate lines.");
            }
            WorldActor? worldAppearance=null;
            var login = await RechargedLogin.TestAsync(profile, identity, account, password, timeout.Token, selectSingleCharacter: selectCharacter,
                worldSession: enterWorld ? async (stream,session,welcome,token) =>
                {
                    var loaded = WorldRenderer.LoadPreview(welcome,assets!); // Validate the local map before entering.
                    var npcCatalog=NpcCatalog.Load(assets!);
                    var state = new RechargedWorldState(session.PlayerId,npcCatalog.CanTalk,npcCatalog.CanShop)
                        {QuestNpcLinkedQuest=npcCatalog.LinkedQuest,QuestName=QuestCatalog.Load(assets!).Find};
                    using var observation = CancellationTokenSource.CreateLinkedTokenSource(token);
                    observation.CancelAfter(TimeSpan.FromSeconds(portalTest || harvestTest || walkTo is not null?90:combatTest?30:shopRoundTrip || questAcknowledge?20:8));
                    var questCheck=questAcknowledge?new QuestAcknowledgeProbe():null;
                    var transaction=shopRoundTrip?new ShopRoundTripProbe():null;
                    var portal = portalTest ? new PortalProbe(welcome.MapId,doorTest,doorDestination) : null;
                    WorldMap? preparedMap = null;
                    var preparedMapId = 0;
                    var harvestCatalog=harvestTest?ItemCatalog.Load(assets!):null;
                    var harvest=harvestCatalog is null?null:new HarvestProbe(harvestCatalog);
                    var combat = combatTest ? new CombatProbe(loaded.Map,NpcCatalog.Load(assets!)) : null;
                    WorldActor? start = null;
                    var stepDirection = -1;
                    var moved = false;
                    var returned = false;
                    var attackQueued = false;
                    var attackSent = false;
                    (int X,int Y,int Direction)? blockedTurn=null;
                    var turnChecked=false;var blockedTurnSent=false;
                    long nextWalk=0;long? arrivedAt=null;
                    var pickupQueued=false;var dialogueQueued=false;
                    var inspectionQueued=false;WorldActor? inspectionTarget=null;
                    void Changed(RechargedWorldState world)
                    {
                        if (preparedMap != null && world.CurrentMapId == preparedMapId && world.PendingTransition == null)
                        { loaded = (preparedMap,loaded.Image); preparedMap = null; }
                        if((paperdollTest || remotePaperdollTest) && !inspectionQueued)
                        {
                            inspectionTarget=remotePaperdollTest ? world.Actors.FirstOrDefault(a=>a.Id!=world.Player?.Id) : world.Player;
                            if(inspectionTarget is {} inspected)inspectionQueued=world.RequestPaperdoll(inspected.Id);
                        }
                        if(pickupTest && !pickupQueued && world.Player is {} picker)
                        {
                            var item=world.GroundItems.Where(i=>Math.Abs(i.X-picker.X)+Math.Abs(i.Y-picker.Y)<=1).OrderBy(i=>i.Id).FirstOrDefault();
                            if(item is not null)pickupQueued=world.RequestPickup(item.Id);
                        }
                        if(shopTest && (walkTo is null || arrivedAt is not null) && world.Entered && !dialogueQueued && world.Npcs.FirstOrDefault(n=>n.DiedMilliseconds is null && npcCatalog.CanShop(n.DefinitionId) && (npcName is null || (npcCatalog.Name(n.DefinitionId)?.Contains(npcName,StringComparison.OrdinalIgnoreCase)??false))) is {} merchant)
                            dialogueQueued=world.RequestShop(merchant.Id);
                        if(dialogueTest && (walkTo is null || arrivedAt is not null) && world.Entered && !dialogueQueued && world.Npcs.FirstOrDefault(n=>n.DiedMilliseconds is null && (NpcInteraction.Resolve(npcCatalog,n.DefinitionId,world.QuestJournal).Kind==NpcInteractionKind.Conversation) && (npcName is null || (npcCatalog.Name(n.DefinitionId)?.Contains(npcName,StringComparison.OrdinalIgnoreCase)??false))) is {} npc)
                            dialogueQueued=world.RequestTalk(npc.Id,NpcInteraction.Resolve(npcCatalog,npc.DefinitionId,world.QuestJournal).QuestId);
                        questCheck?.Update(world);
                        transaction?.Update(world);
                        if(transaction?.Finished==true)observation.Cancel();
                        harvest?.Update(world,loaded.Map);
                        portal?.Update(world,loaded.Map);
                        combat?.Update(world);
                        if(faceTest && world.Entered && !world.MovePending && world.Player is {} turning)
                        {
                            if(!turnChecked && loaded.Map.CanWalk(turning.X,turning.Y))
                            {
                                turnChecked=true;
                                for(var d=0;d<4;d++)
                                {
                                    var x=turning.X+(d==1?-1:d==3?1:0);var y=turning.Y+(d==2?-1:d==0?1:0);
                                    if(d==turning.Direction || loaded.Map.CanWalk(x,y)&&!world.IsOccupied(x,y))continue;
                                    if(world.RequestMove(d))blockedTurn=(turning.X,turning.Y,d);
                                    break;
                                }
                            }
                            else if(blockedTurn is {} target)
                                blockedTurnSent=turning.Direction==target.Direction&&turning.X==target.X&&turning.Y==target.Y;
                        }
                        if(attackTest && world.Entered && world.Player is {} attacker)
                        {
                            if(!attackQueued)attackQueued=world.RequestAttack();
                            attackSent |= attacker.AttackStartedMilliseconds != null;
                        }
                        if (!walkTest || !world.Entered || world.Player is not {} player || world.MovePending) return;
                        if (start == null)
                        {
                            if (!loaded.Map.CanWalk(player.X,player.Y)) return;
                            start=player;
                            for(var d=0;d<4;d++)
                            {
                                var x=player.X+(d==1?-1:d==3?1:0);
                                var y=player.Y+(d==2?-1:d==0?1:0);
                                if (!loaded.Map.CanWalk(x,y) || world.IsOccupied(x,y)) continue;
                                stepDirection=d; world.RequestMove(d); break;
                            }
                        }
                        else if (!moved && (player.X!=start.X || player.Y!=start.Y))
                        { moved=true; world.RequestMove((stepDirection+2)%4); }
                        else if (moved && player.X==start.X && player.Y==start.Y) returned=true;
                    }
                    void WalkTo(RechargedWorldState world)
                    {
                        if(walkTo is not {} target || !world.Entered || world.TransitionPending || world.MovePending || world.Player is not {} player)return;
                        if(world.CurrentMapId!=welcome.MapId){observation.Cancel();return;}
                        if((player.X,player.Y)==target)
                        {
                            if(arrivedAt is null){arrivedAt=Environment.TickCount64;Changed(world);}
                            if(Environment.TickCount64-arrivedAt>8000)observation.Cancel();return;
                        }
                        if(Environment.TickCount64<nextWalk)return;
                        bool Walkable(int fx,int fy,int x,int y)=>loaded.Map.CanStep(fx,fy,x,y,world.Doors) && !world.IsOccupied(x,y) && !loaded.Map.Portals.Any(p=>p.X==x&&p.Y==y);
                        var step=WorldPathfinder.NextDirection(loaded.Map.Width,loaded.Map.Height,player.X,player.Y,target.X,target.Y,Walkable);
                        if(step is {} d && world.RequestMove(d))nextWalk=Environment.TickCount64+260;
                    }
                    try { await state.RunAsync(stream,session,welcome,Changed,observation.Token,(x,y)=>loaded.Map.CanWalk(x,y,state.Doors),
                        (transition,loadingToken)=>
                        {
                            loadingToken.ThrowIfCancellationRequested();
                            preparedMap = WorldMapCache.Load(assets!,transition.MapId,transition.RevisionLow,transition.RevisionHigh,transition.FileSize);
                            preparedMapId = transition.MapId;
                            return Task.CompletedTask;
                        },portal == null && harvest == null && walkTo is null ? null : world=>
                        {
                            WalkTo(world);portal?.Update(world,loaded.Map);harvest?.Update(world,loaded.Map);
                            if (portal?.MovementResumed==true || portal?.UnexpectedTransition==true || state.ConfirmedHarvest!=null) observation.Cancel();
                        },(x,y)=>loaded.Map.CanOpenDoor(x,y),harvestTarget:harvestCatalog is null?null:actor=>loaded.Map.GatheringTarget(actor,harvestCatalog),canStep:(fx,fy,x,y)=>loaded.Map.CanStep(fx,fy,x,y,state.Doors),canLeave:(x,y)=>loaded.Map.CanLeave(x,y)); }
                    catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
                    catch(IOException)
                    {
                        Console.WriteLine(JsonSerializer.Serialize(new {status="world-failure",map=state.CurrentMapId,pendingKind=state.PendingTransition?.Kind,pendingMap=state.PendingTransition?.MapId,playerPresent=state.Player is not null,position=state.Player is {} p?new {p.X,p.Y}:null,transitionPending=state.TransitionPending,packets=state.PacketCounts.Select(p=>new {action=p.Key.Action,family=p.Key.Family,count=p.Value})}));
                        throw;
                    }
                    if (previewPath != null)
                        await File.WriteAllBytesAsync(previewPath,WorldRenderer.Png(WorldRenderer.Render(loaded.Map,assets!,state.Actors,state.Player is {} focus ? new WorldCamera(focus.X,focus.Y) : null,npcs:state.Npcs,groundItems:state.GroundItems,openDoors:state.Doors.Snapshot(),playerEffects:state.PlayerEffects,npcEffects:state.NpcEffects)));
                    worldAppearance=state.Player;
                    Console.WriteLine(JsonSerializer.Serialize(new { status="world-state", entered=state.Entered,questAcknowledgement=questCheck?.Report(state),
                        walkReached=arrivedAt is not null,transactionStatus=transaction?.Status,transactionVerified=transaction?.Completed,
                        shop=state.Shop is {} shop?new {shop.Name,items=shop.Items,recipes=shop.Recipes.Count}:null, shopStatus=state.ShopStatus,shopIssue=state.ShopReplyIssue,
                        questObjectives=dialogueTest?state.QuestJournal?.Entries.Select(e=>new {e.QuestId,e.Text}).ToArray():null,
                        visibleNpcTypes=(dialogueTest||shopTest)?state.Npcs.Select(n=>new {n.X,n.Y,name=npcCatalog.Name(n.DefinitionId),type=npcCatalog.Type(n.DefinitionId),distance=state.Player is {} own?Math.Abs(n.X-own.X)+Math.Abs(n.Y-own.Y):-1}).ToArray():null,
                        unsupportedResourceUpdate=state.UnsupportedResourceUpdate is {} unsupportedResource ? new {unsupportedResource.Action,unsupportedResource.Length}:null,dialogueReplyIssue=state.DialogueReplyIssue,dialogueParseFailure=state.DialogueParseFailure,conversationDiagnostic=state.LastConversationDiagnostic,dialogueQueued,dialogueNotice=state.DialogueNotice is not null,
                        serverNoticeReceived=state.ServerNotice is not null,
                        dialogueReceived=state.QuestDialogue is not null,dialogue=state.QuestDialogue is {} q?new {titles=q.Titles,pages=q.Pages,choices=q.Choices}:null,dialoguePages=state.QuestDialogue?.Pages.Count,dialogueChoices=state.QuestDialogue?.Choices.Count,
                        resourceSnapshot=state.LastResourceSnapshot is {} snapshot ? new {map=snapshot.MapId,records=snapshot.Records,applied=snapshot.Applied} : null,
                        resourceCount=state.ResourceAmounts.Count,availableResources=state.ResourceAmounts.Count(r=>r.Value>0),harvestToolAvailable=harvest?.ToolAvailable,harvestTargetFound=harvest?.TargetFound,harvestAttackSent=harvest?.AttackSent,harvestRewardReceived=state.ConfirmedHarvest!=null,
                        pickupQueued,pickupConfirmed=state.ConfirmedPickup is not null,pickupPending=state.PendingPickup!=null,portalCandidates=portalTest?loaded.Map.Portals.Where(p=>doorDestination is null || p.DestinationMapId==doorDestination).ToArray():null,position=portalTest && state.Player is {} location?new {location.X,location.Y,walkable=loaded.Map.CanLeave(location.X,location.Y)}:null,portalTargetFound=portal?.TargetFound, doorOpened=portal?.DoorOpened, distanceToPortal=portal?.RemainingDistance, portalOccupied=portal?.TargetOccupied, portalReached=portal?.AtTarget, unexpectedTransition=portal?.UnexpectedTransition,transitionRequested=portal?.TransitionRequested, transitionCompleted=portal?.Completed, movementAfterTransition=portal?.MovementResumed,
                        paperdollTargetFound=inspectionTarget!=null,paperdollTargetMatches=state.Paperdoll is {} targetProfile && inspectionTarget is {} targetActor ? targetProfile.PlayerId==targetActor.Id && string.Equals(targetProfile.Name,targetActor.Name,StringComparison.OrdinalIgnoreCase) : (bool?)null,paperdollReceived=state.Paperdoll!=null, paperdollOwnIdentity=state.Paperdoll?.PlayerId==state.Player?.Id, paperdollNameMatches=state.Paperdoll is {} inspectedProfile && state.Player is {} inspectedActor ? string.Equals(inspectedProfile.Name,inspectedActor.Name,StringComparison.OrdinalIgnoreCase) : (bool?)null, paperdollEquipmentMatches=state.Paperdoll is {} inspectedEquipment && state.Equipment is {} ownEquipment ? inspectedEquipment.Equipment.Slots.SequenceEqual(ownEquipment.Slots) : (bool?)null, unsupportedPaperdollLength=state.UnsupportedPaperdollLength, actorCount=state.Actors.Count, npcCount=state.Npcs.Count,groundItemCount=state.GroundItems.Count, equipmentReceived=state.Equipment!=null, equipmentSlots=state.Equipment?.Slots.Count, equipmentAppearanceMatches=state.Equipment is {} eq && state.Player is {} equipped ? new[]{4,2,3,0,1}.Select((slot,i)=>eq.Slots[slot]==equipped.Equipment[i]).All(value=>value) : (bool?)null, unsupportedEquipmentLength=state.UnsupportedEquipmentLength, inventoryReceived=state.Inventory!=null, inventoryEntryCount=state.Inventory?.Entries.Count, ownPlayerPresent=state.Player != null, stepConfirmed=moved, returnConfirmed=returned, attackSent, combatTargetFound=combat?.TargetFound, combatDamageObserved=combat?.DamageObserved, combatDeathObserved=combat?.DeathObserved, blockedTurnAvailable=blockedTurn!=null, blockedTurnSent, movePending=state.MovePending,
                        actorInBounds=state.Player is {} a && a.X < loaded.Map.Width && a.Y < loaded.Map.Height,
                        supportedSkin=state.Player is {} b && b.Gender<2 && b.Skin<16,
                        packetCounts=state.PacketCounts.Select(p=>new {action=p.Key.Action,family=p.Key.Family,count=p.Value}) }));
                    return new SessionCheckResult(state.Entered && state.Player != null && (!walkTest || returned) && (!portalTest || portal!.MovementResumed) ? "world-entered" : "world-unconfirmed",
                        "Bounded world observation ended.",true,null,null,0);
                } : null);
            if (!enterWorld && previewPath != null && login.Welcome != null)
            {
                var preview = WorldRenderer.LoadPreview(login.Welcome, assets!);
                await File.WriteAllBytesAsync(previewPath, WorldRenderer.Png(preview.Image));
            }
            if (worldAppearance is {} entered && login.Characters?.SingleOrDefault()?.Appearance is {} selected)
                Console.WriteLine(JsonSerializer.Serialize(new { status="appearance-check",
                    gender=selected.Gender==entered.Gender,skin=selected.Skin==entered.Skin,
                    hair=selected.HairStyle==entered.HairStyle,color=selected.HairColor==entered.HairColor,
                    equipment=selected.Equipment.SequenceEqual(entered.Equipment) }));
            // Deliberately omit character names, identifiers, raw packets and exception data.
            Console.WriteLine(JsonSerializer.Serialize(new { status = login.Status,
                characterCount = login.Characters?.Count, action = login.Action,
                family = login.Family, bytes = login.ResponseBytes, mapId = login.Welcome?.MapId, mapBytes = login.Welcome?.MapFileSize }));
            return login.Status == (enterWorld ? "world-entered" : selectCharacter ? "selection-accepted" : "login-accepted") && login.Characters != null ? 0 : 2;
        }
        finally { Array.Clear(account); Array.Clear(password); }
    }
    if (sessionCheck)
    {
        var session = await RechargedSession.CheckAsync(profile, identity, timeout.Token, watch);
        Console.WriteLine(JsonSerializer.Serialize(new { timestamp = DateTimeOffset.UtcNow, profile, session }, new JsonSerializerOptions { WriteIndented = true }));
        return session.Status is "session-response" or "synchronization-replied" or "session-observed" ? 0 : 2;
    }
    var result = await Handshake.ProbeAsync(profile, identity, timeout.Token);
    if (json) Console.WriteLine(JsonSerializer.Serialize(new { timestamp = DateTimeOffset.UtcNow, profile, result }, new JsonSerializerOptions { WriteIndented = true }));
    else Console.WriteLine($"{profile.Host}:{profile.Port} / {profile.Version}\n{result.Status}: {result.Message}\nReply: {result.ReplyCode}; bytes: {result.ResponseBytes}");
    return result.Status == "init-accepted" ? 0 : 2;
}
catch (Exception ex) when (ex is ArgumentException or KeyNotFoundException or FormatException or OverflowException or InvalidDataException or IOException or System.Net.Sockets.SocketException or OperationCanceledException)
{
    Console.Error.WriteLine(ex is OperationCanceledException ? "Connection timed out or was cancelled." : ex.Message);
    return 1;
}
