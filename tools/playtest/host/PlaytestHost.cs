using System.Text.Json;
using Endless.Apple.Protocol;
using Endless.Apple.Playtest;
using Endless.Apple.World;

internal static class PlaytestHost
{
    private static string? FailureCode(SessionFailureCause? cause) => cause switch
    {
        SessionFailureCause.SignInResponseLimit => "sign-in-response-limit",
        SessionFailureCause.SignInTimeout => "sign-in-timeout",
        SessionFailureCause.SignInConnectionClosed => "sign-in-connection-closed",
        SessionFailureCause.MovementConfirmationTimeout => "movement-confirmation-timeout",
        SessionFailureCause.WorldLoadingTimeout => "world-loading-timeout",
        SessionFailureCause.CombatConfirmationTimeout => "combat-confirmation-timeout",
        _ => null,
    };

    public static async Task<int> RunAsync(string[] args)
    {
        // Separate opt-in entry point: existing one-shot probes keep their short lifetime.
        if(args.Contains("--help"))
        {
            Console.WriteLine("--play --official --login-file PATH --assets DIR [--spectator PORT] [--session-minutes 0..720; 0 = until stopped]\nJSON lines on stdin; increasing positive id and op. Mutations require the observed mapId; equip/reply/craft require the observed key. observe, walk(x,y), face(direction), attack, gather, collect(target), equip(key), pickup(target), talk(target), shop(target), reply(target or null,key), craft(index,key), transport(target), travel(index,key; zero cost only), close, stop. No automatic purchases, quest abandonment, drop or junk; explicitly authorized quest-abandon uses a fresh observed quest key. After the session budget (default 15 minutes), returns to safety before ending; stdin EOF requests safe shutdown.");return 0;
        }
        string? credentials=null,root=null;var trace=args.Contains("--trace");int? spectatorPort=null;var sessionMinutes=15;
        for(var i=0;i<args.Length;i++)
        {
            if(args[i] is "--play" or "--official" or "--trace" or "--manual-control" or "--ghostable-npcs" or "--action-latency" or "--visibility-evidence" or "--stop-on-verification")continue;
            if(args[i] is "--login-file" && i+1<args.Length){credentials=args[++i];continue;}
            if(args[i] is "--spectator" && i+1<args.Length && int.TryParse(args[++i],out var port) && port is >=1024 and <=65535){spectatorPort=port;continue;}
            if(args[i] is "--session-minutes" && i+1<args.Length && int.TryParse(args[++i],out var minutes) && minutes is >=0 and <=720){sessionMinutes=minutes;continue;}
            if(args[i] is "--assets" && i+1<args.Length){root=args[++i];continue;}
            throw new ArgumentException("Unsupported playtest option.");
        }
        if(!args.Contains("--official") || credentials is null || root is null)throw new ArgumentException("Play requires --official, --login-file and --assets.");
        var lockFolder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"EndlessApple");
        Directory.CreateDirectory(lockFolder);
        using var sessionLock=new FileStream(Path.Combine(lockFolder,"playtest-session.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        PlaytestSpectator? observer;
        try{observer=spectatorPort is {} listenPort ? new PlaytestSpectator(root,listenPort) : null;}
        catch(System.Net.HttpListenerException e) when(e.NativeErrorCode is 48 or 98 or 10048 or 183)
        {
            Console.WriteLine("{\"status\":\"failed\",\"portRetryable\":true,\"failure\":\"SpectatorPortBusy\"}");
            return 1;
        }
        await using var spectator=observer;
        if(spectatorPort is {} activePort)Console.WriteLine(JsonSerializer.Serialize(new {status="spectator",url=$"http://127.0.0.1:{activePort}/"}));
        var items=ItemCatalog.Load(root);var npcs=NpcCatalog.Load(root);var quests=QuestCatalog.Load(root);
        using var lifetime=new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var startupDeadline=Environment.TickCount64+60000;var intentionalStop=false;
        void StopSession(){intentionalStop=true;lifetime.Cancel();}
        PlaytestController? activeController=null;
        ConsoleCancelEventHandler stopHandler=(_,e)=>
        {
            e.Cancel=true;
            if(activeController is {} controller)controller.RequestSafeStop();
            else StopSession();
        };
        Console.CancelKeyPress+=stopHandler;
        char[] account=[],password=[];var serverNoticeSeen=false;var worldReady=false;RechargedWorldState? activeWorld=null;
        try
        {
            using(var reader=new StreamReader(credentials))
            {account=(await reader.ReadLineAsync()??"").ToCharArray();password=(await reader.ReadLineAsync()??"").ToCharArray();}
            var folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"EndlessApple");
            Directory.CreateDirectory(folder);var identityPath=Path.Combine(folder,"installation-id");
            if(!File.Exists(identityPath))await File.WriteAllTextAsync(identityPath,System.Security.Cryptography.RandomNumberGenerator.GetInt32(100000000,int.MaxValue).ToString());
            var identity=(await File.ReadAllTextAsync(identityPath)).Trim();
            var result=await RechargedLogin.TestAsync(ServerProfile.Official,identity,account,password,lifetime.Token,
                selectSingleCharacter:true,worldSession:async(stream,session,welcome,token)=>
                {
                    // Authentication is not world readiness. Keep the startup
                    // deadline through map loading and initial scene entry.
                    var sessionStarted=Environment.TickCount64;
                    if(trace)session.PacketPrepared+=(action,family)=>Console.WriteLine(JsonSerializer.Serialize(new {status="packet-prepared",action,family,time=Environment.TickCount64}));
                    if(trace)session.PacketReceived+=(action,family,length)=>Console.WriteLine(JsonSerializer.Serialize(new {status="packet-received",action,family,length,time=Environment.TickCount64}));
                    // Header-only capture also accounts for resource variants that
                    // the state parser does not yet support. No raw payloads.
                    session.PacketReceived+=(action,family,length)=>{
                        if(family==81)Console.WriteLine(JsonSerializer.Serialize(new {
                            status="verification-packet",receivedUtc=DateTimeOffset.UtcNow,receivedMilliseconds=Environment.TickCount64,rawAction=action,rawFamily=family,length}));
                        if(family==60)Console.WriteLine(JsonSerializer.Serialize(new {
                            status="resource-packet",receivedUtc=DateTimeOffset.UtcNow,
                            receivedMilliseconds=Environment.TickCount64,rawAction=action,rawFamily=family,length}));
                    };
                    var mapCache=Path.Combine(root,"cache","maps");
                    var map=await WorldMapCache.LoadOrDownloadAsync(root,mapCache,welcome.MapId,
                        welcome.MapRevisionLow,welcome.MapRevisionHigh,welcome.MapFileSize,
                        ct=>RechargedMapDownload.ReadAsync(stream,session,session.RequestLoginMap(welcome),welcome.MapFileSize,false,ct),token);
                    WorldMap? prepared=null;var preparedId=0;var skillCatalog=SkillCatalog.Load(root);
                    var state=new RechargedWorldState(session.PlayerId,npcs.CanTalk,npcs.CanShop,id=>items.Find(id)?.Type==10,id=>npcs.Type(id)==20,equipmentType:id=>items.Find(id)?.Type,itemEffectTarget:id=>items.Find(id)?.EffectTarget,cursedEquipment:id=>items.Find(id)?.Cursed==true)
                        {StopOnHumanVerification=args.Contains("--stop-on-verification"),TransportPayment=items.TransportPayment,AuctionLotSize=id=>items.Find(id)?.AuctionLotSize,GeneralSellPrice=id=>items.Find(id)?.GeneralSellPrice??0,SkillChant=id=>skillCatalog.Find(id)?.Chant,QuestClassName=ClassCatalog.Load(root).Find,QuestItemName=id=>items.Find(id)?.Name,QuestNpcName=npcs.Name,QuestNpcLinkedQuest=npcs.LinkedQuest,QuestName=quests.Find,IsCollectibleNpc=npcs.IsCollectibleNpc};
                    state.SceneTileCleared+=(x,y)=>
                    {
                        map=map.ClearSceneTile(x,y);
                        if(trace)Console.WriteLine(JsonSerializer.Serialize(new {status="scene-tile-cleared",mapId=state.CurrentMapId,x,y}));
                    };
                    if(args.Contains("--action-latency"))state.ActionLatency=new();
                    state.Harvest.Diagnostic+=(stage,node)=>Console.WriteLine(JsonSerializer.Serialize(new {status="harvest-stage",stage,node,mapId=state.CurrentMapId,timeMs=Environment.TickCount64}));
                    state.SkillRequestDiagnosticCompleted+=diagnostic=>
                    {if(diagnostic.Outcome is "timeout" or "malformed" or "refused" or "session-ended")Console.WriteLine(JsonSerializer.Serialize(new {status="skill-request-diagnostic",diagnostic}));};
                    int? Level()=>state.ConfirmedLevel??(state.Experience is {} xp?WorldLevelProgress.FromTotal(xp.Total).Level:null);
                    bool CanEnter(int x,int y)=>WorldPortalRules.CanEnter(map.PortalAt(x,y),Level());
                    bool Eligible(MapPortal portal)=>WorldPortalRules.CanRequest(portal,state.Inventory,items,state.QuestJournal,state.QuestHistory,Level());
                    void BlockedGate(int x,int y)
                    {
                        if(map.PortalAt(x,y) is not {Type:4 or 5} gate)return;
                        if(state.QuestHistory is null || state.QuestHistoryStatus is not null)state.RequestQuestHistory();
                        else if(gate.Type==5 && state.QuestJournal is null)state.RequestJournal();
                    }
                    state.WalkingNpcCollisionMode=npcs.CollisionMode;
                    state.WalkingNpcType=npcs.Type;
                    state.GhostableNpcs=args.Contains("--ghostable-npcs");
                    state.DashCanStep=(fx,fy,x,y)=>map.PortalAt(fx,fy) is null && map.PortalAt(x,y) is null && map.CanStep(fx,fy,x,y,state.Doors);
                    state.SkillUseDefinition=id=>skillCatalog.Find(id)?.Use;
                    state.CanSitOnChair=(fx,fy,x,y)=>map.IsChair(x,y) && WorldChairRules.CanSit(map.TileTypes.GetValueOrDefault((x,y)),fx,fy,x,y);
                    state.FishingRodEquipped=actor=>items.Find(actor.Equipment.ElementAtOrDefault(3))?.Subtype==17;
                    state.FishingTile=(x,y)=>map.TileTypes.GetValueOrDefault((x,y)) is >=50 and <=53;
                    state.CanTeachSkill=npcs.CanTeachSkill;
                    var classes=ClassCatalog.Load(root);
                    state.ClassResetAllowed=id=>classes.Find(id) is not null;
                    state.SkillEligibility=offer=>WorldSkillRules.Unmet(offer,state.Skills,state.Attributes,Level(),state.ConfirmedClassId,classes,state.QuestHistory);
                    state.AttackRestriction=actor=>WorldAttackRules.Restriction(actor,items);
                    activeWorld=state;
                    var repository=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../../"));
                    PlaytestItemLookup? itemLookups;
                    try{itemLookups=new PlaytestItemLookup(repository,root,items,npcs);}
                    catch(Exception error) when(error is IOException or System.Net.Sockets.SocketException or UnauthorizedAccessException or PlatformNotSupportedException)
                    {itemLookups=null;Console.WriteLine("{\"status\":\"lookup-mailbox-unavailable\"}");}
                    await using var lookupLifetime=itemLookups;

                    state.ResourceReceived+=receipt=>Console.WriteLine(JsonSerializer.Serialize(new {
                        status="resource-receipt",receivedUtc=DateTimeOffset.UtcNow,
                        receivedMilliseconds=receipt.ReceivedMilliseconds,mapId=receipt.MapId,action=receipt.Action,
                        kind=receipt.HarvestResourceId is not null?"harvest":receipt.Action==13?"snapshot":"update",
                        node=receipt.HarvestResourceId,
                        amounts=receipt.Amounts.OrderBy(p=>p.Key).Select(p=>new {node=p.Key,amount=p.Value}),
                        playerX=state.Player?.X,playerY=state.Player?.Y
                    }));
                    state.LoadCutscene=id=>WorldCutsceneScript.Parse(id,File.ReadAllBytes(Path.Combine(root,"data","scene",$"sce{id:000}.ess")));
                    state.CutsceneNpcDefinition=npcs.SceneDefinition;
                    state.CutsceneNpcInstanceId=id=>(prepared??map).SceneNpcInstanceId(id);
                    var effects=EffectCatalog.Load(root);state.CutsceneEffectSound=id=>effects.Find(id)?.Sound;state.WorldEffectDuration=id=>effects.Find(id)?.DurationMilliseconds;
                    var controller=new PlaytestController(items,npcs,Console.WriteLine,StopSession,manualControl:args.Contains("--manual-control"));
                    activeController=controller;
                    using var inputLifetime=CancellationTokenSource.CreateLinkedTokenSource(token);
                    var input=Task.Run(()=>ReadCommands(controller,inputLifetime.Token));
                    var announcedMap=0;var tracedScene=-1;var verificationRevision=0;var announcedNoticeRevision=0;
                    var visibilityEvidence=args.Contains("--visibility-evidence")?new PlaytestVisibilityTrace():null;
                    void Tick(RechargedWorldState w)
                    {
                        itemLookups?.Tick(w);
                        visibilityEvidence?.Capture(w);
                        if(w.ServerNotice is not null && w.ServerNoticeRevision!=announcedNoticeRevision)
                        {
                            announcedNoticeRevision=w.ServerNoticeRevision;
                            //36/3 is an ordinary in-world warning, not a login
                            //refusal. It must not poison all later recovery.
                            Console.WriteLine(JsonSerializer.Serialize(new {status=worldReady?"world-warning":"server-notice"}));
                            if(!worldReady)serverNoticeSeen=true;
                        }
                        if(trace && tracedScene!=w.SceneRevision)
                        {tracedScene=w.SceneRevision;Console.WriteLine(JsonSerializer.Serialize(new {status="scene",w.SceneRevision,w.CurrentMapId,destination=w.PendingTransition?.MapId,time=Environment.TickCount64}));}
                        if(prepared is not null && w.CurrentMapId==preparedId && !w.TransitionPending){map=prepared;prepared=null;}
                        if(announcedMap!=w.CurrentMapId && w.Entered && w.Player is {} p && !w.TransitionPending)
                        {
                            if(!worldReady)lifetime.CancelAfter(Timeout.InfiniteTimeSpan);
                            worldReady=true;announcedMap=w.CurrentMapId;
                            Console.WriteLine(JsonSerializer.Serialize(new {status="ready",mapId=w.CurrentMapId,map.Name,p.X,p.Y}));
                        }
                        if(sessionMinutes>0 && Environment.TickCount64-sessionStarted>=sessionMinutes*60000L)controller.RequestSafeStop();
                        if(w.HumanVerificationRevision!=verificationRevision)
                        {
                            verificationRevision=w.HumanVerificationRevision;
                            Console.WriteLine(JsonSerializer.Serialize(new {status="verification-progress",phase=w.HumanVerificationStatus,map=w.CurrentMapId}));
                        }
                        if(w.HumanVerificationRequired)
                        {spectator?.Capture(w,map);return;}
                        controller.Tick(w,map);
                        spectator?.Capture(w,map,controller.MovementDestination,controller.SaleProceedsProgress);
                    }
                    try
                    {
                        await state.RunAsync(stream,session,welcome,Tick,token,
                            (x,y)=>CanEnter(x,y) && map.CanWalk(x,y,state.Doors),
                            async (transition,ct)=>
                            {
                                ct.ThrowIfCancellationRequested();
                                prepared=await WorldMapCache.LoadOrDownloadAsync(root,mapCache,transition.MapId,
                                    transition.RevisionLow,transition.RevisionHigh,transition.FileSize,
                                    downloadToken=>RechargedMapDownload.ReadAsync(stream,session,session.RequestTransitionMap(transition),
                                        transition.FileSize,true,downloadToken,body=>state.Apply(body)),ct);
                                preparedId=transition.MapId;
                            },Tick,(x,y)=>map.PortalAt(x,y) is {} portal && Eligible(portal),p=>map.GatheringTarget(p,items),(fx,fy,x,y)=>CanEnter(x,y) && map.CanStep(fx,fy,x,y,state.Doors),(x,y)=>map.CanLeave(x,y),canOpenChest:(x,y)=>map.TileTypes.GetValueOrDefault((x,y))==67 && map.ChestAt(x,y) is {} chest && (chest.Type>0 || WorldPortalRules.HasKey(chest.Key,state.Inventory,items)),doorBlocked:BlockedGate,canInteractPortal:(x,y)=>map.PortalAt(x,y) is {} portal && WorldPortalRules.CanInteract(portal),canInspectObject:(x,y)=>map.TileTypes.GetValueOrDefault((x,y)) is 60 or 61,collectionTarget:id=>map.ResourceById(id) is {Type:>=0 and <=2} resource?(resource.X,resource.Y):null);
                    }
                    finally{inputLifetime.Cancel();try{await input.WaitAsync(TimeSpan.FromSeconds(1));}catch(TimeoutException){}}
                    return new SessionCheckResult("play-ended","Playtest ended.",true,null,null,0);
                });
            Console.WriteLine(JsonSerializer.Serialize(new {
                status=result.StartupRetryable?"failed":result.Status,detail=result.Message,
                startupRetryable=result.StartupRetryable,
                failure=result.StartupRetryable?"StartupConnectionClosed":null,
                cause=FailureCode(result.FailureCause) ?? (result.Status=="login-closed"?(result.StartupRetryable?"pre-sign-in-connection-closed":"login-connection-closed"):null),
                initializationReplyCode=result.InitializationReplyCode,responseBytes=result.ResponseBytes}));return result.Status=="play-ended"?0:1;
        }
        catch(WorldVerificationException error)
        {
            Console.WriteLine(JsonSerializer.Serialize(new {status="verification-required",
                cause=error.StoppedOnChallenge?"verification-requested":"captcha-unconfirmed",sessionRetryable=false}));
            return 1;
        }
        catch(OperationCanceledException)
        {
            // Login has its own shorter deadline. Its token can expire while
            // the host lifetime is still live; that is not an explicit stop.
            var startupRetryable=!worldReady && !serverNoticeSeen && !intentionalStop &&
                (!lifetime.IsCancellationRequested || Environment.TickCount64>=startupDeadline);
            Console.WriteLine(JsonSerializer.Serialize(new {status=startupRetryable?"failed":"stopped",startupRetryable,failure=startupRetryable?"StartupTimeout":null}));
            return startupRetryable?1:0;
        }
        catch(Exception e) when(e is System.Net.Sockets.SocketException or IOException or InvalidDataException or ArgumentException or InvalidOperationException or IndexOutOfRangeException or NullReferenceException)
        {
            serverNoticeSeen |= !worldReady && activeWorld?.ServerNotice is not null;
            // The farmer may recover established-world failures, but never a notice or cancellation.
            var sessionRetryable=worldReady && !serverNoticeSeen && !lifetime.IsCancellationRequested;
            var socket=e as System.Net.Sockets.SocketException ?? e.InnerException as System.Net.Sockets.SocketException;
            var networkRetryable=!serverNoticeSeen && socket?.SocketErrorCode is
                System.Net.Sockets.SocketError.NetworkDown or System.Net.Sockets.SocketError.NetworkUnreachable
                or System.Net.Sockets.SocketError.HostUnreachable or System.Net.Sockets.SocketError.HostNotFound
                or System.Net.Sockets.SocketError.TryAgain;
            var startupRetryable=!worldReady && !serverNoticeSeen && !intentionalStop &&
                (e is EndOfStreamException || socket?.SocketErrorCode is System.Net.Sockets.SocketError.TimedOut
                    or System.Net.Sockets.SocketError.ConnectionReset or System.Net.Sockets.SocketError.ConnectionAborted
                    or System.Net.Sockets.SocketError.ConnectionRefused);
            var frame=new System.Diagnostics.StackTrace(e,true).GetFrames()?.FirstOrDefault(f=>f.GetMethod()?.DeclaringType?.Namespace?.StartsWith("Endless.Apple.")==true);
            Console.WriteLine(JsonSerializer.Serialize(new {status="failed",detail="Session ended; reconnect explicitly after inspecting the failure.",
                sessionRetryable,startupRetryable,networkRetryable,networkError=socket?.SocketErrorCode.ToString(),failure=e.GetType().Name,source=frame?.GetMethod()?.DeclaringType?.Name,method=frame?.GetMethod()?.Name,file=Path.GetFileName(frame?.GetFileName()),line=frame?.GetFileLineNumber(),
                cause=FailureCode((e as SessionRecoveryException)?.Cause) ?? "session-failure"}));return 1;
        }
        finally{Console.CancelKeyPress-=stopHandler;Array.Clear(account);Array.Clear(password);}
    }
    private static async Task ReadCommands(PlaytestController controller,CancellationToken token)
    {
        var options=new JsonSerializerOptions{PropertyNameCaseInsensitive=true,UnmappedMemberHandling=System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow};
        try
        {
            // Bound input before parsing; never echo input, exception text, credentials or packets.
            var buffer=new char[1];var line=new System.Text.StringBuilder();var oversized=false;
            while(await Console.In.ReadAsync(buffer.AsMemory(),token)>0)
            {
                if(buffer[0]!='\n') {if(line.Length<4096)line.Append(buffer[0]);else oversized=true;continue;}
                try
                {
                    if(oversized)throw new JsonException();
                    var command=JsonSerializer.Deserialize<PlaytestCommand>(line.ToString(),options)??throw new JsonException();
                    if(!controller.Enqueue(command))Console.WriteLine("{\"status\":\"busy\"}");
                }
                catch(JsonException){Console.WriteLine("{\"status\":\"invalid-command\"}");}
                line.Clear();oversized=false;
            }
        }
        catch(OperationCanceledException) when(token.IsCancellationRequested){}
        catch(IOException){Console.WriteLine("{\"status\":\"input-closed\"}");}
        finally{if(!token.IsCancellationRequested)controller.RequestSafeStop();}
    }
}
