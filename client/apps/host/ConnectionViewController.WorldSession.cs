using Endless.Apple.Protocol;
using Endless.Apple.World;
using Foundation;
using UIKit;
using CoreGraphics;
namespace Endless.Apple.iOS;

public sealed partial class ConnectionViewController
{
    private async Task<SessionCheckResult> RunWorldSessionAsync(Stream stream,RechargedSession session,RechargedWelcome welcome,CancellationToken token)
    {
        var root = ClientBundle.WorldAssets;
        status.Text = "Loading world…";
        using var screenAwake=new ScreenAwakeLease();
        await using var receive=new WorldReceivePumpStream(stream,token);stream=receive;
        var mapCache=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"EndlessApple","maps");
        var entryMap=await WorldMapCache.LoadOrDownloadAsync(root,mapCache,welcome.MapId,
            welcome.MapRevisionLow,welcome.MapRevisionHigh,welcome.MapFileSize,
            ct=>RechargedMapDownload.ReadAsync(stream,session,session.RequestLoginMap(welcome),welcome.MapFileSize,false,ct),token);
        var currentMap=entryMap;var currentMapId=welcome.MapId;
        worldPreview.Hidden = true;
        ClearCharacterChoices();
        var artwork = new WorldArtwork(root,assets:ClientAssets.For(root).Store);
#if MACCATALYST
        artwork.DesktopLifeEffects=true;artwork.DesktopEnvironmentEffects=true;
#endif
        var npcCatalog = artwork.Npcs;
        var classes=ClientAssets.For(root).Store.Classes;
        var state = new RechargedWorldState(session.PlayerId,npcCatalog.CanTalk,npcCatalog.CanShop,canTransport:npcCatalog.CanTransport,equipmentType:id=>artwork.Items.Find(id)?.Type,itemEffectTarget:id=>artwork.Items.Find(id)?.EffectTarget,cursedEquipment:id=>artwork.Items.Find(id)?.Cursed==true){TransportPayment=artwork.Items.TransportPayment,ObserveGiftBox=true,PredictLocalMovement=true,AuctionLotSize=id=>artwork.Items.Find(id)?.AuctionLotSize,GeneralSellPrice=id=>artwork.Items.Find(id)?.GeneralSellPrice??0};
#if DEBUG
        if(NSProcessInfo.ProcessInfo.Arguments.Contains("--action-latency") || NSProcessInfo.ProcessInfo.Arguments.Contains("--pipeline-profile"))state.ActionLatency=new();
#endif
#if DEBUG || FRAME_PROFILE
        if(NSProcessInfo.ProcessInfo.Arguments.Contains("--pipeline-profile") || NSProcessInfo.ProcessInfo.Arguments.Contains("--hud-profile"))state.PipelineTimings=new();
#endif
#if MACCATALYST
        var chatFilter=ClientAssets.For(root).ChatFilter;
        state.FilterChatText=(message,policy)=>chatFilter.Value?.Filter(message,policy)??message;
        state.QuestSignAt=(x,y)=>currentMap.SignAt(x,y)?.QuestId;
        state.MapBlocksGroundDrops=()=>currentMap.BlocksGroundDrops;
        state.AuthoredMapWeather=()=>currentMap.AuthoredWeather;
        if(ServerProfile.Official.WireVersion==RechargedWireVersion.Current0459)
        {
            state.MapAllowsPlayerGhostWalk=()=>currentMap.AllowsPlayerGhostWalk;
            state.MapRestrictsInvitationsInGhostMode=()=>currentMap.RestrictsInvitationsInGhostMode;
            state.WalkingNpcCollisionMode=npcCatalog.CollisionMode;
            state.WalkingNpcType=npcCatalog.Type;
        }
#endif
        state.MapBlocksFastTravel=()=>currentMap.BlocksFastTravel;
        state.SceneTileCleared+=(x,y)=>currentMap=currentMap.ClearSceneTile(x,y);
        state.LoadCutscene=id=>WorldCutsceneScript.Parse(id,File.ReadAllBytes(Path.Combine(root,"data","scene",$"sce{id:000}.ess")));
        state.CutsceneNpcDefinition=npcCatalog.SceneDefinition;
        var effectCatalog=artwork.Effects;state.CutsceneEffectSound=id=>effectCatalog.Find(id)?.Sound;state.WorldEffectDuration=id=>effectCatalog.Find(id)?.DurationMilliseconds;
        WorldMap? preparedMap = null;
        var preparedMapId = 0;
        state.CutsceneNpcInstanceId=id=>(preparedMap??currentMap).SceneNpcInstanceId(id);
        var sceneRevision = 0;
        var intent=new WorldInteractionIntent();
        WorldFramePresenter? frames=null;
#if MACCATALYST
        state.DesktopActorTiming=true;
#endif
        state.SpawnPointOnMap=()=>currentMap.SpawnPoint;
        (int Scene,int X,int Y)? lastSpawnStep=null;
        int? PlayerLevel()=>state.PlayerLevel;
        state.DashCanStep=(fx,fy,x,y)=>currentMap.PortalAt(fx,fy) is null && currentMap.PortalAt(x,y) is null && currentMap.CanStep(fx,fy,x,y,state.Doors);
        state.QuestClassName=classes.Find;state.QuestItemName=id=>artwork.Items.Find(id)?.Name;state.QuestNpcName=npcCatalog.Name;state.QuestNpcLinkedQuest=npcCatalog.LinkedQuest;state.QuestName=ClientAssets.For(root).Store.Quests.Find;
        state.LuckyCharmItemAllowed=id=>artwork.Items.Find(id) is {LuckyCharmSelectable:true};
        state.QuestItemEligible=id=>WorldQuestItemRules.CanUse(id,ClientAssets.For(root).Store.Quests,PlayerLevel(),state.QuestJournal,state.QuestHistory);
        bool EligiblePortal(MapPortal portal)=>WorldPortalRules.CanRequest(portal,state.Inventory,artwork.Items,state.QuestJournal,state.QuestHistory,PlayerLevel());
        bool CanEnterPortal(int x,int y)=>WorldPortalRules.CanEnter(currentMap.PortalAt(x,y),PlayerLevel());
        bool CanWalkWorld(int x,int y)=>CanEnterPortal(x,y) && currentMap.CanWalk(x,y,state.Doors);
        bool CanStepWorld(int fx,int fy,int x,int y,bool plan=false)=>CanEnterPortal(x,y) && currentMap.CanStep(fx,fy,x,y,state.Doors,planDoorOpening:plan,portalEligibility:EligiblePortal);
        bool CanOpenPortal(int x,int y)=>currentMap.PortalAt(x,y) is {} portal && EligiblePortal(portal);
        void BlockedPortal(int x,int y)
        {
            if(currentMap.PortalAt(x,y) is not {} portal || EligiblePortal(portal))return;
            if(!WorldPortalRules.CanEnter(portal,PlayerLevel()))
            {hud?.UpdateWorldMessage($"Requires level {portal.MinimumLevel}.");return;}
            if(portal.Type is 4 or 5)
            {
                if(state.QuestHistory is null || state.QuestHistoryStatus is not null)state.RequestQuestHistory();
                else if(portal.Type==5 && state.QuestJournal is null)state.RequestJournal();
                hud?.UpdateWorldMessage("This gate requires quest progress.");
            }
            else if(portal.Type==3)hud?.UpdateWorldMessage("This door requires a key.");
            else if(portal.ShowsControlledGateNotice)hud?.UpdateWorldMessage("This gate is controlled by something else on this map. Try to find it.");
            else if(portal.Type==8)hud?.UpdateWorldMessage("This gate is closed.");
        }
        bool CanOpenChest(int x,int y)=>currentMap.TileTypes.GetValueOrDefault((x,y))==67 && currentMap.ChestAt(x,y) is {} chest
            && (chest.Type>0 || WorldPortalRules.HasKey(chest.Key,state.Inventory,artwork.Items));
        state.CanFillWater=(x,y)=>currentMap.TileTypes.GetValueOrDefault((x,y))==64;
#if MACCATALYST
        state.FillableContainer=id=>artwork.Items.Find(id)?.Subtype==26;
#endif
        bool FillWaterAt(int x,int y)
        {
#if MACCATALYST
            if(!state.RequestWaterSource(x,y))hud?.UpdateWorldMessage("Unable to open the water source right now.");
#else
            var bucket=state.Inventory?.Entries.FirstOrDefault(e=>e.ItemId==46 && e.Amount>0 && e.Descriptor is not null)?.Descriptor;
            if(bucket is null || !state.RequestWaterFill(x,y,bucket))hud?.UpdateWorldMessage("Unable to fill a bucket right now.");
#endif
            // One interaction attempt ends this approach, including local refusal.
            return true;
        }
        void ClearDestination()
        {intent.RouteTarget=null;intent.Approach=null;hud?.SetDestination(null,frames?.Camera);}
        void ClearWorldInteraction()
        {
            state.CancelUnsentSkillUse();
            ClearDestination();
            state.Harvest.Cancel();
        }
        stopWorldIntent=()=>{ClearWorldInteraction();state.CancelMovementIntent();};
        hud = new GameHudView(root,direction => {ClearWorldInteraction();state.RequestManualMove(direction);},ReturnToCharacterSelection)
        { Frame = View!.Bounds, AutoresizingMask = UIViewAutoresizing.FlexibleWidth | UIViewAutoresizing.FlexibleHeight };
        using var frameOwner=new WorldFramePresenter(hud,state.PipelineTimings);frames=frameOwner;
#if MACCATALYST
        hud.SwitchOwnLoadout=state.RequestLoadout;
#endif
#if MACCATALYST
        hud.DesktopServerAddress=$"{ServerProfile.Official.Host}:{ServerProfile.Official.Port}";
#endif
        hud.RestoreQuickCast($"{ServerProfile.Official.Host}:{ServerProfile.Official.Port}",welcome.CharacterId);
        hud.PaperdollRequested+=id=>state.RequestPaperdoll(id);
#if MACCATALYST
        hud.RequestInspectedQuests=state.RequestInspectedCompletedQuests;
#endif
        hud.MapOpened+=()=>stopWorldIntent?.Invoke();
        var inventoryController=new WorldInventoryController(state,hud,artwork.Items,classes,ClearDestination);
        void UpdateActions()=>inventoryController.Update();
        hud.StatTrainingOpened+=()=>{intent.RouteTarget=null;intent.Approach=null;state.CancelMovementIntent();state.Harvest.Cancel();hud?.SetDestination(null,frames?.Camera);};
        hud.StatTrainingRequested+=stat=>
        {
            ClearDestination();
            if(!state.RequestStatPoint(stat))hud?.UpdateWorldMessage("Stat points changed or busy. Try again when ready.");
            hud?.UpdateTraining(state.ConfirmedLevel,state.Points,state.CanSpendStatPoint,state.StatSpendStatus,state.StatSpendPending && !state.StatSpendUnconfirmed);
        };
#if DEBUG
        state.SkillRequestDiagnosticCompleted+=diagnostic=>
        {if(diagnostic.Outcome is "timeout" or "malformed" or "refused" or "session-ended")Console.WriteLine("skill-request-diagnostic "+System.Text.Json.JsonSerializer.Serialize(diagnostic,ConversationDiagnosticJsonContext.Default.WorldSkillRequestDiagnostic));};
        state.ConversationDiagnosticCompleted+=diagnostic=>Console.WriteLine(
            "npc-conversation-diagnostic "+System.Text.Json.JsonSerializer.Serialize(diagnostic,ConversationDiagnosticJsonContext.Default.WorldConversationDiagnostic));
#endif
        WorldSocialBindings.Bind(state,hud,()=>stopWorldIntent?.Invoke(),UpdateActions);
        var skillController=new WorldSkillController(state,hud,npcCatalog,artwork.Items,classes,()=>currentMap,PlayerLevel,ClearWorldInteraction);
        WorldDialogueBindings.Bind(state,hud);
        hud.TransferOpened+=()=>stopWorldIntent?.Invoke();
        var transferController=new WorldTransferController(state,hud,npcCatalog,skillController.Requirement);
        void RefreshTransfers()=>transferController.Update();
        hud.MovementReleased+=state.ReleaseManualMovement;
        hud.MovementSampled+=state.MaintainHeldMovement;
        hud.FaceRequested+=direction=>{stopWorldIntent?.Invoke();state.RequestManualFace(direction);};
        hud.MovementReady=()=>sceneActive && state.CanRequestMovement && state.MovementPosition is {} at && currentMap.CanLeave(at.X,at.Y);
        hud.MovementFacing=()=>state.InputFacing;
        hud.CanRepeatAttack=()=>state.CanRepeatAttack;
        hud.AttackRequested+=()=>{intent.RouteTarget=null;intent.Approach=null;state.ReleaseManualMovement();hud?.SetDestination(null,frames?.Camera);if(!state.RequestAttack() && state.AttackStatus is {} message)hud?.UpdateWorldMessage(message);};
        var interactionRouter=new WorldInteractionRouter(state,hud,intent,()=>currentMap,
            ()=>frames?.Camera is {} camera?new WorldView(camera,frames!.Scale):null,()=>frames?.Picking,npcCatalog,artwork.Items,
            ()=>stopWorldIntent?.Invoke(),transferController,CanOpenChest,CanOpenPortal,BlockedPortal);
        hud.WorldTapped+=interactionRouter.Tap;
#if MACCATALYST
        state.WhisperReception=DesktopInputSettings.Whispers;
        state.NpcSpeechAlwaysLogged=artwork.Npcs.IsWeddingPriest;
        state.NpcSpeechMode=artwork.Npcs.VisibilityMode;
        hud.DesktopWhisperReceptionChanged=mode=>state.WhisperReception=mode;
        hud.DescribePointer=interactionRouter.DescribePointer;
        hud.GridCursorAt=interactionRouter.GridCursorAt;
        hud.InspectPointer=interactionRouter.InspectPointer;
#endif
        View.AddSubview(hud);
        var presenter=new WorldHudPresenter(state,hud,classes,npcCatalog,transferController.UpdateListings,artwork);
        state.CanSitOnChair=(fx,fy,x,y)=>currentMap.CanSitOnChair(fx,fy,x,y);
        state.RangedAttack=actor=>RangedTracePresentation.Attack(actor,artwork.Items,Environment.TickCount64);
        state.NpcAttackSoundId=id=>artwork.Npcs.Graphic(id)>0?artwork.Npcs.AttackSound(id):null;
        state.NpcDeathSoundId=id=>artwork.Npcs.DeathSound(id);
        state.FootprintTrailTile=(x,y)=>currentMap.TileTypes.GetValueOrDefault((x,y))==97;
        state.FootprintKind=(x,y)=>currentMap.FootprintKindAt(x,y);
        state.NpcTrackStyle=npcCatalog.TrackStyle;
        state.NpcWalkSound=id=>artwork.Npcs.WalkSound(id);
        var trapClock=new MapTrapPhaseClock();
        state.MechanismSound=(id,activation)=>state.CurrentMapId==currentMapId && state.Player is {} listener
            ?MapMechanismAudio.Receipt(currentMap.Mechanisms,id,activation,listener.X,listener.Y):null;
        state.MechanismTimerSound=ids=>state.CurrentMapId==currentMapId && state.Player is {} listener
            ?MapMechanismAudio.Countdown(currentMap.Mechanisms,ids,listener.X,listener.Y):null;
        if(artwork.DesktopEnvironmentEffects)
            state.AmbientVariantSounds=variant=>state.CurrentMapId==currentMapId && state.Player is {} listener
                ?trapClock.Receive(currentMap,variant,listener.X,listener.Y,state.Actors):[];
        state.WeaponSound=actor=>WorldWeaponAudio.Sound(actor,artwork.Items);
        state.FishingRodEquipped=actor=>artwork.Items.Find(actor.Equipment.ElementAtOrDefault(3))?.Subtype==17;
        state.FishingTile=(x,y)=>currentMap.TileTypes.GetValueOrDefault((x,y)) is >=50 and <=53;
#if MACCATALYST
        state.StepSound=(x,y,tx,ty)=>CharacterHop.DesktopStepCue(currentMap,x,y,tx,ty,remote:false);
        state.RemoteStepSound=(x,y,tx,ty)=>CharacterHop.DesktopStepCue(currentMap,x,y,tx,ty,remote:true);
        state.SplashStepTile=(x,y)=>CharacterHop.DesktopStepTile(currentMap,x,y)==30;
        state.NpcRemovalSoundId=id=>artwork.Npcs.RemovalSound(id);
        state.NpcAlertSoundId=id=>artwork.Npcs.AlertSound(id);
        state.NpcIdleSoundId=id=>artwork.Npcs.IdleSound(id);
        state.NpcIdleSoundsEnabled=()=>sceneActive && AudioSettings.NpcSoundsEnabled && AudioSettings.EffectsEnabled;
        state.LocalSurfaceSound=(x,y)=>CharacterHop.DesktopSurfaceCue(currentMap,x,y);
#else
        state.StepSound=(x,y,tx,ty)=>!currentMap.MutesPlayerSteps && (CharacterHop.IsHopTile(currentMap,x,y) || CharacterHop.IsHopTile(currentMap,tx,ty))?32:null;
#endif
        bool activeWorld=true;
        using var audio=new WorldSessionAudio(root,state.CutsceneSoundGeneration,artwork.DesktopEnvironmentEffects);
        sceneSounds=audio.Sounds;mapMusic=audio.Music;mapLoops=audio.Loops;
        if(!sceneActive){audio.Music.Suspend();audio.Loops?.Suspend();}
        int animationFrame=0;
        var animationClock=System.Diagnostics.Stopwatch.StartNew();
        using var animationCancellation=CancellationTokenSource.CreateLinkedTokenSource(token);
        using var worldDisplayPulse=new WorldDisplayFramePulse();
        await using var presentation=new WorldSessionPresentation(new WorldFrameRenderer(root,artwork),npcCatalog.IdleStyle,
            input=>activeWorld && sceneActive && !state.TransitionPending && input.SpellHighlight==hud?.SpellHighlight && input.SpellTargetViewportY==hud?.SpellTargetViewportY && input.SceneRevision==sceneRevision && hud?.MapViewRevision==input.ViewRevision,
            (input,frame,buffer,picking)=>
            {
                frameOwner.Present(input,frame,buffer,picking,intent.Approach is {} approachIntent?(approachIntent.Target.X,approachIntent.Target.Y):intent.RouteTarget??state.PendingMoveDestination);
                if(frame.AmbientSounds.Count>0)audio.Sounds.Play(frame.AmbientSounds);
                audio.Loops?.Move(input.Map,state.DisplayPlayer is {} listener?(listener.X,listener.Y):null);
                state.RecordActionPresentation(input.MovementLatencyId,input.AttackLatencyId);
            },token,effectDuration:state.WorldEffectDuration,display:worldDisplayPulse);
        var movementCorrection=state.MovementCorrectionRevision;
        var localMotionFrames=new LocalMotionFrameGate();
        var questMarkers=new QuestMarkerResolver(ClientAssets.For(root).Store.Quests,npcCatalog);
        void QueueScene(WorldSceneSnapshot? captured=null,bool wakeLoop=true)
        {
            if(!activeWorld || !sceneActive || state.TransitionPending)return;
            var viewport=hud?.RenderSize??(Width:320,Height:480);
            var snapshot=captured??presentation.Snapshots.Capture(state,currentMap);
            localMotionFrames.Changed(state.PredictedDashPlayer??state.DisplayPlayer,state.SceneRevision,state.MovementCorrectionRevision);
            presentation.Queue(new(currentMap,sceneRevision,hud?.MapViewRevision??0,viewport.Width,viewport.Height,hud?.RenderScale??1,
                snapshot.Actors,snapshot.Npcs,snapshot.Items,
                snapshot.Doors,snapshot.Cutscene,snapshot.Effects,snapshot.PlayerEffects,snapshot.NpcEffects,state.Player?.Id,
                hud?.MovementHeld==true || intent.RouteTarget is not null || intent.Approach is not null,state.PendingMoveDestination,
                hud?.InspectionCenter,hud?.MapRenderView,hud?.MapFollowsPlayer==true,animationFrame){EntityCoverage=state.NpcVisibilityCoverage,SpellHighlight=hud?.SpellHighlight,SpellTargetViewportY=hud?.SpellTargetViewportY,MovementLatencyId=state.ActionLatency?.LatestConfirmed(WorldTimedAction.Movement,state.SceneRevision)??0,AttackLatencyId=state.ActionLatency?.LatestConfirmed(WorldTimedAction.Attack,state.SceneRevision)??0,LocalPrediction=state.PredictLocalMovement,LocalStepStartedMilliseconds=state.LocalStepStartedMilliseconds,MovementVia=state.PredictedMovementVia??state.LocalStepOrigin,MovementDirection=state.PredictedMovementDirection,MovementCorrectionRevision=state.MovementCorrectionRevision,AnimationClockMilliseconds=animationClock.ElapsedMilliseconds,SnapshotDeadlineMilliseconds=snapshot.NextChangeMilliseconds,PipelineTimingId=state.PipelineTimings?.Latest??0,GroundDevices=state.GroundDevices,
#if MACCATALYST
                    ArenaBoundaries=state.ArenaBoundaries,ViewerAdministrativeRank=state.AdministrativeRank,NpcImpactUntil=state.NpcImpactUntil,ShowMapShadows=hud?.ShowMapShadows!=false,
#endif
                    Resources=snapshot.Resources,RangedTraces=snapshot.Traces,QuestNpcDefinitions=hud?.ShowQuestMarkers==true?questMarkers.AvailableDefinitions(state.QuestRepository,state.ConfirmedLevel,state.UnavailableQuestOffers):null},wakeLoop:wakeLoop);
        }
        using var displayRefresh=new WorldDisplayRefresh(()=>
        {
            if(!activeWorld || token.IsCancellationRequested)return;
            var scene=presentation.Snapshots.Capture(state,currentMap);
            presenter.UpdatePanels(currentMap,scene);
            RefreshTransfers();
            // Modal refreshes may disable controls; always restore current eligibility last.
            UpdateActions();
            state.PipelineTimings?.PanelsUpdated(state.PipelineTimings.Latest);
        });
        resumeWorldPresentation=()=>{presentation.Invalidate();displayRefresh.Request();QueueScene();};
        hud.ViewportChanged+=()=>{presentation.Invalidate();QueueScene();};
        // The router runs first; a new route/approach must wake an idle loop now.
        hud.WorldTapped+=(x,y)=>QueueScene();
        hud.MovementReleased+=()=>{presentation.Invalidate();QueueScene();};
        var navigation=new WorldNavigationController(state,intent,()=>currentMap,artwork.Items,
            new(CanStepWorld,CanOpenChest,FillWaterAt,()=>hud?.SetDestination(null,frames?.Camera),RefreshTransfers,message=>hud?.UpdateWorldMessage(message)));
        async Task Animate()
        {
            try
            {
                while (activeWorld)
                {
                    await presentation.WaitAsync(sceneActive && state.Entered && !state.TransitionPending,intent.RouteTarget is not null || intent.Approach is not null,animationCancellation.Token);
                    if (!activeWorld || !sceneActive || !state.Entered || state.TransitionPending) continue;
                    if(!navigation.Tick(Environment.TickCount64))continue;
                    animationFrame = (int)(animationClock.Elapsed.TotalSeconds*4)%4;
                    QueueScene(wakeLoop:false);
                }
            }
            catch (OperationCanceledException) when (animationCancellation.IsCancellationRequested) { }
        }
        var animationTask = Animate();
#if DEBUG || FRAME_PROFILE
        using var vitalsProfile=NSProcessInfo.ProcessInfo.Arguments.Contains("--hud-profile")?new VitalsPresentationProfiler():null;
        if(vitalsProfile is not null){session.FrameReceived+=vitalsProfile.FrameReceived;session.PacketReceived+=vitalsProfile.PacketDecoded;}
#endif
        try
        {
        void RefreshWorld()
        {
            var world=state;
            var vitalsChanged=hud?.UpdateVitals(world.DisplayPlayer)==true;
            if(vitalsChanged)world.PipelineTimings?.VitalsUpdated(world.PipelineTimings.Latest);
            if(movementCorrection!=world.MovementCorrectionRevision)
            {
                movementCorrection=world.MovementCorrectionRevision;intent.RouteTarget=null;intent.Approach=null;
                hud?.StopControls();hud?.SetDestination(null,frames?.Camera);
            }
            audio.Drain(world,sceneActive);
            if (world.SceneRevision != sceneRevision)
            {
                sceneRevision = world.SceneRevision;
                intent.RouteTarget = null; intent.Approach=null; presentation.ClearPending(); frameOwner.Clear();hud?.DismissPlayerOptions();
                hud?.StopControls(); hud?.RecenterCamera(); hud?.SetDestination(null,null);
            }
            if (preparedMap != null && world.CurrentMapId == preparedMapId && world.PendingTransition == null)
            {
                currentMap=preparedMap;currentMapId=preparedMapId;
                preparedMap = null;
            }
            hud?.SetMapLoading(world.TransitionPending);
            if(world.TransitionPending)audio.Loops?.Move(currentMap,null);
            trapClock.Enter(currentMap);
            currentMap=currentMap.WithEnvironment(world.MapSwitchValues,world.MapMechanismStates,
                world.WorldLightPhase,world.MapLight,world.AmbientVariant,world.EnabledAmbientGroups,
                currentMap.Traps.Count>0 && world.TrapPulseUntil>0,
                currentMap.Traps.Count>0 && world.TrapPhaseReceived,trapClock.HeldTiles);
            if(world.Entered && !world.TransitionPending)
            {
                audio.Music.Update(currentMap);
#if MACCATALYST
                audio.Music.UpdateServerCue(world.MusicCue);
#endif
                if(world.Player is {} spawnWalker)
                {
                    var next=(world.SceneRevision,spawnWalker.X,spawnWalker.Y);
                    if(lastSpawnStep is {} before && before.Scene==next.SceneRevision && before!=next &&
                        currentMap.SpawnPoint is {} point && (point.X,point.Y)==(next.X,next.Y) &&
                        world.RequestSpawnRegistration(point))stopWorldIntent?.Invoke();
                    lastSpawnStep=next;
                }
            }
            hud?.UpdateMapEntry(currentMap.Name,world.SceneRevision,world.Entered && !world.TransitionPending && world.Player is not null);
            status.Text = world.TransitionPending ? "Loading map…" : currentMap.Name;
            detail.Text = world.Entered ? "World connected" : "Entering world…";
            if(world.CutsceneMovementLocked){intent.RouteTarget=null;intent.Approach=null;}
            var snapshot=presentation.Snapshots.Capture(world,currentMap);
            presenter.UpdateImmediate(currentMap,snapshot);
#if DEBUG
            UpdateLiveDiagnosticState(world);
#endif
            UpdateActions();
            displayRefresh.Request();
            QueueScene(snapshot);
            response.Text = world.Player is {} own
                ? currentMap.CanLeave(own.X,own.Y) ? "Connected" : "Movement unavailable: the character position does not match a walkable map tile."
                : "Connected · waiting for character";
        }
        using var worldRefresh=new WorldDisplayRefresh(RefreshWorld);
        await state.RunAsync(stream,session,welcome,world =>
        {
            // Damage and local motion remain immediate. Durable HUD work and
            // remote-only frame requests coalesce once per display opportunity.
            var vitalsChanged=hud?.UpdateVitals(world.DisplayPlayer)==true;
            if(vitalsChanged)world.PipelineTimings?.VitalsUpdated(world.PipelineTimings.Latest);
#if DEBUG || FRAME_PROFILE
            vitalsProfile?.Presented(vitalsChanged,world.PipelineTimings?.LatestSample);
#endif
            if(world.SceneRevision!=sceneRevision || world.TransitionPending)RefreshWorld();
            else
            {
                // A sent step/Dash must reach the worker now, rather than waiting
                // an extra display opportunity behind panel/nearby-entity work.
                if(localMotionFrames.Changed(world.PredictedDashPlayer??world.DisplayPlayer,world.SceneRevision,world.MovementCorrectionRevision))QueueScene();
                worldRefresh.Request();
            }
        },token,CanWalkWorld,async (transition,loadingToken)=>
        {
            preparedMap = await WorldMapCache.LoadOrDownloadAsync(root,mapCache,transition.MapId,
                transition.RevisionLow,transition.RevisionHigh,transition.FileSize,
                ct=>RechargedMapDownload.ReadAsync(stream,session,session.RequestTransitionMap(transition),
                    transition.FileSize,true,ct,body=>state.Apply(body)),loadingToken);
            preparedMapId = transition.MapId;
        },tick:artwork.DesktopEnvironmentEffects?world=>audio.TickWeather(world,sceneActive):null,canOpenDoor:CanOpenPortal,canInteractPortal:(x,y)=>currentMap.PortalAt(x,y) is {} portal && WorldPortalRules.CanInteract(portal),harvestTarget:actor=>currentMap.GatheringTarget(actor,artwork.Items),canStep:(fx,fy,x,y)=>CanStepWorld(fx,fy,x,y),canLeave:(x,y)=>currentMap.CanLeave(x,y),canOpenChest:CanOpenChest,doorBlocked:BlockedPortal,canInspectObject:(x,y)=>currentMap.TileTypes.GetValueOrDefault((x,y)) is 60 or 61 &&
            (!artwork.DesktopEnvironmentEffects || state.Player is {} actor && currentMap.CanClickDesktopQuestObject(x,y,actor.X,actor.Y)),canExitQuestObject:(x,y)=>currentMap.TileTypes.GetValueOrDefault((x,y))==62,noticeBoardAt:(x,y)=>currentMap.TileTypes.GetValueOrDefault((x,y)) is >=70 and <=77 and var type?type-70:null,collectionTarget:id=>currentMap.ResourceById(id) is {Type:>=0 and <=2} resource?(resource.X,resource.Y):null,canPredictMovement:(x,y)=>currentMap.PortalAt(x,y) is null && currentMap.TileTypes.GetValueOrDefault((x,y)) is 0 or 14,canPredictEntry:(x,y)=>currentMap.PortalAt(x,y) is {Type:0} && CanEnterPortal(x,y));
        }
        finally
        {
#if DEBUG || FRAME_PROFILE
            if(vitalsProfile is not null){session.FrameReceived-=vitalsProfile.FrameReceived;session.PacketReceived-=vitalsProfile.PacketDecoded;}
#endif
#if DEBUG
            if(state.PipelineTimings is {} pipeline)
            {
                WorldPipelineProfile.Save(pipeline.Snapshot(),state.ActionLatency?.Snapshot());
            }
#endif
            displayRefresh.Dispose();
            resumeWorldPresentation=null;stopWorldIntent=null;
            mapMusic=null;mapLoops=null;sceneSounds=null;audio.Sounds.Stop();
            activeWorld = false;
            presentation.ClearPending();
            animationCancellation.Cancel();
            try{await animationTask;}finally{await presentation.DisposeAsync();}
        }
        return new SessionCheckResult("disconnected","World session ended.",true,null,null,0);
    }
}
