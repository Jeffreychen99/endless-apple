using Endless.Apple.Protocol;
using Endless.Apple.World;
using Foundation;
using UIKit;

namespace Endless.Apple.iOS;

public sealed partial class ConnectionViewController
{
    private bool TryShowDiagnosticPreview()
    {
#if FRAME_PROFILE
        // Optimized profiling builds always enter the offline preview, before
        // remembered sign-in or diagnostic login can be considered.
        if(!launchCheckStarted){launchCheckStarted=true;ShowFramePipelinePreview();return true;}
#endif
#if DEBUG
        if(!launchCheckStarted && NSProcessInfo.ProcessInfo.Arguments.Contains("--sound-lifetime-check"))
        {launchCheckStarted=true;CheckSoundLifetime();return true;}
#if MACCATALYST
        if(!launchCheckStarted && NSProcessInfo.ProcessInfo.Arguments.Contains("--music-recovery-check"))
        {launchCheckStarted=true;CheckMusicRecovery();return true;}
        if(!launchCheckStarted && NSProcessInfo.ProcessInfo.Arguments.Contains("--status-redesign-preview"))
        {launchCheckStarted=true;ShowHudCapPreview(redesign:true);return true;}
        if(!launchCheckStarted && NSProcessInfo.ProcessInfo.Arguments.Contains("--hud-cap-preview"))
        {launchCheckStarted=true;ShowHudCapPreview();return true;}
        if(!launchCheckStarted && NSProcessInfo.ProcessInfo.Arguments.Contains("--login-frame-preview"))
        {launchCheckStarted=true;ShowLoginFramePreview();return true;}
        if(!launchCheckStarted && NSProcessInfo.ProcessInfo.Arguments.Contains("--phone-auction-native-preview"))
        {launchCheckStarted=true;ShowPhoneAuctionPreview();return true;}
        if(!launchCheckStarted && NSProcessInfo.ProcessInfo.Arguments.Contains("--compact-panels-preview"))
        {launchCheckStarted=true;ShowCompactPanelsPreview();return true;}
        if(!launchCheckStarted && NSProcessInfo.ProcessInfo.Arguments.Contains("--phone-forms-native-preview"))
        {launchCheckStarted=true;ShowPhoneFormsNativePreview();return true;}
#endif
        if(!launchCheckStarted && NSProcessInfo.ProcessInfo.Arguments.Contains("--board-style-preview"))
        {launchCheckStarted=true;ShowBoardStylePreview();return true;}
        if(!launchCheckStarted && NSProcessInfo.ProcessInfo.Arguments.Contains("--dialogue-style-preview"))
        {launchCheckStarted=true;ShowDialogueStylePreview();return true;}
        if(!launchCheckStarted && NSProcessInfo.ProcessInfo.Arguments.Contains("--wood-overlays-preview"))
        {launchCheckStarted=true;ShowWoodOverlaysPreview();return true;}
        if(!launchCheckStarted && NSProcessInfo.ProcessInfo.Arguments.Contains("--wood-panels-preview"))
        {launchCheckStarted=true;ShowWoodPanelsPreview();return true;}
        if(!launchCheckStarted && (NSProcessInfo.ProcessInfo.Arguments.Contains("--button-style-preview") || NSProcessInfo.ProcessInfo.Arguments.Contains("--wood-style-preview")))
        {launchCheckStarted=true;ShowButtonStylePreview();return true;}
#if !MACCATALYST
        if(!launchCheckStarted && NSProcessInfo.ProcessInfo.Arguments.Contains("--phone-core-preview"))
        {launchCheckStarted=true;ShowPhoneCorePreview();return true;}
#endif
#if MACCATALYST
        if(!launchCheckStarted && NSProcessInfo.ProcessInfo.Arguments.Contains("--desktop-start-preview"))
        {launchCheckStarted=true;VerifyDesktopStart();return true;}
        if(!launchCheckStarted && NSProcessInfo.ProcessInfo.Arguments.Contains("--service-forms-preview"))
        {launchCheckStarted=true;ShowServiceFormsPreview();return true;}
#endif
        if(!launchCheckStarted && NSProcessInfo.ProcessInfo.Arguments.Contains("--account-forms-preview"))
        {launchCheckStarted=true;ShowAccountFormsPreview();return true;}
        if(!launchCheckStarted && NSProcessInfo.ProcessInfo.Arguments.Contains("--session-motion-preview")){launchCheckStarted=true;ShowSessionMotionPreview();return true;}
        if(!launchCheckStarted && NSProcessInfo.ProcessInfo.Arguments.Contains("--predictive-dash-preview")){launchCheckStarted=true;ShowPredictiveDashPreview();return true;}
        if(!launchCheckStarted && NSProcessInfo.ProcessInfo.Arguments.Contains("--session-vitals-preview")){launchCheckStarted=true;ShowSessionVitalsPreview();return true;}
        if(!launchCheckStarted && (NSProcessInfo.ProcessInfo.Arguments.Contains("--presentation-preview") || NSProcessInfo.ProcessInfo.Arguments.Contains("--extended-presentation-preview")))
        {launchCheckStarted=true;ShowPresentationPreview();return true;}
        if(!launchCheckStarted && NSProcessInfo.ProcessInfo.Arguments.Contains("--world-feedback-preview"))
        {launchCheckStarted=true;ShowWorldFeedbackPreview();return true;}
        if(!launchCheckStarted && NSProcessInfo.ProcessInfo.Arguments.Contains("--dash-preview"))
        {launchCheckStarted=true;ShowDashPreview();return true;}
        if(!launchCheckStarted && NSProcessInfo.ProcessInfo.Arguments.Contains("--hopping-preview"))
        {launchCheckStarted=true;ShowHoppingPreview();return true;}
        if(!launchCheckStarted && (NSProcessInfo.ProcessInfo.Arguments.Contains("--frame-pipeline-preview")
            || NSProcessInfo.ProcessInfo.Arguments.Contains("--walking-cadence-preview")))
        {launchCheckStarted=true;ShowFramePipelinePreview();return true;}
        if (!launchCheckStarted && NSProcessInfo.ProcessInfo.Arguments.Contains("--keychain-self-test"))
        {
            launchCheckStarted = true;
            status.Text = RememberedAccount.SelfTest() ? "Keychain checks passed" : "Keychain checks failed";
            Console.WriteLine(status.Text);
            detail.Text = "Synthetic account: empty, save, read, replace, remove. No server connection.";
            return true;
        }
#endif
        if (!launchCheckStarted && NSProcessInfo.ProcessInfo.Arguments.Contains("--hud-preview"))
        {
            launchCheckStarted = true;
            var root = ClientBundle.WorldAssets;
            var map=WorldMapCache.LoadBundled(root,1);
            var pacyDevicePreview=NSProcessInfo.ProcessInfo.Arguments.Contains("--pacy-device-preview");
            var dialogueCompletedPreview=NSProcessInfo.ProcessInfo.Arguments.Contains("--dialogue-completed-preview");
            var dialogueWaitPreview=dialogueCompletedPreview || NSProcessInfo.ProcessInfo.Arguments.Contains("--dialogue-wait-preview");
            if(pacyDevicePreview)map=WorldMapCache.LoadBundled(root,81);
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--npc-anchor-preview"))
            {
                var floor=WorldMapCache.LoadBundled(root,21).Layers[0].First(t=>t.Graphic>0).Graphic;
                map=new WorldMap("NPC tile alignment",12,12,floor,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray());
            }
            var actor=new WorldActor(1,"Preview",map.Width/2,map.Height/2,0,0,0,1,0,100,100,new int[9]);
            if(pacyDevicePreview)actor=actor with {X=17,Y=38};
            actor=actor with {Tp=75,MaxTp=100,Stamina=60,MaxStamina=100};
#if MACCATALYST
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--downed-preview"))
                actor=actor with {Downed=true,Hp=0,DeathStartedMilliseconds=Environment.TickCount64};
#endif
            var medikitPreview=NSProcessInfo.ProcessInfo.Arguments.Contains("--medikit-preview");var medikitHasTarget=!NSProcessInfo.ProcessInfo.Arguments.Contains("--medikit-no-target-preview");if(medikitPreview)actor=actor with {Direction=3};
            var occasionalIdlePreview=NSProcessInfo.ProcessInfo.Arguments.Contains("--occasional-idle-npc-preview");
            var artwork=new WorldArtwork(root,occasionalIdlePreview?new(_=>0):null);
#if MACCATALYST
        artwork.DesktopLifeEffects=true;artwork.DesktopEnvironmentEffects=true;
#endif
            var npcEffectPreview=NSProcessInfo.ProcessInfo.Arguments.Contains("--npc-effect-preview");var npcEffectPhase=0;
            var playerEffectPreview=NSProcessInfo.ProcessInfo.Arguments.Contains("--player-effect-preview");var playerEffectPhase=0;
            WorldPlayerEffect[] consumedPotionEffects=[];
            CutscenePresentation? previewScene=null;
            int[] sceneItemSounds=[];
            int[] sceneEffectSounds=[];
            WorldSceneEffect[] previewWorldEffects=[];
            WorldGroundDevice[]? previewDevices=NSProcessInfo.ProcessInfo.Arguments.Contains("--ground-device-preview")?
                [new(GroundDeviceKind.Trap,1,358,0,actor.X+1,actor.Y,0,""),
                 new(GroundDeviceKind.Deployment,2,8,0,actor.X,actor.Y+1,0,"")]:null;
            var worldEffectPreview=NSProcessInfo.ProcessInfo.Arguments.Contains("--world-effect-preview");
#if MACCATALYST
#if DEBUG
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--class-progress-preview"))
                NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(650),_=>
                {
                    var rows=Enumerable.Range(1,7).Select(i=>new ClassProgress(i,i*200,i,i*100)).ToArray();
                    if(hud is {} game)game.PreviewClassProgress(actor,artwork,rows);
                });
#endif
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--area-banner-preview"))
                NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(650),_=>
                {
                    var town=WorldMapCache.LoadBundled(root,15);
                    hud?.UpdateAreaBanners(town.AreaBanners,1,actor with {X=13,Y=54},10);
                });
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--map-sign-preview"))
                NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(650),_=>
                {
                    var town=WorldMapCache.LoadBundled(root,14);
                    if(town.SignAt(21,41) is {} sign)hud?.ShowMapSign(sign,new RechargedWorldState(actor.Id));
                });
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--quest-reward-preview"))
                NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(650),_=>
                    hud?.UpdateQuestReward(new(3,160,2),null));
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--instrument-preview"))
                NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(650),_=>
                {
                    var panel=new DesktopInstrument(root,new(2,false),_=>true,()=>{})
                        {ModalPresentationStyle=UIModalPresentationStyle.OverFullScreen};
                    PresentViewController(panel,false,null);
                });
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--effect-bars-preview"))
                NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(650),_=>
                {
                    hud?.UpdateMapProgress(new(3,10,7));
                    hud?.UpdateActiveStatuses([new(true,5,1,long.MaxValue),new(false,42,2,Environment.TickCount64+120000)]);
                });
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--loot-box-preview"))
                NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(650),_=>
                {
                    var offer=new LootBoxOffer(174,1,5,"Treasure chest",[new(17,3,2),new(1,20,1),new(46,1,0)]);
                    var panel=new DesktopLootBox(root,ItemCatalog.Load(root),offer,new RechargedWorldState(actor.Id))
                        {ModalPresentationStyle=UIModalPresentationStyle.OverFullScreen};
                    PresentViewController(panel,false,null);
                });
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--bounty-board-preview"))
                NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(650),_=>
                {
                    var board=new BountyBoard(2,15,[new(1,1,3,5,false,100,1,45),new(2,1,8,8,false,120,1,55)]);
                    var panel=new DesktopBounties(root,NpcCatalog.Load(root),ItemCatalog.Load(root),board,(_,_)=>{},()=>{})
                        {ModalPresentationStyle=UIModalPresentationStyle.OverFullScreen};
                    PresentViewController(panel,false,null);
                });
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--dungeon-board-preview"))
                NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(650),_=>
                {
                    var panel=new DesktopDungeonBoard(root,new DungeonBoard("Dungeon preview",24),()=>{})
                        {ModalPresentationStyle=UIModalPresentationStyle.OverFullScreen,PreferredContentSize=new CGSize(484,290)};
                    PresentViewController(panel,false,null);
                });
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--boss-bar-preview"))
                NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(650),_=>
                {
                    var catalog=NpcCatalog.Load(root);
                    var id=Enumerable.Range(1,catalog.Count).First(n=>catalog.BossType(n)>0);
                    hud?.UpdateBossBars([new(14,id,73,false)],catalog);
                });
#if DEBUG
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--event-score-preview"))
                NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(650),_=>hud?.VerifyEventScore());
#endif
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--illustrated-notice-preview"))
                NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(650),_=>
                    hud?.UpdateServerInformation(new("Information","A message from the server.",1),true));
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--rain-preview") || NSProcessInfo.ProcessInfo.Arguments.Contains("--frost-preview"))
                NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(450),_=>
                    hud?.UpdateDesktopWeather(new(NSProcessInfo.ProcessInfo.Arguments.Contains("--frost-preview")?4:7,2)));
#if DEBUG
            var showSnowMotion=NSProcessInfo.ProcessInfo.Arguments.Contains("--snow-motion-preview");
            if(showSnowMotion || NSProcessInfo.ProcessInfo.Arguments.Contains("--rain-motion-preview"))
                NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(350),_=>hud?.VerifyDesktopPrecipitation(showSnowMotion));
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--frost-clock-preview"))
                NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(350),_=>hud?.VerifyDesktopFrost());
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--environment-hit-preview"))
                NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(650),_=>
                {
                    if(hud is not {} view)return;
                    view.CaptureDesktopPreview("eo-environment-hit-before");
                    view.UpdateEnvironmentalTint(new(1,Environment.TickCount64));
                    NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(150),_=>
                        view.CaptureDesktopPreview("eo-environment-hit-peak"));
                    NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(1350),_=>
                        view.CaptureDesktopPreview("eo-environment-hit-after"));
                });
#endif
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--shadow-master-preview"))
                NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(450),_=>
                {
                    var panel=new DesktopNpcDesk(new RechargedWorldState(actor.Id),new NpcDesk(NpcDeskKind.ShadowMaster,7),DialogCatalog.Load(root))
                        {ModalPresentationStyle=UIModalPresentationStyle.FormSheet,PreferredContentSize=new CGSize(440,300)};
                    PresentViewController(panel,false,null);
                });
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--wedding-preview"))
                NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(450),_=>
                {
                    var panel=new DesktopWedding(new RechargedWorldState(actor.Id),new WeddingPrompt(WeddingStep.Options,120,"Preview"),DialogCatalog.Load(root))
                        {ModalPresentationStyle=UIModalPresentationStyle.FormSheet,PreferredContentSize=new CGSize(410,410)};
                    PresentViewController(panel,false,null);
                });
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--inn-preview"))
                NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(450),_=>
                {
                    var panel=new DesktopInn(new RechargedWorldState(actor.Id),new WorldInn(7,1,21,["First question?","Second question?","Third question?"]),DialogCatalog.Load(root))
                        {ModalPresentationStyle=UIModalPresentationStyle.FormSheet,PreferredContentSize=new CGSize(400,260)};
                    PresentViewController(panel,false,null);
                });
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--barber-preview"))
                NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(450),_=>
                {
                    var panel=new DesktopBarber(new RechargedWorldState(actor.Id),new BarberOffer(1,32,140,0),artwork,actor)
                        {ModalPresentationStyle=UIModalPresentationStyle.FormSheet,PreferredContentSize=DesktopBarber.PanelSize};
                    PresentViewController(panel,false,null);
                });
#endif
            var sceneEffectPreview=NSProcessInfo.ProcessInfo.Arguments.Contains("--scene-effect-preview");
            var effectId=NSProcessInfo.ProcessInfo.Arguments.Contains("--scene-effect-falling")?21:NSProcessInfo.ProcessInfo.Arguments.Contains("--scene-effect-lighten")?53:3;
            var effectAge=NSProcessInfo.ProcessInfo.Arguments.Contains("--scene-effect-later")?400:0;
            CutscenePresentation? combatInterruptedScene=null;
            var combatInterruptedPreview=NSProcessInfo.ProcessInfo.Arguments.Contains("--cutscene-combat-preview");
            var combatInterruptionShown=false;
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--cutscene-preview"))
            {
                map=WorldMapCache.LoadBundled(root,1203);
                actor=actor with {X=8,Y=2};
                var playback=new WorldCutscene(WorldCutsceneScript.Parse(17,File.ReadAllBytes(Path.Combine(root,"data","scene","sce017.ess"))),artwork.Npcs.SceneDefinition,false,0);
                for(long time=0;time<180000 && playback.Playing;time+=100)
                {
                    playback.Advance(time,[],actor);
                    if(playback.Snapshot().Caption.Contains("Thanks all") && !NSProcessInfo.ProcessInfo.Arguments.Contains("--cutscene-complete-preview"))break;
                }
                previewScene=playback.Snapshot();
                if(previewScene.Speech is {} scriptedSpeech)
                    previewScene=previewScene with {Speech=scriptedSpeech with {StartedMilliseconds=Environment.TickCount64}};
                if(combatInterruptedPreview)
                {
                    combatInterruptedScene=previewScene;previewScene=null;
                    actor=actor with {Hp=75,HealthPercent=75,Hits=[new CombatHit(25,Environment.TickCount64,false)]};
                }
            }
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--scene-item-preview"))
            {
                var item=Enumerable.Range(1,artwork.Items.Count).First(id=>artwork.Items.Find(id)?.Name=="Old Choppy");
                var playback=new WorldCutscene(new(1,[new(25,item,actor.X+1,actor.Y),new(22,1,actor.X,actor.Y),new(91,Text:"A cutscene item appears."),new(1,10)]),_=>null,false,0);
                playback.Advance(0,[],actor);previewScene=playback.Snapshot();sceneItemSounds=playback.TakeClientSounds();
            }
            if(sceneEffectPreview || worldEffectPreview)
            {
                var playback=new WorldCutscene(new(1,[new(20,effectId,actor.X,actor.Y),new(22,1,actor.X,actor.Y),new(91,Text:"An original scene effect appears."),new(1,10)]),_=>null,false,Environment.TickCount64,id=>artwork.Effects.Find(id)?.Sound);
                playback.Advance(Environment.TickCount64,[],actor);previewScene=playback.Snapshot();sceneEffectSounds=playback.TakeEffectSounds();
                if(worldEffectPreview){previewWorldEffects=previewScene.Effects;previewScene=null;}
            }
            var questMarkerPreview=NSProcessInfo.ProcessInfo.Arguments.Contains("--quest-marker-preview");
            var markerStage=0;
            var markerDefinition=artwork.Npcs.SceneDefinition(26)??0;
            var markerResolver=new QuestMarkerResolver(ClientAssets.For(root).Store.Quests,artwork.Npcs);
            var sleepingNpcPreview=NSProcessInfo.ProcessInfo.Arguments.Contains("--sleeping-npc-preview");
            var idleNpcPreview=NSProcessInfo.ProcessInfo.Arguments.Contains("--idle-npc-preview");
            var idlePhase=0;var sleepDirection=0;var sleepFrame=0;
            var overviewPreview=NSProcessInfo.ProcessInfo.Arguments.Contains("--map-overview-preview");
            var questNpcSpeechPreview=NSProcessInfo.ProcessInfo.Arguments.Contains("--quest-npc-speech-preview");
            var npcSpeechPreview=questNpcSpeechPreview || NSProcessInfo.ProcessInfo.Arguments.Contains("--npc-speech-preview");
            var speechPreview=npcSpeechPreview || NSProcessInfo.ProcessInfo.Arguments.Contains("--speech-preview");
            var inspectionPreview=overviewPreview && NSProcessInfo.ProcessInfo.Arguments.Contains("--map-inspection-preview");
            if(overviewPreview)
            {
                map=map with {Resources=[new(200,actor.X+2,actor.Y,3),new(201,actor.X,actor.Y+2,5)],
                    TileTypes=new Dictionary<(int,int),int>(map.TileTypes){[(actor.X+1,actor.Y+1)]=60}};
                if(inspectionPreview)map=map with {Portals=map.Portals.Prepend(new MapPortal(actor.X+3,actor.Y,0,DestinationMapId:38)).ToArray()};
            }
#if DEBUG
            var lockerPreview=NSProcessInfo.ProcessInfo.Arguments.Contains("--locker-preview");
            var chestPreview=NSProcessInfo.ProcessInfo.Arguments.Contains("--chest-preview");
            if(lockerPreview){map=WorldMapCache.LoadBundled(root,21);actor=actor with {X=7,Y=8,Direction=2};}
#endif
            WorldNpc? talkingPreviewNpc=null;
            WorldExperience? previewExperience=null;
            Action? refreshLocker=null;
            var transferPreview=false;
#if DEBUG
            transferPreview=NSProcessInfo.ProcessInfo.Arguments.Contains("--transfers-preview");
#endif
            var guildHoverPreview=NSProcessInfo.ProcessInfo.Arguments.Contains("--guild-hover-preview");
            var playerPreview=guildHoverPreview || medikitPreview || NSProcessInfo.ProcessInfo.Arguments.Contains("--party-controls-preview") || NSProcessInfo.ProcessInfo.Arguments.Contains("--online-players-preview") || speechPreview || transferPreview || overviewPreview || NSProcessInfo.ProcessInfo.Arguments.Contains("--player-options-preview") || NSProcessInfo.ProcessInfo.Arguments.Contains("--remote-paperdoll-preview");
            var showVisitor=!medikitPreview || medikitHasTarget;
            var visitor=actor with {Id=2,Name="Visitor",X=actor.X+1,Gender=1,Hp=medikitPreview?40:actor.Hp};
            if(guildHoverPreview)visitor=visitor with {GuildTag="SEA",GuildName="Seafarers"};
            void ResetSpeechPreview()
            {
                var ownSpeech=new WorldSpeech("Hello Aeven! This is local chat.",Environment.TickCount64);
                var visitorSpeech=new WorldSpeech("Can you see this message while I walk? It follows the character.",Environment.TickCount64);
                actor=actor with {Speech=ownSpeech};
                if(NSProcessInfo.ProcessInfo.Arguments.Contains("--skill-chant-preview"))
                {
                    var catalog=ClientAssets.For(root).Store.Skills;var id=Enumerable.Range(1,catalog.Count).First(id=>catalog.Find(id)?.Chant is {Length:>0});
                    var state=new RechargedWorldState(actor.Id){SkillChant=id=>catalog.Find(id)?.Chant,SkillChantPreparation=id=>catalog.Find(id)?.Preparation};
                    var numeric=Enumerable.Repeat((byte)1,52).ToArray();EoWire.Number(actor.Id,2).CopyTo(numeric,0);EoWire.Number(actor.Hp,3).CopyTo(numeric,18);EoWire.Number(actor.MaxHp,3).CopyTo(numeric,21);
                    state.Apply([13,224,.."Preview"u8.ToArray(),255,..numeric,255]);state.Apply([1,59,..EoWire.Number(actor.Id,2),..EoWire.Number(id,2)]);
                    actor=actor with {Speech=state.Player!.Speech};
                }
                if(npcSpeechPreview)
                {
                    var definition=Enumerable.Range(1,artwork.Npcs.Count).First(id=>artwork.Npcs.Name(id)=="Creative Caroline");
                    var state=new RechargedWorldState(actor.Id){QuestNpcName=artwork.Npcs.Name};
                    if(questNpcSpeechPreview)
                    {
                        var numeric=Enumerable.Repeat((byte)1,52).ToArray();EoWire.Number(actor.Id,2).CopyTo(numeric,0);EoWire.Number(actor.Hp,3).CopyTo(numeric,18);
                        state.Apply([13,224,.."Preview"u8.ToArray(),255,..numeric,255]);
                    }
                    state.Apply([13,220,..EoWire.Number(actor.Id,2),..EoWire.Number(definition,2),..EoWire.Number(actor.X-2,1),..EoWire.Number(actor.Y-2,1),1,255]);
                    const string text="Welcome to Aeven!";
                    if(questNpcSpeechPreview)state.Apply([53,57,..EoWire.Number(actor.Id,2),255,.."Welcome %NAME%!"u8.ToArray()]);
                    else state.Apply([7,220,..EoWire.Number(actor.Id,2),2,..EoWire.Number(text.Length,1),..System.Text.Encoding.ASCII.GetBytes(text)]);
                    talkingPreviewNpc=state.Npcs.Single();
                }
                visitor=visitor with {X=actor.X-2,Y=actor.Y-1,Speech=visitorSpeech};
                NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(ownSpeech.DurationMilliseconds+50),_=>
                {if(hud is not null && sceneActive && ReferenceEquals(actor.Speech,ownSpeech))DrawPreview();});
                NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(visitorSpeech.DurationMilliseconds+50),_=>
                {if(hud is not null && sceneActive && ReferenceEquals(visitor.Speech,visitorSpeech))DrawPreview();});
            }
            var previewPicking=new WorldPicking();
            var transferGround=new List<WorldGroundItem>();
            Action? refreshTransfers=null;
            WorldCamera? previewCamera=null;
            var shootingPreview=NSProcessInfo.ProcessInfo.Arguments.Contains("--shooting-preview");
            var shootingNames=new[]{"Aeven Small Bow","Bb Gun","Lasergun","Violin"};var shootingIndex=0;
            if(speechPreview)ResetSpeechPreview();
            void SetShootingPreview()
            {
                var weapon=Enumerable.Range(1,artwork.Items.Count).Single(id=>artwork.Items.Find(id)?.Name==shootingNames[shootingIndex]);
                actor=actor with {Equipment=new[]{0,0,0,weapon,0,0,0,0,0}};
            }
            if(shootingPreview)SetShootingPreview();
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--bow-readiness-preview"))
            {
                var bow=Enumerable.Range(1,artwork.Items.Count).First(id=>artwork.Items.Find(id) is {Type:10,Subtype:1});
                actor=actor with {Equipment=new[]{0,0,0,bow,0}};
            }
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--attack-preview") || NSProcessInfo.ProcessInfo.Arguments.Contains("--lasergun-preview"))
            {
                var weaponName=NSProcessInfo.ProcessInfo.Arguments.Contains("--lasergun-preview")?"Lasergun":NSProcessInfo.ProcessInfo.Arguments.Contains("--choppy-preview")?"Old Choppy":"Small Sword";
                var weapon=Enumerable.Range(1,artwork.Items.Count).FirstOrDefault(id=>artwork.Items.Find(id)?.Name==weaponName);
                var equipment=new int[9];equipment[3]=weapon;
                actor=actor with {Equipment=equipment,AttackStartedMilliseconds=NSProcessInfo.ProcessInfo.Arguments.Contains("--attack-preview")?Environment.TickCount64-220:null};
            }
            void DrawPreview()
            {
                if(sceneEffectPreview && previewScene is not null)previewScene=previewScene with {Effects=previewScene.Effects.Select(e=>e with {StartedMilliseconds=Environment.TickCount64-effectAge}).ToArray()};
                if(worldEffectPreview)previewWorldEffects=previewWorldEffects.Select(e=>e with {StartedMilliseconds=Environment.TickCount64-effectAge}).ToArray();
                if(hud==null || hud.World.Bounds.Width<1)return;
                if(NSProcessInfo.ProcessInfo.Arguments.Contains("--attack-preview"))actor=actor with {AttackStartedMilliseconds=Environment.TickCount64-220};
                if(shootingPreview)actor=actor with {AttackStartedMilliseconds=Environment.TickCount64};
                var size=hud.RenderSize;
                WorldNpc[] previewNpcs = [];
                if(NSProcessInfo.ProcessInfo.Arguments.Contains("--npc-anchor-preview"))
                {
                    var rat=Enumerable.Range(1,artwork.Npcs.Count).First(id=>artwork.Npcs.Name(id)?.Contains("Rat",StringComparison.OrdinalIgnoreCase)==true);
                    var pirate=Enumerable.Range(1,artwork.Npcs.Count).First(id=>artwork.Npcs.Name(id)?.Contains("Pirate",StringComparison.OrdinalIgnoreCase)==true);
                    previewNpcs=NSProcessInfo.ProcessInfo.Arguments.Contains("--sky-fox-anchor-preview")
                        ?[new(19,187,actor.X+1,actor.Y,3)]
                        :[new(17,rat,actor.X-1,actor.Y,0),new(18,pirate,actor.X+1,actor.Y,0)];
                }

                if(overviewPreview)
                {
                    var creature=Enumerable.Range(1,artwork.Npcs.Count).First(id=>artwork.Npcs.Name(id)=="Goat");
                    var npc=Enumerable.Range(1,artwork.Npcs.Count).First(id=>artwork.Npcs.Name(id)=="Creative Caroline");
                    previewNpcs=[new(1,creature,actor.X-1,actor.Y,0),new(2,npc,actor.X,actor.Y-1,0)];
                    if(inspectionPreview)previewNpcs[1]=previewNpcs[1] with {X=actor.X-1,Y=actor.Y};
                }
                if(npcSpeechPreview && talkingPreviewNpc is {} talking)previewNpcs=[talking];
                IReadOnlySet<int>? questDefinitions=null;
                if(questMarkerPreview)
                {
                    previewNpcs=[new(1,markerDefinition,actor.X,actor.Y-1,0)];
                    var repository=new WorldQuestRepository(markerStage==1?new Dictionary<int,int>{{26,0}}:new Dictionary<int,int>(),markerStage==2?new[]{26}:Array.Empty<int>());
                    var limits=new RechargedWorldState(1);
                    if(markerStage==3)limits.Apply([46,57,..EoWire.Number(1,1),..EoWire.Number(26,2)]);
                    if(hud.ShowQuestMarkers)questDefinitions=markerResolver.AvailableDefinitions(repository,20,limits.UnavailableQuestOffers);
                }
                if(sleepingNpcPreview)
                {
                    var bear=Enumerable.Range(1,artwork.Npcs.Count).First(id=>artwork.Npcs.HasSleepingPose(id) && artwork.Npcs.Graphic(id)>0 && artwork.Archive(24).HasVisibleBitmap(NpcStatusArtwork.SleepingBodyGraphic(artwork.Npcs.Graphic(id),0)) && artwork.Archive(24).HasVisibleBitmap(NpcStatusArtwork.SleepingBodyGraphic(artwork.Npcs.Graphic(id),2)));
                    previewNpcs=[new(1,bear,actor.X,actor.Y-1,sleepDirection){StatusMode=4,StatusStartedMilliseconds=Environment.TickCount64-sleepFrame*300-30}];
                }
                if(idleNpcPreview)
                {
                    var definition=Enumerable.Range(1,artwork.Npcs.Count).First(id=>artwork.Npcs.IdleStyle(id)==1 && artwork.Archive(24).HasVisibleBitmap((artwork.Npcs.Graphic(id)-1)*40+2) && artwork.Archive(24).HasVisibleBitmap((artwork.Npcs.Graphic(id)-1)*40+4));
                    previewNpcs=[new(1,definition,actor.X,actor.Y-1,idlePhase>=2?2:0){AnimationStartedMilliseconds=Environment.TickCount64-(idlePhase is 1 or 2?250:0)}];
                }
                if(occasionalIdlePreview)
                {
                    var style=2+idlePhase/4;var phase=idlePhase%4;
                    var definition=Enumerable.Range(1,artwork.Npcs.Count).Where(id=>
                    {
                        var graphic=(artwork.Npcs.Graphic(id)-1)*40+1;
                        return artwork.Npcs.IdleStyle(id)==style && artwork.Archive(24).HasVisibleBitmap(graphic+1) && artwork.Archive(24).HasVisibleBitmap(graphic+3)
                            && !artwork.Archive(24).Bitmap(graphic).Rgba.SequenceEqual(artwork.Archive(24).Bitmap(graphic+1).Rgba)
                            && !artwork.Archive(24).Bitmap(graphic+2).Rgba.SequenceEqual(artwork.Archive(24).Bitmap(graphic+3).Rgba);
                    }).OrderBy(id=>Math.Abs(artwork.Archive(24).Bitmap((artwork.Npcs.Graphic(id)-1)*40+2).Height-60)).First();
                    previewNpcs=[new(1,definition,actor.X-1,actor.Y+1,phase>=2?2:0)];
                    var clock=Environment.TickCount64/100*100;
                    artwork.NpcIdle.Update(map,[],artwork.Npcs.IdleStyle,clock-200);
                    artwork.NpcIdle.Update(map,previewNpcs,artwork.Npcs.IdleStyle,phase is 1 or 2?clock-200:clock);
                    if(phase is 1 or 2)artwork.NpcIdle.Update(map,previewNpcs,artwork.Npcs.IdleStyle,clock);
                }
                WorldGroundItem[] previewItems = [];
                if(NSProcessInfo.ProcessInfo.Arguments.Contains("--combat-preview"))
                {
                    var definition=Enumerable.Range(1,artwork.Npcs.Count).First(id=>artwork.Npcs.Name(id)=="Goat");
                    previewNpcs=[new WorldNpc(1,definition,actor.X+1,actor.Y,0)
                        {HealthPercent=56,AttackStartedMilliseconds=Environment.TickCount64-80,Hits=[new CombatHit(123,Environment.TickCount64,false)]}];
                    actor=actor with {Hp=75,HealthPercent=75,Hits=[new CombatHit(25,Environment.TickCount64,false)]};
                    previewItems=[new WorldGroundItem(1,1,10,actor.X,actor.Y+1)];
                }
                if(NSProcessInfo.ProcessInfo.Arguments.Contains("--currency-preview"))
                    previewItems=new[]{1,2,100,10000,100000}.Select((amount,index)=>new WorldGroundItem(index+1,1,amount,actor.X+index-2,actor.Y+2)).ToArray();
                if(transferPreview)previewItems=transferGround.ToArray();
                var mapView=hud.MapRenderView;
                var mapScale=hud.RenderScale;
                var center=mapView is {} overview && !hud.MapFollowsPlayer?(overview.Camera.X,overview.Camera.Y):hud.InspectionCenter ?? ((double)actor.X,(double)actor.Y);
                previewCamera=new WorldCamera(center.Item1,center.Item2,size.Width,size.Height);
                WorldActor[] previewActors=playerPreview && showVisitor && !npcSpeechPreview?[actor,visitor]:[actor];
                var speechPlacements=speechPreview?new List<WorldSpeechPlacement>():null;
                WorldPlayerEffect[] attachedEffects=consumedPotionEffects;
                if(playerEffectPreview)
                {
                    var definition=artwork.Effects.Find(3)!;
                    var age=playerEffectPhase==3?definition.DurationMilliseconds+100:playerEffectPhase==1?200:0;
                    attachedEffects=[new(actor.Id,3,Environment.TickCount64-age,definition.DurationMilliseconds)];
                    if(playerEffectPhase==1)attachedEffects=[..attachedEffects,new(actor.Id,21,Environment.TickCount64,artwork.Effects.Find(21)!.DurationMilliseconds)];
                }
                WorldNpcEffect[] npcAttachedEffects=[];
                if(npcEffectPreview)
                {
                    var definition=Enumerable.Range(1,artwork.Npcs.Count).First(id=>artwork.Npcs.Name(id)=="Goat");
                    var npc=new WorldNpc(0,definition,actor.X-1+(npcEffectPhase==2?1:0),actor.Y+1,npcEffectPhase==2?2:0);
                    previewNpcs=[npc];
                    var effect=artwork.Effects.Find(3)!;
                    var age=npcEffectPhase==3?effect.DurationMilliseconds+100:npcEffectPhase==1?200:0;
                    npcAttachedEffects=[new(npc.Id,definition,3,Environment.TickCount64-age,effect.DurationMilliseconds)];
                    if(npcEffectPhase==1)npcAttachedEffects=[..npcAttachedEffects,new(npc.Id,definition,21,Environment.TickCount64,artwork.Effects.Find(21)!.DurationMilliseconds)];
                }
                var raster=WorldRenderer.Render(map,root,previewActors,previewCamera,artwork,previewNpcs,groundItems:previewItems,picking:previewPicking,cutscene:previewScene,scale:mapScale,speechPlacements:speechPlacements,effects:previewWorldEffects,playerEffects:attachedEffects,npcEffects:npcAttachedEffects,questNpcDefinitions:questDefinitions,groundDevices:previewDevices);
                var old=hud.World.Image;hud.World.Image=NativeWorldImage.Create(raster);old?.Dispose();
                if(speechPlacements is not null)hud.UpdateWorldSpeech(speechPlacements);
                hud.PresentCamera(previewCamera,map,mapScale,previewActors.Length,previewNpcs.Count(n=>n.DiedMilliseconds is null));
                hud.UpdateExperience(previewExperience??new WorldExperience(0,700000,0));
                hud.Update(actor,!NSProcessInfo.ProcessInfo.Arguments.Contains("--map-loading-preview"),!NSProcessInfo.ProcessInfo.Arguments.Contains("--map-loading-preview"));hud.UpdatePlayers(previewActors);
                hud.UpdateOverview(map,previewNpcs,overviewPreview?new Dictionary<int,int>{{200,0},{201,10}}:null);
                hud.SetMapLoading(NSProcessInfo.ProcessInfo.Arguments.Contains("--map-loading-preview"));
                hud.SetDestination((actor.X+1,actor.Y),previewCamera);
                refreshTransfers?.Invoke();refreshLocker?.Invoke();
                if(dialogueWaitPreview)hud.UpdateDialogue(null,dialogueCompletedPreview?"Completed: Training":"Waiting for dialogue…");
                if(previewScene is not null){hud.UpdateCutscene(previewScene,null,artwork.Npcs);hud.Update(actor,!previewScene.Playing,!previewScene.Playing);}
                if(combatInterruptedScene is not null && !combatInterruptionShown)
                {
                    hud.UpdateCutscene(combatInterruptedScene,null,artwork.Npcs);
                    hud.UpdateCutscene(null,null,artwork.Npcs);
                    hud.Update(actor,true,true);combatInterruptionShown=true;
                }
                if(speechPreview)hud.World.AccessibilityValue+=$" · speech {previewActors.Count(a=>a.Speech?.Active(Environment.TickCount64)==true)} · balloon builds {hud.WorldSpeechRasterBuilds}"+(npcSpeechPreview?$" · players {speechPlacements!.Count(p=>!p.IsNpc)} · NPCs {speechPlacements!.Count(p=>p.IsNpc)}":"");
                if(NSProcessInfo.ProcessInfo.Arguments.Contains("--scene-item-preview"))hud.World.AccessibilityValue+=$" · scene items {previewScene?.Items.Length??0} · ground items {previewItems.Length} · scene audio {sceneSounds?.Started??0}";
                if(worldEffectPreview)hud.World.AccessibilityValue+=$" · world effect {effectId} · age {effectAge} · scene audio {sceneSounds?.Started??0}";
                if(sceneEffectPreview)hud.World.AccessibilityValue+=$" · scene effect {effectId} · age {effectAge} · scene audio {sceneSounds?.Started??0}";
                if(shootingPreview)hud.World.AccessibilityValue+=$" · shooting pose · {shootingNames[shootingIndex]}";
                if(questMarkerPreview)hud.World.AccessibilityValue+=$" · quest marker {(questDefinitions?.Contains(markerDefinition)==true?"available":"hidden")} · stage {markerStage}";
                if(sleepingNpcPreview)hud.World.AccessibilityValue+=$" · sleeping NPC · direction {sleepDirection} · indicator {sleepFrame}";
                if(idleNpcPreview)hud.World.AccessibilityValue+=$" · idle NPC · phase {idlePhase}";
                if(occasionalIdlePreview)hud.World.AccessibilityValue+=$" · occasional idle · style {2+idlePhase/4} · phase {idlePhase%4}";
                if(npcEffectPreview)hud.World.AccessibilityValue+=$" · NPC effects · phase {npcEffectPhase} · hp {actor.Hp}";
                if(playerEffectPreview)hud.World.AccessibilityValue+=$" · player effects · phase {playerEffectPhase} · hp {actor.Hp}";
                if(pacyDevicePreview)
                {
                    var hits=new List<(int X,int Y)>();
                    for(var y=0;y<previewPicking.Height;y++)for(var x=0;x<previewPicking.Width;x++)
                        if(previewPicking.ObjectAt(x,y)==(17,37))hits.Add((x,y));
                    if(hits.Count>0)
                    {
                        var hit=hits[hits.Count/2];
                        hud.World.AccessibilityValue+=FormattableString.Invariant($" · Device hit {(hit.X+.5)/previewPicking.Width:F5},{(hit.Y+.5)/previewPicking.Height:F5}");
                    }
                }
            }
#if DEBUG
            var ghostNoticeShown=false;
#endif
            hud = new GameHudView(root,direction=>
            {
                var (dx,dy)=direction switch {0=>(0,1),1=>(-1,0),2=>(0,-1),_=>(1,0)};
                if(map.CanWalk(actor.X+dx,actor.Y+dy)) actor=actor with {X=actor.X+dx,Y=actor.Y+dy,Direction=direction};
                DrawPreview();
#if DEBUG
                if(!ghostNoticeShown && NSProcessInfo.ProcessInfo.Arguments.Contains("--ghosting-notice-preview"))
                {ghostNoticeShown=true;hud?.ShowGhostingPromptPreview();}
#endif
            },()=>
            {
#if DEBUG
                if(NSProcessInfo.ProcessInfo.Arguments.Contains("--lifecycle-preview")){CancelConnection();return;}
#endif
                sceneSounds?.Dispose();sceneSounds=null;hud?.RemoveFromSuperview();hud?.Dispose();hud=null;ClientAssets.Release(root);
            })
            { Frame=View!.Bounds,AutoresizingMask=UIViewAutoresizing.FlexibleWidth|UIViewAutoresizing.FlexibleHeight };
#if DEBUG
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--verify-map-marker-refresh"))hud.MapOpened+=hud.VerifyMapMarkerRefresh;
#endif
            hud.SitRequested+=async sitting=>
            {
                hud.UpdateActionState(false,true,sitting?"Sitting down…":"Standing up…",false,null);
                await Task.Delay(500);
                actor=actor with {Sitting=sitting};DrawPreview();hud.UpdateActionState(true,false,null,false,null);
            };
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--tile-skill-preview"))hud.WorldTapped+=(x,y)=>
            {if(previewCamera is {} camera){var tile=new WorldView(camera,hud.RenderScale).TileAt(x*camera.Width,y*camera.Height);hud.TryChooseSkillTile((int)Math.Floor(tile.X+.5),(int)Math.Floor(tile.Y+.5));}};
            hud.FaceRequested+=direction=>{actor=actor with {Direction=direction};DrawPreview();};
            if(pacyDevicePreview)
            {
                var inspectionRevision=0;
                hud.WorldTapped+=(x,y)=>
                {
                    if(previewCamera is {} camera && previewPicking.ObjectAt(x*camera.Width,y*camera.Height)==(17,37))
                        hud.UpdateQuestObjectInteraction(++inspectionRevision,(17,37));
                };
            }
            hud.ViewportChanged+=DrawPreview;
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--bow-readiness-preview"))hud.AttackRequested+=()=>hud.UpdateWorldMessage(WorldAttackRules.Restriction(actor,artwork.Items),true);
            if(shootingPreview)hud.AttackRequested+=()=>{shootingIndex=(shootingIndex+1)%shootingNames.Length;SetShootingPreview();DrawPreview();};
            if(speechPreview)hud.AttackRequested+=()=>{ResetSpeechPreview();DrawPreview();};
            if(overviewPreview)hud.AttackRequested+=()=>{showVisitor=!showVisitor;DrawPreview();};
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--quest-journal-preview"))
            {
                var previewJournal=new WorldQuestJournal(new[]{new WorldQuestEntry(85,3,"Talk to Billy Broke.",0,0,0,0,0),new WorldQuestEntry(46,1,"Collect lumber for the carpenter.",1,8,10,0,0)});
                if(NSProcessInfo.ProcessInfo.Arguments.Contains("--quest-text-preview"))
                {
                    var target=Enumerable.Range(1,artwork.Npcs.Count).First(artwork.Npcs.IsCreature);
                    previewJournal=new([previewJournal.Entries[0],new(46,1,"%NAME%, defeat %RKILL_VALNAME% as a %CLASS%.",1,8,10,target,10)]);
                    hud.UpdateQuestClass(ClientAssets.For(root).Store.Classes.Find(4));
                }
                hud.UpdateJournal(previewJournal,null);
#if DEBUG
                ConfigureQuestHistoryPreview(hud);
#endif
                hud.QuestAbandonRequested+=async (id,_)=>
                {
                    hud?.UpdateJournal(previewJournal,"Abandoning quest…",id);
                    await Task.Delay(1200);
                    previewJournal=new(previewJournal.Entries.Where(q=>q.QuestId!=id).ToArray());
                    hud?.UpdateJournal(previewJournal,"Quest abandoned.");
                };
                hud.ShowQuests();hud.UpdateExperience(new WorldExperience(0,12500,0));
            }
#if DEBUG && MACCATALYST
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--desktop-hotkeys-preview"))
                NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(400),_=>hud.VerifyDesktopHotkeys());
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--quest-offers-preview"))
            {
                hud.ShowQuests();
                NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(400),_=>hud.VerifyDesktopQuestOffers());
            }
#endif
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--quest-warning-preview"))
            {
                var warning=new RechargedWorldState(1);
                warning.Apply([36,3,.."This quest requires a lower level."u8.ToArray()]);
                hud.UpdateDialogue(null,null);hud.UpdateServerNotice(warning);
            }
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--server-information-preview"))
            {
                var information=new RechargedWorldState(actor.Id);
                var content=string.Join("\n\n",Enumerable.Range(1,12).Select(i=>$"Information {i}: explore the passage and return when ready."));
                information.Apply([35,3,..System.Text.Encoding.Latin1.GetBytes("A curious passage"),255,..System.Text.Encoding.Latin1.GetBytes(content),255]);
                hud.UpdateServerInformation(information.ServerInformation,true);
            }
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--quest-dialogue-preview"))
            {
                var portraitNpc=Enumerable.Range(1,artwork.Npcs.Count).First(id=>artwork.Npcs.Name(id)=="Creative Caroline");
                var dialog=new WorldQuestDialog(portraitNpc,85,2,123,9,[new(85,""),new(8,"A second quest")],
                    [NSProcessInfo.ProcessInfo.Arguments.Contains("--long-dialogue-preview")?string.Join("\n\n",Enumerable.Repeat("I lost my favorite episode of Gnoll Chronicles! Can you help me find it?",8)):"I lost my favorite episode of Gnoll Chronicles! Can you help me find it?"],
                    [new(1,"I will help you find it."),new(2,"Sorry, I am too busy.")]);
                if(NSProcessInfo.ProcessInfo.Arguments.Contains("--name-dialogue-preview"))dialog=dialog with {Pages=["Hello %NAME%, can you help me?"]};
                dialog=dialog.ForCharacter(actor.Name);
                if(NSProcessInfo.ProcessInfo.Arguments.Contains("--quest-requirements-preview"))
                {
                    var required=Enumerable.Range(1,artwork.Items.Count).First(id=>artwork.Items.Find(id)?.Name=="Apple");
                    dialog=(dialog with {Pages=["Preview, please bring %RITEM_VALNAME%. I need %RITEM_VAL% %RITEM_NAME% for this errand."],Choices=[new(1,"Here are %RITEM_VALNAME%."),new(2,"I will come back later.")]})
                        .ForRequirements(new(85,3,"Collect apples",3,0,3,required,3),id=>artwork.Items.Find(id)?.Name,artwork.Npcs.Name);
                }
                hud.UpdateDialogue(dialog,null);
                hud.QuestReplyRequested+=_=>hud.UpdateDialogue(null,"Waiting for reply…");
            }
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--transport-preview"))
            {
                var transport=new WorldTransport(35,0,"Sea Liner",[
                    new("Shadow Island",[1,747,1,0,0,0,0,0]),
                    new("A paid destination",[2,748,1,0,0,0,0,1])]){SessionId=123,Payment=new(747,"Boat Ticket")};
                hud.UpdateTransport(transport,null,false);
                var sent=0;
                hud.TravelRequested+=(offer,index)=>
                {
                    if(!ReferenceEquals(offer,transport) || index!=0)throw new InvalidOperationException("Unexpected synthetic destination.");
                    sent++;hud.UpdateTransport(null,"Boarding…",true);
                };
#if MACCATALYST && DEBUG
                if(NSProcessInfo.ProcessInfo.Arguments.Contains("--transport-desktop-proof"))
                {
                    NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(350),_=>hud.PreviewDesktopTransport());
                    NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(900),_=>
                    {
                        if(sent!=0 || hud.Window?.RootViewController?.PresentedViewController is not DesktopConfirmation review)
                            throw new InvalidOperationException("Boarding must wait for a visible confirmation.");
                        hud.CaptureDesktopPreview("eo-transport-review-offline");
                        review.Close(true);
                        if(sent!=1)throw new InvalidOperationException("Expected one confirmed synthetic boarding.");
                        Console.WriteLine("PASS: desktop destination banner and one explicitly confirmed boarding.");
                    });
                }
#endif
            }
#if MACCATALYST && DEBUG
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--memo-preview"))
                BeginInvokeOnMainThread(hud.PreviewDesktopMemo);
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--shop-selection-benchmark"))
                BeginInvokeOnMainThread(hud.MeasureDesktopMerchantSelection);
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--exchange-benchmark"))
                BeginInvokeOnMainThread(hud.MeasureDesktopExchange);
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--desktop-experience-proof"))
                BeginInvokeOnMainThread(hud.VerifyDesktopExperienceDisplay);
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--desktop-status-proof"))
                BeginInvokeOnMainThread(hud.VerifyDesktopStatusWidget);
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--desktop-chat-preferences-proof"))
                BeginInvokeOnMainThread(hud.VerifyDesktopChatPreferences);
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--desktop-npc-ghost-proof"))
                BeginInvokeOnMainThread(hud.VerifyDesktopNpcGhostOption);
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--desktop-drop-notice-proof"))
                BeginInvokeOnMainThread(hud.VerifyDesktopDropNoticeOption);
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--closed-chat-benchmark"))
                BeginInvokeOnMainThread(hud.MeasureDesktopClosedChat);
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--desktop-chat-transcript-proof"))
                BeginInvokeOnMainThread(DesktopChatTranscript.VerifyOffline);
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--desktop-system-log-proof"))
                BeginInvokeOnMainThread(hud.VerifyDesktopSystemLog);
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--desktop-tile-cursor-proof"))
                BeginInvokeOnMainThread(hud.VerifyDesktopGridCursor);
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--desktop-bag-tip-proof"))
                BeginInvokeOnMainThread(hud.VerifyDesktopBagTip);
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--desktop-bag-layout-proof"))
                BeginInvokeOnMainThread(hud.VerifyDesktopBagLayout);
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--inventory-stats-benchmark"))
                BeginInvokeOnMainThread(hud.MeasureInventoryStats);
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--bag-quantity-benchmark"))
                BeginInvokeOnMainThread(hud.MeasureDesktopBagQuantity);
#endif
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--shop-preview"))
            {
                var generalSale=NSProcessInfo.ProcessInfo.Arguments.Contains("--shop-general-sale-preview");
                var shopItem=generalSale?764:NSProcessInfo.ProcessInfo.Arguments.Contains("--shop-stats-preview")
                    ?Enumerable.Range(1,artwork.Items.Count).First(id=>artwork.Items.Find(id)?.Name=="Old Choppy"):1031;
                var shop=new WorldShop(12,0,"Aeven Potion Shop",generalSale?[]:[new(shopItem,1100,200,4)],[]);
                var gold=ItemDescriptor.Parse([2,254,1,1,1,1,1,1,1,1]);
                var sample=ItemDescriptor.Parse([..EoWire.Number(shopItem,2),1,1,1,1,1,1,1,1]);
                var empty=NSProcessInfo.ProcessInfo.Arguments.Contains("--shop-empty-preview");
                if(empty)shop=shop with {Items=[..shop.Items,new(2,50,10,20)]};
                var shopBag=new WorldInventory(12,70,empty?[new(1,1500){Descriptor=gold}]:[new(1,1500){Descriptor=gold},new(shopItem,4){Descriptor=sample}]);
                hud.UpdateInventory(shopBag);
                hud.UpdateShop(shop,shopBag,null,false);
                if(NSProcessInfo.ProcessInfo.Arguments.Contains("--shop-buy-preview"))hud.PreviewShopPage(false);
                if(NSProcessInfo.ProcessInfo.Arguments.Contains("--shop-sell-preview"))hud.PreviewShopPage(true);
#if MACCATALYST && DEBUG
                if(NSProcessInfo.ProcessInfo.Arguments.Contains("--shop-desktop-proof"))
                    BeginInvokeOnMainThread(()=>
                    {
                        hud.CaptureDesktopPreview("eo-shop-offline");
                        hud.PreviewShopPage(true);
                        hud.CaptureDesktopPreview("eo-shop-sale-offline");
                        hud.VerifyDesktopShopEscape();
                        Console.WriteLine("PASS: merchant Escape backs out of the sale and closes the menu.");
                    });
#endif
            }
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--craft-preview"))
            {
                int Id(string name)=>Enumerable.Range(1,artwork.Items.Count).First(id=>artwork.Items.Find(id)?.Name==name);
                InventoryEntry Entry(int id,int amount)=>new(id,amount){Descriptor=ItemDescriptor.Parse([..EoWire.Number(id,2),1,1,1,1,1,1,1,1])};
                var sampler=Id("Energy Sampler");var grimite=Id("Grimite");var link=Id("Data Link");
                var inventory=new List<InventoryEntry>{Entry(1,1500),Entry(sampler,1)};
                var missing=NSProcessInfo.ProcessInfo.Arguments.Contains("--craft-missing-preview");
#if MACCATALYST && DEBUG
                var genderWarning=NSProcessInfo.ProcessInfo.Arguments.Contains("--craft-gender-preview");
                if(genderWarning)
                {
                    link=Enumerable.Range(1,artwork.Items.Count).First(id=>artwork.Items.Find(id) is {CraftGender:0,InventoryGraphic:>0});
                    hud.Update(actor with {Gender=1},true);
                }
#endif
                if(!missing)inventory.Add(Entry(grimite,1));
                hud.UpdateShop(new WorldShop(12,0,"Craft Table",[],
                    [new(link,0,1,0,0,0,0,[new(sampler,1),new(grimite,1)])]),new WorldInventory(12,70,inventory),null,false);
#if MACCATALYST && DEBUG
                if(NSProcessInfo.ProcessInfo.Arguments.Contains("--craft-desktop-proof"))
                {
                    var crafts=0;
                    hud.ShopCraftRequested+=index=>
                    {
                        if(index!=0)throw new InvalidOperationException("Wrong synthetic recipe index.");
                        crafts++;
                    };
                    NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(350),_=>hud.PreviewDesktopCraft());
                    NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(800),_=>
                    {
                        if(crafts!=0 || hud.Window?.RootViewController?.PresentedViewController is not DesktopCraftRecipe recipe)
                            throw new InvalidOperationException("Crafting must wait for explicit review.");
                        hud.CaptureDesktopPreview(missing?"eo-craft-missing-offline":"eo-craft-offline");
                        recipe.VerifyCraft();
                        if(genderWarning && !missing)
                        {
                            if(crafts!=0 || !recipe.PreviewWarningVisible)
                                throw new InvalidOperationException("Gender-specific craft skipped its warning.");
                            hud.CaptureDesktopPreview("eo-craft-gender-warning-offline");
                            recipe.VerifyBack();
                            if(crafts!=0 || recipe.PreviewWarningVisible)
                                throw new InvalidOperationException("Backing out of a craft warning committed the recipe.");
                            recipe.VerifyCraft();
                            recipe.VerifyCraft();
                        }
                        if(crafts!=(missing?0:1))throw new InvalidOperationException("Crafting must respect current ingredient counts.");
                        Console.WriteLine("PASS: original workbench shows ingredients and checks the reviewed craft.");
                    });
                }
#endif
            }
            if(playerPreview)
            {
                hud.WorldTapped+=(x,y)=>{if(previewCamera is {} camera && previewPicking.ActorAt(x*camera.Width,y*camera.Height)==visitor.Id)hud.ShowPlayerOptions(visitor,x,y);};
                hud.PaperdollRequested+=id=>
                {
                    var slots=new int[15];slots[0]=Enumerable.Range(1,artwork.Items.Count).First(i=>artwork.Items.Find(i)?.Name=="Old Choppy");
                    var descriptors=slots.Select(i=>ItemDescriptor.Parse([..EoWire.Number(i,2),1,1,1,1,1,1,1,1])).ToArray();
                    hud.UpdatePaperdoll(new WorldPaperdoll(id,7,1,12,id==2?"Visitor":"Preview","Wanderer","","Explorer","Example Guild","Member","",new WorldEquipment(0,slots,new int[8]){SlotDescriptors=descriptors}));
                };
            }
#if DEBUG
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--chat-preview"))ConfigureChatPreview(hud,text=>
            {
                actor=actor with {Speech=new WorldSpeech(text,Environment.TickCount64)};DrawPreview();
                NSTimer.CreateScheduledTimer(TimeSpan.FromSeconds(11),_=>{if(sceneActive)DrawPreview();});
            });
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--skills-preview"))ConfigureSkillsPreview(hud);
#endif
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--stats-preview"))
            {
                var previewStats=new WorldAttributes(11,22,33,44,55,0,101,202,303,404,505);
                var previewPoints=NSProcessInfo.ProcessInfo.Arguments.Contains("--no-stat-points")?0:3;
                var trainingPending=false;
                hud.UpdateAttributes(previewStats);
                bool Allowed(CharacterAttribute stat)=>!trainingPending && previewPoints>0;
                hud.UpdateTraining(14,new(previewPoints,14),Allowed);
                hud.StatTrainingRequested+=stat=>
                {
                    if(!Allowed(stat))return;
                    trainingPending=true;hud.UpdateTraining(14,new(previewPoints,14),Allowed,"Training…",true);
                    NSTimer.CreateScheduledTimer(TimeSpan.FromSeconds(1),_=>
                    {
                        previewStats=stat switch {
                            CharacterAttribute.Strength=>previewStats with {Strength=previewStats.Strength+1},
                            CharacterAttribute.Intelligence=>previewStats with {Intelligence=previewStats.Intelligence+1},
                            CharacterAttribute.Wisdom=>previewStats with {Wisdom=previewStats.Wisdom+1},
                            CharacterAttribute.Agility=>previewStats with {Agility=previewStats.Agility+1},
                            CharacterAttribute.Constitution=>previewStats with {Constitution=previewStats.Constitution+1},
                            _=>previewStats with {Charisma=previewStats.Charisma+1}};
                        previewPoints--;trainingPending=false;
                        hud.UpdateAttributes(previewStats);hud.UpdateTraining(14,new(previewPoints,14),Allowed,stat.IncreaseMessage());
                    });
                };
            }
#if DEBUG
            if(transferPreview)refreshTransfers=ConfigureTransferPreview(hud,actor,visitor,transferGround,DrawPreview);
#endif
#if DEBUG
            if(lockerPreview)refreshLocker=ConfigureLockerPreview(hud,artwork.Items);
            if(chestPreview)refreshLocker=ConfigureChestPreview(hud,artwork.Items);
#if MACCATALYST
            if((lockerPreview || chestPreview) && NSProcessInfo.ProcessInfo.Arguments.Contains("--storage-desktop-proof"))
                BeginInvokeOnMainThread(()=>hud.CaptureDesktopPreview(chestPreview?"eo-chest-offline":"eo-locker-offline"));
#endif
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--skill-trainer-preview"))ConfigureSkillTrainerPreview(hud,root);
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--quest-exit-preview"))
            {var choice=new WorldQuestExit(4,4,0,0,Environment.TickCount64+30000);hud.QuestExitConfirmed+=_=>hud.UpdateWorldMessage("Quest exit requested.");hud.UpdateQuestExit(choice);}
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--board-preview"))ConfigureBoardPreview(hud);
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--party-invitation-preview"))ConfigurePartyInvitationPreview(hud);
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--party-controls-preview"))ConfigurePartyControlsPreview(hud,actor,visitor);
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--document-preview"))ConfigureDocumentPreview(hud,artwork.Items);
#endif
            View.AddSubview(hud);
#if MACCATALYST && DEBUG
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--combat-slots-preview"))
                BeginInvokeOnMainThread(()=>hud.PreviewCombatSlots());
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--roster-table-preview"))
                BeginInvokeOnMainThread(()=>hud.PreviewPlayerLists(NSProcessInfo.ProcessInfo.Arguments.Contains("--roster-party-preview")));
#endif
#if DEBUG
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--stamina-cost-preview"))ConfigureStaminaCostPreview(hud,actor,value=>{actor=value;DrawPreview();});
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--skill-resources-preview"))ConfigureSkillResourcePreview(hud,actor,value=>{actor=value;DrawPreview();});
#endif
            if(questMarkerPreview)hud.AttackRequested+=()=>{markerStage=(markerStage+1)%4;DrawPreview();};
            if(sleepingNpcPreview)hud.AttackRequested+=()=>{sleepDirection=2;sleepFrame=3;DrawPreview();};
            if(idleNpcPreview)hud.AttackRequested+=()=>{idlePhase=(idlePhase+1)%4;DrawPreview();};
            if(occasionalIdlePreview)hud.AttackRequested+=()=>{idlePhase=(idlePhase+1)%12;DrawPreview();};
            if(npcEffectPreview)hud.AttackRequested+=()=>{npcEffectPhase=(npcEffectPhase+1)%4;DrawPreview();};
            if(playerEffectPreview)hud.AttackRequested+=()=>{playerEffectPhase=(playerEffectPhase+1)%4;if(playerEffectPhase==2)actor=actor with {X=actor.X+1,Direction=3};DrawPreview();};
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--quest-state-notification-preview"))
            {
                var next=0;byte[] actions=[16,242,243,37];
                hud.AttackRequested+=()=>
                {
                    var state=new RechargedWorldState(42);state.Apply([actions[next++%actions.Length],57,..EoWire.Number(85,2)]);
                    hud.UpdateQuestNotification(state.LastQuestNotification);
                };
            }
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--quest-task-notice-preview"))
            {
                var next=0;
                hud.AttackRequested+=()=>
                {
                    var notice=new WorldQuestTaskNotice(85,3,next++%2,"Deliver supplies, %NAME%").ForCharacter("Preview");
                    hud.UpdateQuestTaskNotice(notice);
                };
            }
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--quest-limit-preview"))
            {
                var next=0;int[] modes=[0,2,4,1,3,5];
                hud.AttackRequested+=()=>
                {
                    var mode=modes[next++%modes.Length];
                    hud.UpdateQuestLimit(WorldQuestLimit.Parse(mode==5?[31,57,..EoWire.Number(2,1)]:[46,57,..EoWire.Number(mode,1),..(mode is 1 or 3?EoWire.Number(3100,2):Array.Empty<byte>())]));
                };
            }
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--quest-notification-preview"))
            {
                var total=725000;void Notify(int reason)=>hud.UpdateExperience(new(reason,++total,25000){QuestId=85});
                hud.AttackRequested+=()=>Notify(3);hud.FaceRequested+=_=>Notify(2);
                NSTimer.CreateScheduledTimer(TimeSpan.FromSeconds(1),_=>Notify(3));
            }
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--map-entry-preview"))
            {
                var previewEntry=0;
                hud.AttackRequested+=()=>hud.UpdateMapEntry("Aeven",++previewEntry,true);
                hud.FaceRequested+=_=>hud.UpdateMapEntry("Aeven",previewEntry,true);
            }
            if (NSProcessInfo.ProcessInfo.Arguments.Contains("--expanded"))
            {
                var ids=Enumerable.Range(1,artwork.Items.Count).Where(id=>artwork.Items.Find(id) is {InventoryGraphic:>0}).GroupBy(id=>artwork.Items.Find(id)!.InventorySize).SelectMany(group=>group.Take(3)).Take(24).ToArray();
                hud.UpdateInventory(new WorldInventory(24,70,ids.Select((id,index)=>new InventoryEntry(id,index%4==0?12:1)).ToArray()));
                hud.ShowInventory();
            }
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--item-use-preview"))
            {
                var type=NSProcessInfo.ProcessInfo.Arguments.Contains("--aura-potion-preview")?45:medikitPreview?40:NSProcessInfo.ProcessInfo.Arguments.Contains("--sound-box-preview")?35:NSProcessInfo.ProcessInfo.Arguments.Contains("--fairysoda-preview")?44:NSProcessInfo.ProcessInfo.Arguments.Contains("--stat-reset-preview")?8:NSProcessInfo.ProcessInfo.Arguments.Contains("--knowledge-book-preview")?42:NSProcessInfo.ProcessInfo.Arguments.Contains("--cure-use-preview")?32:NSProcessInfo.ProcessInfo.Arguments.Contains("--hair-tool-preview")?31:NSProcessInfo.ProcessInfo.Arguments.Contains("--experience-use-preview")?6:NSProcessInfo.ProcessInfo.Arguments.Contains("--hair-dye-preview")?30:
                    NSProcessInfo.ProcessInfo.Arguments.Contains("--melt-use-preview")?5:
                    NSProcessInfo.ProcessInfo.Arguments.Contains("--teleport-item-preview")?4:3;
                var desiredName=type switch {45=>"Potion of Flames",40=>"Medikit",35=>"Ghost Box",44=>"Small Fairysoda",32=>"Cure Potion",31=>"Aeven Shaver",6=>"Exp Compensation",30=>"Red Hair Dye",5=>"Panda Melt",4=>"Aeven Scroll",_=>null};
                var id=Enumerable.Range(1,artwork.Items.Count).First(id=>artwork.Items.Find(id) is {InventoryGraphic:>0} item
                    && item.Type==type && (type!=8 || item.EffectTarget==0) && (desiredName is null || item.Name==desiredName));
                var item=ItemDescriptor.Parse([..EoWire.Number(id,2),1,1,1,1,1,1,1,1]);
                var bag=new WorldInventory(12,70,[new(id,3){Descriptor=item}]);var pending=false;
                if(type==35)sceneSounds=new(root);
                hud.UpdateInventory(bag);hud.ShowInventory();
                var previewItemMapId=1;
                void DescribeUse()=>hud.World.AccessibilityLabel=$"Item use · max hp {actor.MaxHp} · max tp {actor.MaxTp} · skin {actor.Skin} · hair color {actor.HairColor} · hairstyle {actor.HairStyle} · map {previewItemMapId}"+(type==35?$" · sounds {sceneSounds?.Started??0}":type==40?medikitHasTarget?$" · recipient Visitor · recipient hp {visitor.Hp}":" · facing player unavailable":"");
                if(type==35)sceneSounds!.PlaybackStarted=()=>BeginInvokeOnMainThread(DescribeUse);
                DescribeUse();
                hud.CanUseItem=d=>!pending && d==item && bag.Entries.Any(e=>e.Amount>0) && (type!=40 || medikitHasTarget) && (type!=45 || consumedPotionEffects.Length==0);
                async void UseItemPreview(ItemDescriptor _)
                {
                    pending=true;hud.UpdateItemUseState(true,"Using item…");await Task.Delay(1000);
                    byte[] suffix=type switch {3=>[..EoWire.Number(25,2),..EoWire.Number(0,2),..EoWire.Number(0,2),
                        ..EoWire.Number(Math.Min(actor.MaxHp,actor.Hp+25),3),..EoWire.Number(actor.Tp??0,3),..EoWire.Number(actor.Stamina??0,2)],
                        32=>[..EoWire.Number(140,3),..EoWire.Number(120,3),..new[]{11,22,33,44,55,66}.SelectMany(v=>EoWire.Number(v,2)),..new[]{7,9,80,60,5}.SelectMany(v=>EoWire.Number(v,3)),..EoWire.Number(0,1)],
                        4 or 6 or 8 or 31 or 35 or 40 or 42 or 44=>[],45=>EoWire.Number(3,2),_=>EoWire.Number(type==5?7:4,1)};
                    var reply=WorldItemUse.Parse([2,100,..EoWire.Number(type,1),..item.ToArray(),
                        ..EoWire.Number(bag.Entries.Single(e=>e.Descriptor==item).Amount-1,4),..EoWire.Number(11,2),..suffix]);
                    bag=bag.SetAmount(new(item,reply.Remaining,reply.Weight));
                    if(type==35)sceneSounds?.Play([artwork.Items.Find(id)!.EffectTarget]);
                    if(type==45 && reply.PlayerEffectId is {} confirmedEffect)consumedPotionEffects=[new(actor.Id,confirmedEffect,Environment.TickCount64,artwork.Effects.Find(confirmedEffect)!.DurationMilliseconds)];
                    actor=actor with {MaxHp=reply.MaxHp??actor.MaxHp,MaxTp=reply.MaxTp??actor.MaxTp,Hp=reply.Hp??actor.Hp,Skin=reply.Skin??actor.Skin,HairColor=reply.HairColor??actor.HairColor};
                    if(type==4)
                    {
                        hud.UpdateInventory(bag);hud.UpdateItemUseState(true,"Traveling…");hud.SetMapLoading(true);
                        await Task.Delay(1000);
                        map=WorldMapCache.LoadBundled(root,15);
                        actor=actor with {X=38,Y=53};previewItemMapId=15;hud.SetMapLoading(false);
                        hud.UpdateMapEntry(map.Name,1,true);
                    }
                    if(type==32)
                    {
                        hud.UpdateInventory(bag);hud.UpdateAttributes(reply.Attributes);hud.UpdateItemUseState(true,"Refreshing equipment…");await Task.Delay(700);
                    }
                    if(type==31)
                    {
                        hud.UpdateInventory(bag);hud.UpdateItemUseState(true,"Updating appearance…");await Task.Delay(700);actor=actor with {HairStyle=0};
                    }
                    if(type==6)previewExperience=new WorldExperience(0,701000,0);
                    pending=false;hud.UpdateInventory(bag);DrawPreview();hud.UpdateItemUseState(false,"Item used.");
                    DescribeUse();
                    if(type==35){await Task.Delay(400);DescribeUse();}
                }
                hud.UseRequested+=UseItemPreview;
                if(type==40)
                {
                    WorldFrontItemUse? issued=null;
                    hud.ChooseFrontItemUse=d=>hud.CanUseItem?.Invoke(d)==true?issued=new(d,2,"Visitor",0,1,actor.X,actor.Y,actor.Direction,Environment.TickCount64+30000):null;
                    hud.CanUseFrontItem=c=>ReferenceEquals(c,issued) && hud.CanUseItem?.Invoke(c.Item)==true && c.ExpiresMilliseconds>Environment.TickCount64;
                    hud.FrontItemUseDismissed+=c=>{if(ReferenceEquals(c,issued))issued=null;};
                    hud.FrontItemUseRequested+=c=>{if(hud.CanUseFrontItem?.Invoke(c)==true){issued=null;UseItemPreview(c.Item);}};
                }
            }
#if DEBUG
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--lookup-preview"))ConfigureLookupPreview(hud);
#if MACCATALYST
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--desktop-bandwidth-preview"))hud.PreviewDesktopBandwidth();
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--desktop-fps-preview"))hud.PreviewDesktopFps();
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--guild-remove-preview"))hud.ShowRemovalPreview();
            else if(NSProcessInfo.ProcessInfo.Arguments.Contains("--guild-deposit-preview"))hud.ShowGuildDepositPreview();
            else if(NSProcessInfo.ProcessInfo.Arguments.Contains("--guild-owner-preview"))hud.ShowOwnershipPreview();
            else if(NSProcessInfo.ProcessInfo.Arguments.Contains("--guild-wait-preview"))hud.ShowFormationWaitPreview();
            else if(NSProcessInfo.ProcessInfo.Arguments.Contains("--guild-register-preview"))hud.ShowFounderPreview(false);
            else if(NSProcessInfo.ProcessInfo.Arguments.Contains("--guild-fee-preview"))hud.ShowFounderPreview(true);
            else if(NSProcessInfo.ProcessInfo.Arguments.Contains("--guild-assign-preview"))hud.ShowGuildAssignmentPreview();
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--spawn-registration-preview"))
            {
                bool discovery = NSProcessInfo.ProcessInfo.Arguments.Contains("--spawn-discovery-preview");
                var offer = new WorldSpawnRegistration(new MapSpawnPoint(2,30,41),"Aeven",false,200) { NewlyDiscovered = discovery };
                var spawn=new DesktopSpawnRegistration(root,null,offer,
                    ()=>true,()=>throw new InvalidOperationException("Preview cannot register a spawnpoint."),()=>{})
                    {ModalPresentationStyle=UIModalPresentationStyle.OverFullScreen};
                PresentViewController(spawn,false,() =>
                {
                    spawn.VerifyPreview(NSProcessInfo.ProcessInfo.Arguments.Contains("--spawn-review-preview"));
                    if(discovery)
                        NSTimer.CreateScheduledTimer(TimeSpan.FromSeconds(2.2), _ => spawn.VerifyPreview(false));
                });
            }
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--water-source-preview"))
            {
                var bucket=ItemDescriptor.Parse([47,254,1,1,1,1,1,1,1,1]);
                var inventory=new WorldInventory(20,70,[new(46,2){Descriptor=bucket}]);
                var water=new DesktopWaterSource(root,new(3,4,1,"Water well",1),artwork.Items,id=>id==46,
                    (_,_)=>throw new InvalidOperationException("Water preview cannot submit."),()=>true)
                    {ModalPresentationStyle=UIModalPresentationStyle.OverFullScreen};
                PresentViewController(water,false,()=>water.VerifyPreview(inventory));
            }
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--entry-news-preview"))
            {
                var news = new WorldEntryNews(["Welcome to Recharged.", "The Aeven arena opens tonight.",
                    "Visit a Wayfarer point to register a new respawn location."]);
                var panel = new DesktopEntryNews(news,() => {})
                    {ModalPresentationStyle=UIModalPresentationStyle.OverFullScreen};
                PresentViewController(panel,false,() => panel.VerifyServicePreview("entry-news"));
            }
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--channels-preview"))
            {
                WorldChannel[] rows = [new(1,WorldChannelKind.Public,1), new(2,WorldChannelKind.Public,1),
                    new(3,WorldChannelKind.Private,2), new(4,WorldChannelKind.Private,1)];
                var directory = new WorldChannelDirectory(1,0,rows,new(7,WorldChannelKind.Private,1),true);
                var panel = new DesktopChannels(root,"Aeven",directory,_ => true,
                    _ => throw new InvalidOperationException("Preview cannot switch channel."),() => true,
                    () => throw new InvalidOperationException("Preview cannot create a channel."),() => {})
                    {ModalPresentationStyle=UIModalPresentationStyle.OverFullScreen};
                PresentViewController(panel,false,panel.VerifyPreview);
            }
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--event-schedule-preview"))
            {
                var events=Enumerable.Range(1,512).Select(i=>new ScheduledEvent($"Ocean event {i}",i*5,1,true,392,100)).ToArray();
                var schedule=new DesktopEventSchedule(root,events,()=>{}){ModalPresentationStyle=UIModalPresentationStyle.OverFullScreen};
                PresentViewController(schedule,false,schedule.VerifyPreview);
            }
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--player-report-preview"))
            {
                var report=new DesktopPlayerReport("Example",_=>throw new InvalidOperationException("Preview cannot submit reports."));
                report.Open(this);
                BeginInvokeOnMainThread(report.VerifyPreview);
            }
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--guild-ranks-preview"))hud.ShowGuildRanksPreview();
            else if(NSProcessInfo.ProcessInfo.Arguments.Contains("--guild-description-preview"))hud.ShowGuildDescriptionPreview();
            else if(NSProcessInfo.ProcessInfo.Arguments.Contains("--guild-founder-leave-preview"))hud.ShowGuildDeparturePreview(true);
            else if(NSProcessInfo.ProcessInfo.Arguments.Contains("--guild-leave-preview"))hud.ShowGuildDeparturePreview();
            else if(NSProcessInfo.ProcessInfo.Arguments.Contains("--guild-invitation-preview"))hud.PreviewRecruiterReview(true);
            else if(NSProcessInfo.ProcessInfo.Arguments.Contains("--guild-recruiter-preview"))hud.PreviewRecruiterReview();
            else if(NSProcessInfo.ProcessInfo.Arguments.Contains("--guild-recruit-preview"))hud.ShowGuildRecruitmentPreview();
            else if(NSProcessInfo.ProcessInfo.Arguments.Contains("--guild-members-preview"))hud.ShowGuildProfilePreview(true);
            else if(NSProcessInfo.ProcessInfo.Arguments.Contains("--global-agreement-preview"))hud.ShowGlobalAgreementPreview();
            else if(NSProcessInfo.ProcessInfo.Arguments.Contains("--manual-navigation-preview"))hud.ShowManualNavigationPreview();
            else if(NSProcessInfo.ProcessInfo.Arguments.Contains("--guild-controls-preview"))hud.ShowGuildControlPreview();
            else if(NSProcessInfo.ProcessInfo.Arguments.Contains("--guild-profile-preview"))hud.ShowGuildProfilePreview();
            else if(NSProcessInfo.ProcessInfo.Arguments.Contains("--guild-master-preview"))hud.ShowGuildMaster("Welcome");
            else if(NSProcessInfo.ProcessInfo.Arguments.Contains("--guild-roster-preview"))hud.ShowGuildRosterPreview();
            else if(NSProcessInfo.ProcessInfo.Arguments.Contains("--social-preview"))hud.ShowDesktopSocialPreview();
            else if(NSProcessInfo.ProcessInfo.Arguments.Contains("--auction-proceeds-preview"))hud.ShowProceedsPreview();
            else
#endif
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--auction-own-preview"))hud.ShowMarketOwnPreview();
            else if(NSProcessInfo.ProcessInfo.Arguments.Contains("--auction-sell-preview"))hud.ShowMarketSellingPreview();
            else if(NSProcessInfo.ProcessInfo.Arguments.Contains("--auction-preview"))hud.ShowMarketPreview(NSProcessInfo.ProcessInfo.Arguments.Contains("--gift-preview"));
#if MACCATALYST
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--auction-native-verify"))
                NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(350),_=>hud.VerifyDesktopMarketPreview());
#endif
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--online-players-preview"))ConfigureOnlinePlayersPreview(hud);
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--text-item-preview"))ConfigureTextItemPreview(hud,artwork.Items,NSProcessInfo.ProcessInfo.Arguments.Contains("--love-item-preview"));
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--class-reset-preview"))ConfigureClassResetPreview(hud,artwork.Items);
            ConfigureP2Preview(hud);
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--lucky-charm-preview"))
            {
                var charm=new WorldLuckyCharm(12,30,3,1488,900,new int[7]);
                hud.LuckyCharmSelectionRequested+=async (id,reviewed)=>{hud.UpdateLuckyCharm(charm,true,true,"Updating selection…");await Task.Delay(350);charm=charm with {ItemId=id};hud.UpdateLuckyCharm(charm,true,false,"Selection updated.");};
                hud.UpdateLuckyCharm(charm,true,false,null);
#if MACCATALYST
                if(NSProcessInfo.ProcessInfo.Arguments.Contains("--lucky-charm-native-verify"))
                    NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(350),async _=>await hud.VerifyDesktopLuckyCharm());
#endif
            }
#endif
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--equipment-preview"))
            {
                ItemDescriptor Descriptor(int id)=>ItemDescriptor.Parse([..EoWire.Number(id,2),1,1,1,1,1,1,1,1]);
                var empty=Descriptor(0);
                var weapon=Descriptor(Enumerable.Range(1,artwork.Items.Count).First(id=>artwork.Items.Find(id)?.Name=="Old Choppy"));
                var ring=Descriptor(Enumerable.Range(1,artwork.Items.Count).First(id=>artwork.Items.Find(id) is {Type:19,InventoryGraphic:>0}));
                var cosmeticPreview=NSProcessInfo.ProcessInfo.Arguments.Contains("--cosmetic-preview");
                var previewSlots=Enumerable.Repeat(empty,cosmeticPreview?23:15).ToArray();
                if(cosmeticPreview)foreach(var type in Enumerable.Range(22,6)){var id=Enumerable.Range(1,artwork.Items.Count).First(id=>artwork.Items.Find(id) is {InventoryGraphic:>0} entry && entry.Type==type);previewSlots[15+type-22]=Descriptor(id);}previewSlots[0]=weapon;previewSlots[9]=ring;
                if(NSProcessInfo.ProcessInfo.Arguments.Contains("--cursed-equipment-preview"))previewSlots[(int)EquipmentSlot.Hat]=Descriptor(1646);
                var previewBag=new WorldInventory(12,70,[new(ring.ItemId,2){Descriptor=ring}]);
                if(NSProcessInfo.ProcessInfo.Arguments.Contains("--cursed-equipment-preview"))previewBag=previewBag.Add(Descriptor(1646),1,12,70);
                var pending=false;var count=0;
                WorldEquipment Equipment()=>new(0,previewSlots.Take(15).Select(d=>d.ItemId).ToArray(),cosmeticPreview?previewSlots.Skip(15).Select(d=>d.ItemId).ToArray():new int[8]){SlotDescriptors=previewSlots.Take(15).ToArray(),CosmeticDescriptors=cosmeticPreview?previewSlots.Skip(15).ToArray():Enumerable.Repeat(empty,8).ToArray()};
                void PresentEquipment()
                {
                    var appearance=(int[])actor.Equipment.ToArray();appearance[3]=previewSlots[0].ItemId;if(cosmeticPreview){appearance[1]=previewSlots[15].ItemId;appearance[2]=previewSlots[16].ItemId;appearance[4]=previewSlots[17].ItemId;appearance[5]=previewSlots[18].ItemId;appearance[6]=previewSlots[19].ItemId;appearance[7]=previewSlots[20].ItemId;}actor=actor with {Equipment=appearance};
                    hud.UpdateInventory(previewBag);hud.UpdateEquipment(Equipment());
                    hud.UpdatePaperdoll(new WorldPaperdoll(actor.Id,1,0,12,"Preview","","","","","","",Equipment()));
                    DrawPreview();hud.UpdateActionState(!pending,false,null,pending,pending?"Updating equipment…":null);
                    hud.AccessibilityValue=$"Equipment requests {count}";
                }
                hud.CanEquipItem=item=>!pending && EquipmentRules.EmptySlot(artwork.Items.Find(item.ItemId)?.Type??0,Equipment()) is not null && previewBag.Entries.Any(e=>e.Descriptor==item);
                hud.CanUnequipItem=(slot,item)=>!pending && previewSlots[(int)slot]==item;
                async Task Mutate(ItemDescriptor item,EquipmentSlot slot,bool remove)
                {
                    pending=true;count++;PresentEquipment();await Task.Delay(NSProcessInfo.ProcessInfo.Arguments.Contains("--hud-feedback-preview")?3000:500);
                    if(remove){previewSlots[(int)slot]=empty;previewBag=previewBag.Add(item,1,12,70);}
                    else{previewSlots[(int)slot]=item;previewBag=previewBag.SetAmount(new(item,previewBag.Entries.Single(e=>e.Descriptor==item).Amount-1,12));}
                    pending=false;PresentEquipment();
                }
                hud.EquipRequested+=async item=>{if(EquipmentRules.EmptySlot(artwork.Items.Find(item.ItemId)?.Type??0,Equipment()) is {} slot)await Mutate(item,slot,false);};
                hud.UnequipRequested+=async (slot,item)=>await Mutate(item,slot,true);
                hud.PaperdollRequested+=_=>PresentEquipment();
                PresentEquipment();hud.ShowInventory();
#if MACCATALYST && DEBUG
                if(NSProcessInfo.ProcessInfo.Arguments.Contains("--verify-desktop-equip-drop"))
                    NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(350),_=>hud.VerifyDesktopEquipDrop(ring));
#endif
            }
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--inventory-layout-preview"))
            {
                var small=Enumerable.Range(1,artwork.Items.Count).First(id=>artwork.Items.Find(id) is {InventoryGraphic:>0} item && item.Footprint==(1,1));
                var large=Enumerable.Range(1,artwork.Items.Count).First(id=>artwork.Items.Find(id) is {InventoryGraphic:>0} item && item.Footprint==(2,3));
                ItemDescriptor Descriptor(int id,int variant)=>ItemDescriptor.Parse([..EoWire.Number(id,2),..EoWire.Number(variant,1),1,1,1,1,1,1,1]);
                var first=Descriptor(small,0);var second=Descriptor(small,1);var third=Descriptor(large,0);
                var rows=new List<InventoryEntry>{new(small,3){Descriptor=first},new(small,7){Descriptor=second},new(large,1){Descriptor=third}};
                if(NSProcessInfo.ProcessInfo.Arguments.Contains("--inventory-scroll-preview"))
                    rows.AddRange(Enumerable.Range(2,72).Select(i=>new InventoryEntry(small,1){Descriptor=Descriptor(small,i)}));
                var previewBag=new WorldInventory(12,70,rows);
                hud.AccessibilityValue="Local rearrangement · item actions 0";
                hud.UpdateInventory(previewBag);hud.ShowInventory();
                hud.AttackRequested+=()=>{previewBag=previewBag with {Entries=previewBag.Entries.Select(e=>e with {Amount=e.Amount+1}).ToArray()};hud.UpdateInventory(previewBag);};
            }
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--hud-feedback-preview"))
            {
                hud.Update(actor,true);hud.InspectPlayer(actor);
                hud.AttackRequested+=()=>hud.UpdateWorldMessage("Equipment unconfirmed. Reconnect before changing items.",true);
            }
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--paperdoll-preview"))
            {
                var names=new[]{"Old Choppy","Wooden Shield","Leather Armor","Cap","Leather Boots","Leather Gloves"};
                var slots=new int[15];
                for(var i=0;i<names.Length;i++)if(names[i].Length>0)slots[i]=Enumerable.Range(1,artwork.Items.Count).FirstOrDefault(id=>artwork.Items.Find(id)?.Name==names[i]);
                hud.Update(actor,true);
                var previewEquipment=new WorldEquipment(0,slots,new int[8]);
                hud.UpdateEquipment(previewEquipment);
                var previewProfile=new WorldPaperdoll(actor.Id,1,actor.Gender,12,"Preview","Wanderer","","Explorer","Example Guild","Member","",previewEquipment);
#if MACCATALYST && DEBUG
                var guildCardPreview=NSProcessInfo.ProcessInfo.Arguments.Contains("--paperdoll-guild-card-preview");
                if(guildCardPreview)previewProfile=previewProfile with {GuildBanner=new(39,23,5)};
                var badgePreview=NSProcessInfo.ProcessInfo.Arguments.Contains("--paperdoll-badges-preview");
                if(badgePreview)previewProfile=previewProfile with {ClassId=2,Badges=[new(2,0),new(4,1),new(9,2)]};
#endif
                hud.UpdatePaperdoll(previewProfile);
                hud.ShowPaperdoll();
#if MACCATALYST && DEBUG
                if(badgePreview)NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(350),_=>hud.VerifyPaperdollBadges());
                if(guildCardPreview)NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(350),_=>hud.VerifyPaperdollGuildCard());
                if(NSProcessInfo.ProcessInfo.Arguments.Contains("--inspected-quests-preview"))
                    NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(350),_=>hud.VerifyPaperdollInspectedQuests(actor.Id));
#endif
            }
            View.LayoutIfNeeded();hud.LayoutIfNeeded();
            DrawPreview();
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--pickup-preview"))
            {
                var id=Enumerable.Range(1,artwork.Items.Count).First(id=>artwork.Items.Find(id)?.Name=="Old Choppy");
                var descriptor=ItemDescriptor.Parse([..EoWire.Number(id,2),..Enumerable.Repeat((byte)1,8)]);
                hud.UpdateWorldMessage(artwork.Items.PickupMessage(new WorldItemPickup(descriptor,1,1,1,70)));
                Console.WriteLine("Pickup preview ready.");
            }
#if MACCATALYST
            if(guildHoverPreview)
            {
                hud.DescribePointer=(x,y)=>previewPicking.ActorAt(x*previewPicking.Width,y*previewPicking.Height)==visitor.Id?visitor.DisplayName:null;
                bool found=false;
                for(int y=0;y<previewPicking.Height && !found;y++)
                for(int x=0;x<previewPicking.Width && !found;x++)
                {
                    if(previewPicking.ActorAt(x,y)!=visitor.Id)continue;
                    hud.SetDesktopPointer(new CoreGraphics.CGPoint((x+.5)*hud.World.Bounds.Width/previewPicking.Width,(y+.5)*hud.World.Bounds.Height/previewPicking.Height));found=true;
                }
                if(!found)throw new InvalidOperationException("Preview visitor is not pickable.");
            }
#endif
            if(playerPreview && !guildHoverPreview && !transferPreview && !speechPreview && !medikitPreview)
            {
#if DEBUG
                hud.VerifyPlayerInspection(visitor);
#endif
                if(NSProcessInfo.ProcessInfo.Arguments.Contains("--remote-paperdoll-preview"))hud.InspectPlayer(visitor);
                else if(!NSProcessInfo.ProcessInfo.Arguments.Contains("--auction-preview") && !overviewPreview && !NSProcessInfo.ProcessInfo.Arguments.Contains("--lookup-preview") && !NSProcessInfo.ProcessInfo.Arguments.Contains("--online-players-preview") && !NSProcessInfo.ProcessInfo.Arguments.Contains("--party-controls-preview"))hud.ShowPlayerOptions(visitor,.6,.42);
            }
#if DEBUG
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--lifecycle-preview"))
                _=RunLifecyclePreviewAsync();
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--scene-sound-preview"))ConfigureSceneSoundPreview(hud,root);
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--scene-item-preview"))
            {
                sceneSounds=new(root);var previewSounds=sceneSounds;
                previewSounds.PlaybackStarted=()=>BeginInvokeOnMainThread(DrawPreview);
                previewSounds.Play(sceneItemSounds,WorldSoundBank.Client);
            }
            if(sceneEffectPreview || worldEffectPreview)
            {
                sceneSounds=new(root);var previewSounds=sceneSounds;
                previewSounds.PlaybackStarted=()=>BeginInvokeOnMainThread(DrawPreview);
                previewSounds.Play(sceneEffectSounds,WorldSoundBank.Effect);
            }
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--stat-pulse-check"))
                _=hud.VerifyStatFlashAsync();
#if MACCATALYST
            if(speechPreview && NSProcessInfo.ProcessInfo.Arguments.Contains("--balloon-display-preview"))
                hud.PreviewSpeechDisplay(!NSProcessInfo.ProcessInfo.Arguments.Contains("--balloons-hidden"),
                    !NSProcessInfo.ProcessInfo.Arguments.Contains("--balloons-anonymous"));
            if(speechPreview && NSProcessInfo.ProcessInfo.Arguments.Contains("--desktop-balloon-proof"))
                NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(500),_=>
                {
                    if(hud.WorldSpeechRasterBuilds<1)throw new InvalidOperationException("No speech balloon rendered.");
                    hud.CaptureDesktopPreview("eo-procedural-balloons-offline");
                    Console.WriteLine("PASS: procedural desktop speech balloons rendered.");
                    hud.VerifyDesktopBalloonColor();
                });
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--desktop-audio-preview"))
                hud.PreviewDesktopAudio(root,!NSProcessInfo.ProcessInfo.Arguments.Contains("--expect-steps-muted"));
            if(overviewPreview && NSProcessInfo.ProcessInfo.Arguments.Contains("--desktop-radar-preview"))hud.PreviewRadar();
            if(overviewPreview && NSProcessInfo.ProcessInfo.Arguments.Contains("--map-display-preview"))
                hud.PreviewMapDisplay(NSProcessInfo.ProcessInfo.Arguments.Contains("--map-grid-preview"));
#endif
            ScheduleHudCaptureActions(hud);
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--hud-self-test"))
                _=VerifyHudPreviewAsync(hud);
#endif
            return true;
        }
#if DEBUG
        if(!launchCheckStarted && NSProcessInfo.ProcessInfo.Arguments.Contains("--character-design-preview"))
        {
            launchCheckStarted=true;
            selectionArtwork??=new WorldArtwork(ClientBundle.WorldAssets);
#if MACCATALYST
            var designer=new DesktopCharacterDesigner(selectionArtwork,new CharacterCreationLimits(8,35,12));
#else
            var designer=new PhoneCharacterDesigner(selectionArtwork,new CharacterCreationLimits(8,35,12));
#endif
            PresentViewController(designer,true,()=>
            {
                if(NSProcessInfo.ProcessInfo.Arguments.Contains("--name-refusal-preview"))designer.PreviewNameCorrection(false);
                else if(NSProcessInfo.ProcessInfo.Arguments.Contains("--name-edit-preview"))designer.PreviewNameCorrection(true);
            });
            return true;
        }
        if(!launchCheckStarted && NSProcessInfo.ProcessInfo.Arguments.Contains("--registration-preview"))
        {
            launchCheckStarted=true;
            PresentViewController(RegistrationForm(_=>throw new InvalidOperationException("Offline registration preview cannot submit."),changed:RememberRegistration,checkName:(_,_)=>Task.FromResult("Offline preview: no server request sent.")),true,null);
            return true;
        }
        if(!launchCheckStarted && (NSProcessInfo.ProcessInfo.Arguments.Contains("--login-preview") || NSProcessInfo.ProcessInfo.Arguments.Contains("--keyboard-preview") || NSProcessInfo.ProcessInfo.Arguments.Contains("--selection-preview")))
        {
            launchCheckStarted=true;
            status.Hidden=detail.Hidden=true;
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--status-preview")){status.Hidden=detail.Hidden=false;status.Text="Connecting…";detail.Text="Checking the connection and signing in…";}
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--login-notice-preview"))
            {
                var notice=RechargedServerNotice.Parse([35,3,.."Connection notice"u8.ToArray(),255,.."Please wait before trying again."u8.ToArray(),255])!;
                ShowPendingSignIn(notice.Message);
                if(NSProcessInfo.ProcessInfo.Arguments.Contains("--login-closed-preview"))
                {
                    status.Text="Connection ended";
                    detail.Text=notice.Message+"\nThe server closed the connection before confirming sign-in.";
                }
            }
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--keyboard-preview"))username.BecomeFirstResponder();
            if(NSProcessInfo.ProcessInfo.Arguments.Contains("--selection-preview"))
            {
                loginFields!.Hidden=credits.Hidden=true;
                rosterRegion!.Hidden=false;loginBackdrop!.SelectionMode=true;loginBackdrop.SetNeedsLayout();
                var root=ClientBundle.WorldAssets;
                selectionArtwork=new WorldArtwork(root,assets:ClientAssets.For(root).Store);
                var sample=Enumerable.Range(0,3).Select(i=>new RechargedCharacter(i+1,new[]{"Adventurer","LongCharacterName","Explorer"}[i]){Appearance=new WorldActor(i+1,"Preview",0,0,0,i%2,0,i+1,i,0,0,new int[9]),Level=i*25});
#if MACCATALYST
                void PreviewPassword()=>OpenRosterPassword("Adventurer",(_,_)=>false,(_,_)=>false,NSProcessInfo.ProcessInfo.Arguments.Contains("--roster-email-preview"));
                AddRoster(sample,_=>{},delete:id=>
                {
                    // Offline preview has no game session or packet writer.
                    var actor=sample.Single(c=>c.Id==id);
                    ConfirmRosterDeletion(new CharacterDeletionOffer(actor,1),new CharacterCreationRequests());
                },changePassword:PreviewPassword);
                if(NSProcessInfo.ProcessInfo.Arguments.Contains("--roster-password-preview") || NSProcessInfo.ProcessInfo.Arguments.Contains("--roster-email-preview"))PreviewPassword();
#else
                if(NSProcessInfo.ProcessInfo.Arguments.Contains("--empty-roster-preview"))sample=[];
                AddRoster(sample,_=>{},()=>PresentViewController(new PhoneCharacterDesigner(selectionArtwork,new CharacterCreationLimits(8,35,12)),true,null));
#endif
#if !MACCATALYST
                characterChoices.ArrangedSubviews.OfType<CharacterCarousel>().SingleOrDefault()?.VerifyNavigation();
#endif
                disconnect.Hidden=false;desktopArt!.Button(disconnect,15,5,91,29);
            }
            return true;
        }
#endif
        return false;
    }
}
