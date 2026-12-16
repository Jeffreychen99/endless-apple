using CoreGraphics;
using Foundation;
using UIKit;
using Endless.Apple.World;
using Endless.Apple.Protocol;

namespace Endless.Apple.iOS;

/// <summary>Portrait-first game chrome. Panels never move the movement controls.</summary>
public sealed partial class GameHudView : UIView
{
    public UIImageView World { get; } = new() { ContentMode = UIViewContentMode.ScaleAspectFill, ClipsToBounds = true };
    private readonly HudStatusBars bars=new();
    private readonly UIView controls = new(), tabs = new(), drawer = new(), footerActions=new();
    private IEnumerable<UIButton> NavigationButtons=>tabs.Subviews.Concat(footerActions.Subviews).OfType<UIButton>();
    public event Action? MapOpened;
    private AudioOptionsView? audioOptions;
    private void DismissAudio(){audioOptions?.Close();audioOptions=null;}
    private void ShowAudio(string root)
    {
        if(sceneLocked || audioOptions is not null)return;
        DismissEmotes();DismissChatKeyboard();StopControls();
        var options=new AudioOptionsView(root){Frame=Bounds,AutoresizingMask=UIViewAutoresizing.FlexibleWidth|UIViewAutoresizing.FlexibleHeight};
        audioOptions=options;options.Closed+=()=>{if(ReferenceEquals(audioOptions,options))audioOptions=null;};AddSubview(options);
    }
    private readonly PlayerListsView players;
    private readonly MapOverviewView mapOverview;
    public WorldView? MapRenderView=>mapOverview.RequestedView;
    public bool MapFollowsPlayer=>mapOverview.FollowsPlayer;
    public long MapViewRevision=>mapOverview.ViewRevision;
    private WorldActor[] nearbyActors=[];
    private readonly SceneSnapshotCache<WorldNpc> overviewNpcs=new();
    public void UpdateOverview(WorldMap? map,IEnumerable<WorldNpc> npcs,IReadOnlyDictionary<int,int>? resourceAmounts=null)
        {mapOverview.Update(map,currentPlayer,nearbyActors,overviewNpcs.Capture(npcs as IReadOnlyCollection<WorldNpc>??npcs.ToArray()),resourceAmounts);RefreshResourceInspection(map,resourceAmounts);}
    public void UpdateOverview(WorldSceneSnapshot scene,bool loading=false)
        {mapOverview.Update(loading?null:scene.Map,currentPlayer,scene.Actors,scene.Npcs,scene.Resources);RefreshResourceInspection(loading?null:scene.Map,scene.Resources);}
    internal bool ShowQuestMarkers {get;private set;}=true;
    public event Action? ViewportChanged;
    public event Action? AttackRequested;
    public event Action<int>? EmoteRequested;
    public event Action<CharacterAttribute>? StatTrainingRequested;
    public event Action? StatTrainingOpened;
    public event Action<double,double>? WorldTapped;
    private readonly UIImageView worldBorder = new() { UserInteractionEnabled=false };
    private CoreGraphics.CGSize lastViewport;
    public Func<bool>? MovementReady {get=>joystick.MovementReady;set=>joystick.MovementReady=value;}
    public Func<int?>? MovementFacing {get=>joystick.CurrentFacing;set=>joystick.CurrentFacing=value;}
    public Func<bool>? CanRepeatAttack {get;set;}
    private bool attackHeld;
    private long lastAttackInput;
    private UIButton? heldAttackButton;
    private CoreAnimation.CADisplayLink? inputDisplayLink;
    private void RefreshInputClock()
    {
        var active=attackHeld || joystick?.IsHeld==true;
        if(active && inputDisplayLink is null)
        {inputDisplayLink=CoreAnimation.CADisplayLink.Create(SampleHeldInput);inputDisplayLink.AddToRunLoop(NSRunLoop.Main,NSRunLoopMode.Common);}
        else if(!active && inputDisplayLink is not null)
        {inputDisplayLink.Invalidate();inputDisplayLink.Dispose();inputDisplayLink=null;}
    }
    private void SampleHeldInput()
    {
        joystick?.SampleInput();
        if(!attackHeld)return;
        if(Window is null || heldAttackButton?.Enabled!=true){StopAttack();return;}
        // Production readiness comes from the sole engine writer. Offline previews
        // use its existing cadence without inventing a simulated server response.
        if(!(CanRepeatAttack?.Invoke()??Environment.TickCount64-lastAttackInput>=RechargedWorldState.AttackIntervalMilliseconds))return;
        lastAttackInput=Environment.TickCount64;RecenterCamera();AttackRequested?.Invoke();
    }
    private void StopAttack()
    {
        attackHeld=false;heldAttackButton=null;RefreshInputClock();
    }
    private void BeginAttack(UIButton button)
    {
        CancelTileSkillSelection();
        joystick.Stop();
        StopAttack();
        if(!button.Enabled)return;
        RecenterCamera();
        if(currentPlayer is {Sitting:true})
        {
            if(canChangePosture)SitRequested?.Invoke(false);
            return;
        }
        AttackRequested?.Invoke();
        attackHeld=true;heldAttackButton=button;lastAttackInput=Environment.TickCount64;
        RefreshInputClock();
    }
    public event Action? MovementReleased;
    public event Action<int>? MovementSampled;
    public bool MovementHeld => joystick.IsHeld;
    private bool movementStanding;
    public void StopControls(){
        movementStanding=false;
#if MACCATALYST
        hardwareDirections.Clear();
        hardwareActions.Clear();
#endif
        StopAttack();joystick.Stop();characterDetails.CancelDrag();inventory?.CancelDrag();playerSkillTargets?.Hide();npcSkillTargets?.Hide();HideFrontItemUse();CancelTileSkillSelection();}
    private readonly UIImageView sword = new() { ContentMode=UIViewContentMode.ScaleAspectFit, UserInteractionEnabled=false };
    private readonly UILabel experienceDetails=Text("EXP unavailable",16.5f);
    private readonly UIButton paperdoll,sit;
    private readonly QuickCastButton[] quickCasts=new QuickCastButton[SkillsView.QuickCastSlots];
#if MACCATALYST
    // 640-wide Windows scene, versus the phone's 320-wide reference view.
    private double zoom=WorldZoom.ReferenceWidth/640.0;
#else
    private double zoom=1;
#endif
    private readonly UIImageView headerWood=new(){UserInteractionEnabled=false};
    private readonly UIImageView statusDivider=new(){UserInteractionEnabled=false};
    private readonly UIImageView footerWood=new(){UserInteractionEnabled=false};
    private readonly CameraPan cameraPan=new();
    public (double X,double Y)? InspectionCenter => cameraPan.Center;
    private string cameraCoordinates="";
    public void PresentCamera(WorldCamera camera,WorldMap map,double scale=1,int? actors=null,int? npcs=null)
    {
        displayedScale=scale;
        if(MapRenderView is null){cameraPan.Present(camera,map.Width,map.Height);cameraCoordinates=$" · Focus {camera.X:F2}, {camera.Y:F2}";UpdateCameraDescription();}
        mapOverview.PresentFrame(camera,map,scale,actors??nearbyActors.Length,npcs??0);
    }
    private void UpdateCameraDescription() => World.AccessibilityValue=$"Zoom {zoom:F2}× · Camera {(cameraPan.Center is null ? "centered" : "panned")}{cameraCoordinates}";
    public void RecenterCamera() { cameraPan.Reset();mapOverview.RecenterCamera();UpdateCameraDescription();ViewportChanged?.Invoke(); }
    private readonly CharacterDetailsView characterDetails;
    private WorldEquipment? currentEquipment;
    private WorldPaperdoll? currentPaperdoll;
    private WorldActor? inspectedActor;
    private readonly PlayerOptionsView playerOptions;
    private readonly QuestDialogueView questDialogue;
    private readonly ShopView shopView;
    private readonly TransportView transportView;
    public event Action<WorldTransport,int>? TravelRequested;
    public event Action? TransportDismissed;
    public void UpdateTransport(WorldTransport? listing,string? status,bool pending,WorldInventory? inventory=null)
    {
        if(transportView.Hidden && (listing is not null || status is not null)){DismissChatKeyboard();StopControls();}
        transportView.Update(listing,status,pending,inventory);
        if(!transportView.Hidden)BringSubviewToFront(transportView);
    }
    public event Action<bool,ItemDescriptor,int>? ShopTradeRequested;
    public event Action<int>? ShopCraftRequested;
    public event Action? ShopDismissed;
    internal void PreviewShopPage(bool sell)=>shopView.PreviewPage(sell);
    public void UpdateShop(WorldShop? shop,WorldInventory? inventory,string? status,bool pending)
    {
#if MACCATALYST
        shopView.DesktopCraftGender=currentPlayer?.Gender;
        if(shopView.Hidden && (shop is not null || status is not null))
        {
            DismissChatKeyboard();StopControls();
            if(shop is not null)ShowInventory();
        }
#else
        if(shop is not null || status is not null){DismissChatKeyboard();StopControls();}
#endif
        shopView.Update(shop,inventory,status,pending);
        if(!shopView.Hidden)BringSubviewToFront(shopView);
    }
    public event Action<int?>? QuestReplyRequested;
    public event Action<int>? QuestSelectionRequested;
    public event Action? DialogueDismissed;
    public void UpdateDialogue(WorldQuestDialog? dialog,string? status)
    {
        if(dialog is not null){DismissChatKeyboard();StopControls();}
        questDialogue.Update(dialog,null);BringSubviewToFront(questDialogue);
        SetWorldNotice(status,NoticeSource.Dialogue,pending:status is not null);
    }
    private int displayedQuestObjectRevision;
    public void UpdateQuestObjectInteraction(int revision,(int X,int Y)? position)
    {
        if(revision==displayedQuestObjectRevision)return;
        displayedQuestObjectRevision=revision;
        if(position is not null)UpdateWorldMessage("A curious mechanism. Perhaps someone knows its purpose.",true);
    }
    private int displayedServerNotice;
    public void UpdateServerNotice(RechargedWorldState state)
    {
        if(state.ServerNoticeRevision==displayedServerNotice)return;
        displayedServerNotice=state.ServerNoticeRevision;
        UpdateWorldMessage(state.ServerNotice,true);
    }
    private string? displayedDialogueNotice;
    public void UpdateDialogueNotice(string? notice)
    {
        if(notice==displayedDialogueNotice)return;
        displayedDialogueNotice=notice;
        if(notice is not null)UpdateWorldMessage(notice,true);
    }
    private DateTimeOffset inspectionDeadline;
    public event Action<int>? PaperdollRequested;
    public event Action<int>? FaceRequested;
    private readonly QuestJournalPanel journal;
    private readonly QuestCatalog questCatalog;
    private string journalStatus="Open Quests to load your journal.";
    private readonly PresentationValue<(WorldQuestJournal?,string?,int?)> journalPresentation=new();
    private string? questClass;
    public void UpdateQuestClass(string? className)
    {if(questClass==className)return;questClass=className;journal.UpdateCharacter(currentPlayer?.Name,currentPlayer?.Gender,questClass);}
    public event Action? QuestJournalRequested;
    public event Action? QuestHistoryRequested;
    public void UpdateQuestHistory(WorldQuestHistory? value,bool pending,string? status)=>journal.UpdateHistory(value,pending,status);
    public event Action<int,int>? QuestAbandonRequested;
    public void UpdateJournal(WorldQuestJournal? value,string? status,int? pendingAbandon=null)
    {
        if(!journalPresentation.Changed((value,status,pendingAbandon)))return;
        journalStatus=status ?? (value is null?"Quest journal unavailable.":value.Entries.Count==0?"No active quests.":"Active quests");
        journal.Update(value,pendingAbandon,journalStatus,currentPlayer?.Name,currentPlayer?.Gender,questClass);
        if(selected=="Quests")panelMessage.Text=journalStatus;
    }
    private WorldItemAward? displayedAward;
    private WorldQuestNotification? displayedQuestNotification;
    private WorldQuestLimit? displayedQuestLimit;
    private WorldQuestTaskNotice? displayedQuestTaskNotice;
    public void UpdateQuestTaskNotice(WorldQuestTaskNotice? notice,bool available=true)
    {
        if(!available || sceneLocked || notice is null || ReferenceEquals(notice,displayedQuestTaskNotice))return;
        displayedQuestTaskNotice=notice;
#if !MACCATALYST
        if(notice.Visible)UpdateWorldMessage(notice.Message(questCatalog.Find),true);
#endif
    }
    public void UpdateQuestLimit(WorldQuestLimit? notice,bool available=true)
    {
        if(!available || sceneLocked || notice is null || ReferenceEquals(notice,displayedQuestLimit))return;
        displayedQuestLimit=notice;UpdateWorldMessage(notice.Message(id=>dialogs?.Find(id)?.Text,questCatalog.Find,questCatalog.RepeatLimit),true);
    }
    public void UpdateQuestNotification(WorldQuestNotification? notice,bool available=true)
    {
        if(!available || sceneLocked || notice is null || ReferenceEquals(notice,displayedQuestNotification))return;
        displayedQuestNotification=notice;UpdateWorldMessage(notice.Notification(questCatalog.Find),true);
    }
    private WorldExperience? experience;
    public void UpdateExperience(WorldExperience? value)
    {
        if(Equals(experience,value))return;
        experience=value;stats.Update(currentPlayer,currentInventory,value?.Total,attributes);
        var progress=value is null?null:WorldLevelProgress.FromTotal(value.Total);
#if MACCATALYST
        RefreshDesktopExperienceText(progress);
#else
        experienceDetails.Text=progress is null?"EXP unavailable":$"Level {progress.Level} → {progress.Level+1}\n{progress.Remaining:N0} EXP to next level";
#endif
        bars.UpdateExperience(progress?.Fraction??0,experienceDetails.Text!,value is not null);
#if MACCATALYST
        bars.UpdateDesktopExperience(value?.Total);
#endif
        if(value?.Notification(questCatalog.Find) is {} notice)ShowRewardNotice(notice,true);
    }
    public void UpdateAward(WorldItemAward? award)
    {
        if(award is null || ReferenceEquals(displayedAward,award))return;
        displayedAward=award;
        ShowRewardNotice($"Received {award.Amount}x {itemCatalog.Find(award.Descriptor.ItemId)?.Name ?? "Unknown item"}",false);
    }
    private readonly UILabel worldMessage=Text("",14);
    private bool sceneLocked;
    private readonly UILabel sceneCaption=Text("",16.5f);
    public void UpdateCutscene(CutscenePresentation? scene,string? issue,NpcCatalog catalog)
    {
        // Spoken scene lines use the renderer's speaker-anchored speech layer.
        var narration=scene?.Narration ?? (scene is {SpeakerDefinition:null}?scene.Caption:null);
        sceneCaption.Text=issue??narration;
        sceneCaption.Hidden=string.IsNullOrWhiteSpace(sceneCaption.Text);
        var locked=scene?.Playing==true || (scene is null && issue is not null);
        var entering=locked && !sceneLocked;
        if(entering){DismissAudio();DismissEmotes();DismissChatKeyboard();expanded=false;drawer.Hidden=true;StopControls();SetDestination(null,null);DismissPlayerOptions();}
        var lockChanged=sceneLocked!=locked;sceneLocked=locked;if(lockChanged)RefreshQuickCast();World.UserInteractionEnabled=!locked && !chat.Editing;tabs.UserInteractionEnabled=!locked;paperdoll.Enabled=!locked;
#if MACCATALYST
        if(entering){desktopPaperdollOpen=false;hotkeyNotice.Clear();}
#endif
        if(entering)RefreshPanel();
        UpdateChatPresentation();
        mapOverview.Hidden=locked || !MapOverlayRequested;
        RefreshStatPointPulse();
#if MACCATALYST
        bars.LockDesktopMeters(locked);
        if(lockChanged)RefreshDesktopStatusWidget();
#else
        bars.ExperienceTap.Hidden=locked;
#endif
        if(locked)
        {
            CancelItemChoices();modals.CloseForScene();
#if !MACCATALYST
            experienceDetails.Hidden=true;
#endif
            BringSubviewToFront(sceneCaption);
        }
        SetNeedsLayout();
    }
    private readonly UILabel mapLoading=Text("Loading area…",16.5f);
    private readonly UILabel mapName=Text("",20);
    private NSTimer? mapNameTimer;
    private int announcedMapScene=-1;
    public void UpdateMapEntry(string? name,int sceneRevision,bool ready)
    {
        if(!ready)
        {
            mapNameTimer?.Invalidate();mapNameTimer?.Dispose();mapNameTimer=null;mapName.Hidden=true;
            return;
        }
        if(announcedMapScene==sceneRevision)return;
        announcedMapScene=sceneRevision;
        var text=name?.Trim();
        if(string.IsNullOrWhiteSpace(text))return;
        mapName.Text=text;mapName.Hidden=false;BringSubviewToFront(mapName);
        mapNameTimer?.Invalidate();mapNameTimer?.Dispose();
        mapNameTimer=NSTimer.CreateScheduledTimer(TimeSpan.FromSeconds(5),_=>mapName.Hidden=true);
        SetNeedsLayout();
    }
    public void SetMapLoading(bool loading)
    {
        if(mapLoading.Hidden!=!loading)SetNeedsLayout();
        mapLoading.Hidden=!loading;
#if MACCATALYST
        if(loading){if(desktopPaperdollOpen)ClosePaperdoll();hotkeyNotice.Clear();}
#endif
        if(loading){DismissAudio();DismissEmotes();CancelItemChoices();worldSpeech.Update([]);DismissChatKeyboard();StopControls();BringSubviewToFront(mapLoading);}
    }
    private enum NoticeSource { Rewards,General,Dialogue,Posture,Equipment,ItemUse,Pickup,Training,Drop,Trade,Locker,Chest,SkillLearning,Party,SkillTarget,Resource,SkillAvailability }
    private string? lastWorldMessage;
    private NoticeSource noticeSource;
    private bool noticePending;
    private NSTimer? messageTimer;
    private string? lastPickupMessage;
    private WorldHarvestReward? displayedHarvest;
    private WorldItemPickup? displayedPickup;
    private readonly RewardNotice rewardNotice=new();
    private void ShowRewardNotice(string text,bool isExperience)=>SetWorldNotice(rewardNotice.Add(text,isExperience,Environment.TickCount64),NoticeSource.Rewards,repeat:true);
    public void UpdatePickupMessage(RechargedWorldState world)
    {
        UpdateHarvestProgress(world.Harvest);
        var message=world.GatheringIssue??(world.ConfirmedHarvest is {} reward ? $"Gathered 1x {itemCatalog.Find(reward.Descriptor.ItemId)?.Name ?? "Unknown item"}" : world.ConfirmedPickup is {} pickup ? itemCatalog.PickupMessage(pickup) : world.PickupStatus);
        if(message==lastPickupMessage && ReferenceEquals(displayedHarvest,world.ConfirmedHarvest) && ReferenceEquals(displayedPickup,world.ConfirmedPickup))return;
        displayedHarvest=world.ConfirmedHarvest;displayedPickup=world.ConfirmedPickup;lastPickupMessage=message;
        if(world.GatheringIssue is null && message is not null && (world.ConfirmedHarvest is not null || world.ConfirmedPickup is not null))ShowRewardNotice(message,false);
        else SetWorldNotice(message,NoticeSource.Pickup);
    }
    public void UpdateWorldMessage(string? message,bool repeat=false)
        =>SetWorldNotice(message,NoticeSource.General,repeat:repeat);
    private void SetWorldNotice(string? message,NoticeSource source,bool pending=false,bool repeat=false)
    {
        // Clearing a finished action must not erase a newer, unrelated notice.
        if(message is null && source!=noticeSource)return;
        if(!repeat && source==noticeSource && message==lastWorldMessage && pending==noticePending)return;
        noticeSource=source;noticePending=pending;
        lastWorldMessage=message;worldMessage.Text=message;worldMessage.Hidden=string.IsNullOrEmpty(message);
        messageTimer?.Invalidate();messageTimer?.Dispose();messageTimer=null;
        if(!worldMessage.Hidden && !pending)
            messageTimer=NSTimer.CreateScheduledTimer(TimeSpan.FromSeconds(5),_=>{worldMessage.Hidden=true;SetNeedsLayout();});
        SetNeedsLayout();
    }
    private UIButton drawerClose=null!;
    private readonly ActionTitleLabel panelTitle = new(){Text="Inventory",Font=EoTypography.Body(18),TextColor=UIColor.FromRGB(245,225,178)};
    private readonly UILabel panelMessage = Text("Inventory is not available yet.",14);
    private readonly MovementJoystick joystick;
    private readonly List<UIImage> images = [];
    private readonly InventoryGridView inventory;
    private WorldAttributes? attributes;
    public void UpdateAttributes(WorldAttributes? value)
    {attributes=value;stats.Update(currentPlayer,currentInventory,experience?.Total,attributes);}
    private string? lastTrainingStatus;
    private bool lastTrainingPending;
    public void UpdateTraining(int? level,WorldPointBalances? points,Func<CharacterAttribute,bool>? canSpend,string? status=null,bool pending=false,Func<CharacterAttribute,bool>? available=null)
    {
        stats.UpdateProgression(level??(experience is null?null:WorldLevelProgress.FromTotal(experience.Total).Level),points,canSpend,available);
        if(status!=lastTrainingStatus || pending!=lastTrainingPending)
        {
            lastTrainingStatus=status;lastTrainingPending=pending;
            SetWorldNotice(status,NoticeSource.Training,pending);
        }
        if(unspentStatPoints==points?.StatPoints)return;
        unspentStatPoints=points?.StatPoints;
        statPointBorder.Hidden=unspentStatPoints is not >0;
        RefreshStatPointPulse();
        RefreshStatPointAccessibility();
    }
    private int? unspentStatPoints;
    private readonly AttentionBorder statPointBorder=new();
    private readonly List<NSObject> presentationObservers=[];
    private bool statPointPulsing;
    private NSTimer? statPointFlashTimer;
    private bool statPointBright=true;
    private long statPointPulseStarted;
    private void RefreshStatPointPulse()=>SetStatPointPulse(Window is not null && (!statPointBorder.Hidden || !collectionBorder.Hidden) && !sceneLocked
        && UIApplication.SharedApplication.ApplicationState==UIApplicationState.Active && !UIAccessibility.IsReduceMotionEnabled);
    private void SetStatPointPulse(bool enabled)
    {
        if(statPointPulsing==enabled)return;
        statPointPulsing=enabled;
        statPointFlashTimer?.Invalidate();statPointFlashTimer?.Dispose();statPointFlashTimer=null;
        statPointPulseStarted=Environment.TickCount64;statPointBright=true;ApplyStatFlash();
        if(!enabled)return;
        // Desktop XNAButton swaps its out/over sprite every 500 ms. Share one
        // common-mode clock so all triangles and the navigation outline agree,
        // including while a finger is scrolling or holding movement.
        statPointFlashTimer=NSTimer.CreateTimer(.5,true,_=>
        {statPointBright=((Environment.TickCount64-statPointPulseStarted)/500)%2==0;ApplyStatFlash();});
        NSRunLoop.Main.AddTimer(statPointFlashTimer,NSRunLoopMode.Common);
    }
    private void ApplyStatFlash()
    {
        statPointBorder.Alpha=collectionBorder.Alpha=auctionCollectionBorder.Alpha=statPointBright?1:.15f;
#if !MACCATALYST
        auctionView?.SetAttentionBrightness(statPointBright?1:.15f);
#endif
        stats.SetStatFlash(statPointBright);
    }
    private void RefreshStatPointAccessibility()
    {
        if(tabs.Subviews.OfType<UIButton>().FirstOrDefault(b=>b.AccessibilityIdentifier=="hud-stats") is not {} button)return;
        var state=button.Selected?"Open":"Closed";
        button.AccessibilityValue=unspentStatPoints is >0?$"{state} · {unspentStatPoints} unspent stat points":state;
    }
    private readonly CharacterStatsView stats=new();
    private WorldActor? currentPlayer;
    private string? selectedItem;
    private readonly UILabel weightLabel=Text("",13.75f);
    private WorldInventory? currentInventory;
    private bool inventoryUnsupported;
    private readonly ItemCatalog itemCatalog;
    private string selected = "Bag";
    // Menus always begin minimized; expansion is an explicit tap or preview option.
    #if MACCATALYST
    private bool expanded = true;
#else
    private bool expanded = false;
#endif
    private readonly DesktopWoodFrame screenWood,controlWood;
    private readonly UIView decorativeFooter;
    private UIImage inventoryGlyph=null!;
    private readonly Action<int> move;
    public GameHudView(string assetRoot, Action<int> move, Action close)
    {
        this.move = move;
        AccessibilityViewIsModal=true;
        drawer.AccessibilityIdentifier="hud-drawer";
        itemCatalog=ClientAssets.For(assetRoot).Store.Items;
#if MACCATALYST
        decorativeFooter=new UIView{Hidden=true};
#else
        decorativeFooter=new DecorativeSwordFooter(assetRoot);
#endif
        questCatalog=ClientAssets.For(assetRoot).Store.Quests;
        journal=new QuestJournalPanel(assetRoot,questCatalog,itemCatalog);
        journal.ActiveRequested+=()=>{StopControls();QuestJournalRequested?.Invoke();};
        journal.HistoryRequested+=()=>{StopControls();QuestHistoryRequested?.Invoke();};
        journal.AbandonRequested+=(id,state)=>{StopControls();QuestAbandonRequested?.Invoke(id,state);};
        playerOptions=new PlayerOptionsView(assetRoot);
        questDialogue=new QuestDialogueView(assetRoot){Frame=Bounds,AutoresizingMask=UIViewAutoresizing.FlexibleWidth|UIViewAutoresizing.FlexibleHeight};
        questDialogue.Reply+=id=>QuestReplyRequested?.Invoke(id);questDialogue.QuestSelected+=id=>QuestSelectionRequested?.Invoke(id);questDialogue.Dismissed+=()=>DialogueDismissed?.Invoke();
        AddSubview(questDialogue);
        questClasses=new ClassResetView(assetRoot,"quest-class");AddSubview(questClasses);
        ConfigureBank(assetRoot);
        transportView=new TransportView(assetRoot){Frame=Bounds,AutoresizingMask=UIViewAutoresizing.FlexibleWidth|UIViewAutoresizing.FlexibleHeight};
        transportView.TravelRequested+=(value,index)=>TravelRequested?.Invoke(value,index);
        transportView.Dismissed+=()=>TransportDismissed?.Invoke();AddSubview(transportView);
        shopView=new ShopView(assetRoot,itemCatalog){Frame=Bounds,AutoresizingMask=UIViewAutoresizing.FlexibleWidth|UIViewAutoresizing.FlexibleHeight};
        shopView.CraftRequested+=index=>ShopCraftRequested?.Invoke(index);
        shopView.TradeRequested+=(buy,item,amount)=>ShopTradeRequested?.Invoke(buy,item,amount);
        shopView.Dismissed+=()=>ShopDismissed?.Invoke();AddSubview(shopView);
        playerOptions.InspectRequested+=InspectPlayer;
        characterDetails=new CharacterDetailsView(assetRoot,itemCatalog);
        characterDetails.CanUnequip=(slot,item)=>inspectedActor is null && !equipmentPending && CanUnequipItem?.Invoke(slot,item)==true;
        characterDetails.UnequipRequested+=(slot,item)=>{StopControls();UnequipRequested?.Invoke(slot,item);};
        characterDetails.CloseRequested+=ClosePaperdoll;
#if !MACCATALYST
        characterDetails.LoadoutsRequested+=OpenPhoneLoadouts;
#endif
        inventory=new InventoryGridView(assetRoot,itemCatalog){RearrangingEnabled=true,PagesEnabled=true};
        inventory.ItemActivated+=item=>
        {
#if MACCATALYST
            if(!tradeView.Hidden || !chestView.Hidden || !lockerView.Hidden || !auctionView.Hidden)return;
#endif
            StopControls();
            ActivateInventoryItem(item);
        };
        inventory.SelectionChanged+=(entry,value)=>{selectedDescriptor=entry.Descriptor;if(entry.Descriptor is {} selected)InventoryItemSelected?.Invoke(selected);selectedItem=(itemCatalog.Find(entry.ItemId)?.Cursed==true?"Cursed · ":"")+value;
#if MACCATALYST
            if(itemCatalog.BundleSummary(entry.ItemId) is {} contents)selectedItem+=" · "+contents;
#endif
            RefreshPanel();};
        equipWeapon=Button("Equip",()=>
        {
            if(selectedDescriptor is not {} item)return;
            StopControls();ActivateInventoryItem(item);
        });
        styleEquip=Button("Style",()=>{if(selectedDescriptor is {} item && CanStyleEquipItem?.Invoke(item)==true){StopControls();StyleEquipRequested?.Invoke(item);}});
        styleEquip.AccessibilityIdentifier="inventory-style-equip";styleEquip.AccessibilityLabel="Wear selected item as style";
        equipWeapon.AccessibilityIdentifier="inventory-equip";equipWeapon.AccessibilityLabel="Equip selected item";
        World.UserInteractionEnabled=true;
        World.IsAccessibilityElement=true;World.AccessibilityIdentifier="game-world";World.AccessibilityLabel="Game world";
        worldSpeech.Frame=World.Bounds;World.AddSubview(worldSpeech);
        var pinch=new UIPinchGestureRecognizer(g=>
        {
            if(g.State is UIGestureRecognizerState.Began or UIGestureRecognizerState.Changed)
            {
                zoom=WorldZoom.Clamp(zoom*(double)g.Scale);g.Scale=1;
                UpdateCameraDescription();ViewportChanged?.Invoke();
            }
        });
        World.AddGestureRecognizer(pinch);
        var pan=new UIPanGestureRecognizer(g=>
        {
            if(g.State is UIGestureRecognizerState.Began or UIGestureRecognizerState.Changed)
            {
                var delta=g.TranslationInView(World);var size=RenderSize;
                cameraPan.Drag((double)delta.X*size.Width/displayedScale/Math.Max(1,(double)World.Bounds.Width),
                    (double)delta.Y*size.Height/displayedScale/Math.Max(1,(double)World.Bounds.Height));
                g.SetTranslation(CGPoint.Empty,World);
                UpdateCameraDescription();ViewportChanged?.Invoke();
            }
        }){MaximumNumberOfTouches=1};
        World.AddGestureRecognizer(pan);
        UpdateCameraDescription();
        var tap=new UITapGestureRecognizer(t=>
        {
#if !MACCATALYST
            if(expanded){expanded=false;RefreshPanel();StopControls();return;}
#endif
            var p=t.LocationInView(World);WorldTapped?.Invoke((double)(p.X/World.Bounds.Width),(double)(p.Y/World.Bounds.Height));});
        tap.RequireGestureRecognizerToFail(pinch);tap.RequireGestureRecognizerToFail(pan);World.AddGestureRecognizer(tap);
        BackgroundColor = UIColor.FromRGB(112,80,39);
        var art = ClientAssets.For(assetRoot).Archive("gfx/gfx002.egf");
        var classicArt = ClientAssets.For(assetRoot).Archive(DesktopLoginArt.ArchiveFolder+"/gfx002.egf");
        UIImage Crop(int id,int x,int y,int width,int height)
        {
            var raster=(id is 1 or 28 or 50 or 51 ? classicArt : art).Bitmap(id); var pixels=new byte[width*height*4];
            for(int row=0;row<height;row++) Buffer.BlockCopy(raster.Rgba,((y+row)*raster.Width+x)*4,pixels,row*width*4,width*4);
            if(id==1)
                for(int i=0;i<pixels.Length;i+=4)if(pixels[i]==0&&pixels[i+1]==0&&pixels[i+2]==0)pixels[i+3]=0;
            if(id==17){var r=pixels[0];var g=pixels[1];var b=pixels[2];for(int i=0;i<pixels.Length;i+=4)if(Math.Abs(pixels[i]-r)<20&&Math.Abs(pixels[i+1]-g)<20&&Math.Abs(pixels[i+2]-b)<20)pixels[i+3]=0;}
            // EO UI sheets use cyan as their transparent key.
            for(int i=0;i<pixels.Length;i+=4)
                if(pixels[i]==0 && pixels[i+1]>=240 && pixels[i+2]>=240) pixels[i+3]=0;
            using var data=NSData.FromArray(WorldRenderer.Png(new Raster(width,height,pixels)));
            var image=UIImage.LoadFromData(data)!; images.Add(image); return image;
        }
        // Shared original blank board; keep natural grain scale across HUD surfaces.
        var wood=new DesktopLoginArt(assetRoot).WoodSurface();images.Add(wood);
        var hudArt=new DesktopHudArt(assetRoot);
        var listButtonArt=hudArt.Button();images.Add(listButtonArt);
        players=new PlayerListsView(assetRoot,listButtonArt);players.Selected+=InspectPlayer;players.ModeChanged+=RefreshPanel;players.RefreshRequested+=()=>OnlinePlayersRequested?.Invoke();
        mapOverview=new MapOverviewView(ClientAssets.For(assetRoot).Store.Npcs,listButtonArt,assetRoot){Hidden=true};
        mapOverview.ViewChanged+=()=>ViewportChanged?.Invoke();
        controls.BackgroundColor=UIColor.FromPatternImage(wood);
        BackgroundColor=UIColor.FromPatternImage(wood);
        foreach(var panel in new[]{tabs,drawer})
        { panel.BackgroundColor=UIColor.FromPatternImage(wood);WoodPanelStyle.Apply(panel); }
        // Preserve the desktop frame's corners and bevels around tiled original wood.
        var frame=new DesktopLoginArt(assetRoot).CleanPanel();
        images.Add(frame);
        foreach(var panel in new[]{drawer})
        {
            var backdrop=new UIImageView(frame) { Frame=panel.Bounds, AutoresizingMask=UIViewAutoresizing.FlexibleWidth|UIViewAutoresizing.FlexibleHeight, UserInteractionEnabled=false };
            backdrop.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;
            panel.AddSubview(backdrop);WoodPanelStyle.Apply(panel);
        }
        // Broad original panel grain: never tile an eight-pixel perimeter across the status area.
        headerWood.Image=new DesktopLoginArt(assetRoot).WoodBoard();images.Add(headerWood.Image!);
        headerWood.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;
        footerWood.Image=headerWood.Image;footerWood.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;
        // Status backing matches the recessed control-panel backing.
        // The outer timber cap, side rails and gameplay divider frame it.
        AddSubview(headerWood);AddSubview(footerWood);
        foreach(var v in new UIView[]{World,mapOverview,bars,drawer,controls,tabs}) AddSubview(v);
        // The original gameplay viewport border (gfx002/1) is transparent inside.
        var viewportFrame=Crop(1,0,54,640,256).CreateResizableImage(new UIEdgeInsets(0,10,1,10));
        images.Add(viewportFrame);worldBorder.Image=viewportFrame;
        worldBorder.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;
        InsertSubviewAbove(worldBorder,World);
        World.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;
        bars.Configure(Crop,assetRoot);
        experienceDetails.Hidden=true;experienceDetails.Lines=2;experienceDetails.TextAlignment=UITextAlignment.Center;
        experienceDetails.BackgroundColor=UIColor.FromRGB(48,36,20);
        experienceDetails.Layer.BorderColor=UIColor.FromRGB(164,123,53).CGColor;experienceDetails.Layer.BorderWidth=1;
        experienceDetails.AccessibilityIdentifier="hud-tnl-details";
#if MACCATALYST
        bars.ConfigureDesktopMeters(experienceDetails);
#else
        AddSubview(experienceDetails);
        bars.ExperienceTap.TouchUpInside+=(_,_)=>{StopControls();experienceDetails.Hidden=!experienceDetails.Hidden;BringSubviewToFront(experienceDetails);};
#endif
        var exit=Button("×",close); exit.AccessibilityLabel="Leave world";bars.AddSubview(exit);exit.Tag=99;
#if !MACCATALYST
        var exitWood=hudArt.ControlButton();images.Add(exitWood);
        exit.SetBackgroundImage(exitWood,UIControlState.Normal);exit.BackgroundColor=UIColor.Clear;exit.Layer.BorderWidth=0;
        exit.SetTitle(null,UIControlState.Normal);
        var returnArrow=PhoneHudArtwork.ReturnArrow();images.Add(returnArrow);
        exit.SetImage(returnArrow,UIControlState.Normal);exit.ImageView!.ContentMode=UIViewContentMode.Center;
        using var rail=Crop(1,100,0,440,8);
        statusDivider.Image=rail.CreateResizableImage(UIEdgeInsets.Zero,UIImageResizingMode.Tile);images.Add(statusDivider.Image);
        statusDivider.Layer.BorderWidth=.5f;statusDivider.Layer.BorderColor=UIColor.FromRGB(47,31,15).CGColor;
#endif
        stats.SetButtonArtwork(hudArt.Button());
        var statArrow=hudArt.StatIncrease(false);var statArrowBright=hudArt.StatIncrease(true);
        images.Add(statArrow);images.Add(statArrowBright);stats.SetIncreaseArtwork(statArrow,statArrowBright);
        stats.TrainingRequested+=stat=>{StopControls();StatTrainingRequested?.Invoke(stat);};
        stats.TrainingOpened+=()=>{StopControls();StatTrainingOpened?.Invoke();};
        var keyPanel=hudArt.ControlButton();
        images.Add(keyPanel);
        joystick=new MovementJoystick(UIColor.FromPatternImage(wood),keyPanel,direction=>{CancelTileSkillSelection();move(direction);});joystick.FaceRequested+=direction=>{CancelTileSkillSelection();FaceRequested?.Invoke(direction);};joystick.Released+=()=>{movementStanding=false;MovementReleased?.Invoke();};joystick.HeldSampled+=d=>MovementSampled?.Invoke(d);joystick.HoldChanged+=()=>{if(joystick.IsHeld)StopAttack();RefreshInputClock();};controls.AddSubview(joystick);
        joystick.MovementUnavailable+=()=>{if(!sceneLocked && canChangePosture && currentPlayer is {Sitting:true,Hp:>0})
            {movementStanding=true;SitRequested?.Invoke(false);if(!lastPosturePending)movementStanding=false;}};
        var attack=Button("Attack",()=>{});attack.Enabled=false;attack.AccessibilityLabel="Attack";controls.AddSubview(attack);attack.Tag=10;

#if DEBUG
        if(NSProcessInfo.ProcessInfo.Arguments.Contains("--hud-preview"))
        {
            var requests=0;attack.AccessibilityValue="0";
            AttackRequested+=()=>attack.AccessibilityValue=(++requests).ToString();
        }
#endif
        attack.TouchDown+=(_,_)=>BeginAttack(attack);
        attack.TouchUpInside+=(_,_)=>StopAttack();
        attack.TouchUpOutside+=(_,_)=>StopAttack();
        attack.TouchCancel+=(_,_)=>StopAttack();
        attack.TouchDragExit+=(_,_)=>StopAttack();
        foreach(var title in new[]{"Bag","Quests","Stats","Chat","Skills"})
        { var b=Button(title,()=>Select(title));b.AccessibilityIdentifier="hud-"+title.ToLowerInvariant();tabs.AddSubview(b); }
        var bagIcon=hudArt.InventoryIcon();images.Add(bagIcon);
        inventoryGlyph=bagIcon;
        var questImage=hudArt.QuestIcon();images.Add(questImage);
        var statsImage=hudArt.StatsIcon();images.Add(statsImage);
        var chatImage=hudArt.ChatIcon();var skillsImage=hudArt.SkillsIcon();images.Add(chatImage);images.Add(skillsImage);
        var icons=new[]{bagIcon,questImage,statsImage,chatImage,skillsImage};
        for(int i=0;i<5;i++)
        {
            var button=(UIButton)tabs.Subviews[i];
            var glyph=new UIImageView(icons[i]) { ContentMode=UIViewContentMode.ScaleAspectFit,UserInteractionEnabled=false,Tag=501 };
            glyph.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;
            button.AddSubview(glyph);

        }
        foreach(var (title,icon) in new[]{("Map",hudArt.MapIcon()),("More",hudArt.MoreIcon())})
        {
            images.Add(icon);var button=Button(title,()=>{if(title=="More")ShowMore();else Select(title);});button.AccessibilityIdentifier="hud-"+title.ToLowerInvariant();
            var glyph=new UIImageView(icon){ContentMode=UIViewContentMode.ScaleAspectFit,UserInteractionEnabled=false,Tag=501};
            glyph.Layer.MagnificationFilter=glyph.Layer.MinificationFilter=CoreAnimation.CALayer.FilterNearest;
            button.AddSubview(glyph);footerActions.AddSubview(button);
        }
        tabs.Subviews.OfType<UIButton>().Single(b=>b.AccessibilityIdentifier=="hud-stats").AddSubview(statPointBorder);
        presentationObservers.Add(UIApplication.Notifications.ObserveReduceMotionStatusDidChange((_,_)=>RefreshStatPointPulse()));
        presentationObservers.Add(UIApplication.Notifications.ObserveWillResignActive((_,_)=>{DismissAudio();moreMenu.Hide();SetStatPointPulse(false);}));
        presentationObservers.Add(UIApplication.Notifications.ObserveDidBecomeActive((_,_)=>RefreshStatPointPulse()));
        // Compact original combat glyph in a normal amber thumb button.
        sword.Image=hudArt.AttackIcon();images.Add(sword.Image);sword.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;
        attack.AddSubview(sword);
        paperdoll=Button("Paperdoll",()=>Select("Paperdoll"));paperdoll.AccessibilityIdentifier="hud-paperdoll";paperdoll.AccessibilityLabel="Paperdoll";controls.AddSubview(paperdoll);paperdoll.Tag=12;
        var dollImage=hudArt.PaperdollIcon();images.Add(dollImage);
        var dollIcon=new UIImageView(dollImage){ContentMode=UIViewContentMode.ScaleAspectFit,UserInteractionEnabled=false,Tag=501};
        dollIcon.Layer.MinificationFilter=dollIcon.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;paperdoll.AddSubview(dollIcon);
        sit=Button("Sit",()=>{if(!canChangePosture)return;StopControls();SitRequested?.Invoke(currentPlayer?.Sitting!=true);});
        sit.AccessibilityIdentifier="hud-sit";sit.AccessibilityLabel="Sit";
        sitGlyph=hudArt.PostureIcon(false);standGlyph=hudArt.PostureIcon(true);images.Add(sitGlyph);images.Add(standGlyph);
        postureGlyph.Image=sitGlyph;postureGlyph.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;
        postureGlyph.Layer.MinificationFilter=CoreAnimation.CALayer.FilterNearest;
        sit.SetTitle("",UIControlState.Normal);sit.AddSubview(postureGlyph);controls.AddSubview(sit);
        for(var slot=0;slot<quickCasts.Length;slot++)
        {
            var targetSlot=slot;var action=new QuickCastButton(slot);action.SetBackgroundImage(keyPanel,UIControlState.Normal);
            action.TouchUpInside+=(_,_)=>QuickCast(targetSlot);quickCasts[slot]=action;controls.AddSubview(action);
        }
        quickCastPlaceholder=hudArt.SkillsIcon();images.Add(quickCastPlaceholder);
        drawer.AddSubview(journal);drawer.AddSubview(characterDetails);drawer.AddSubview(players);
        panelMessage.AccessibilityIdentifier="inventory-selection";
        drawer.AddSubview(panelTitle);drawer.AddSubview(panelMessage);drawer.AddSubview(weightLabel);
        weightLabel.TextAlignment=UITextAlignment.Right;
        drawer.AddSubview(styleEquip);drawer.AddSubview(equipWeapon);drawer.AddSubview(stats);drawer.AddSubview(inventory);SetupChat(assetRoot);SetupSkills(assetRoot);
        drawer.AddSubview(stats.Summary);SetupInventoryPages(assetRoot);
        var buttonArt=hudArt.Button();
        drawerClose=WindowCloseButton.Create(keyPanel,"hud-panel-close","Close panel",()=>{expanded=false;CancelItemChoices();RefreshPanel();});
        drawer.AddSubview(drawerClose);
        styleEquip.SetBackgroundImage(buttonArt,UIControlState.Normal);styleEquip.BackgroundColor=UIColor.Clear;styleEquip.Layer.BorderWidth=0;
        images.Add(buttonArt);equipWeapon.SetBackgroundImage(buttonArt,UIControlState.Normal);equipWeapon.BackgroundColor=UIColor.Clear;equipWeapon.Layer.BorderWidth=0;
        foreach(var button in NavigationButtons.Concat(controls.Subviews.OfType<UIButton>()))
        { button.SetBackgroundImage(keyPanel,UIControlState.Normal);button.BackgroundColor=UIColor.Clear;button.Layer.BorderWidth=0; }
        foreach(var button in NavigationButtons.Concat(new[]{attack,paperdoll}))
        {
            button.AccessibilityLabel ??= button.CurrentTitle;
            button.SetTitle("",UIControlState.Normal);
            if(button.ImageView is {} icon)icon.Transform=CGAffineTransform.MakeScale(2,2);
        }

        AddSubview(decorativeFooter);
        AddSubview(footerActions);
        screenWood=new DesktopWoodFrame(assetRoot){RoundedTop=true,TopInset=8,CornerWidth=64,BlackOutlines=true};controlWood=new DesktopWoodFrame(assetRoot){BlackOutlines=true};
        AddSubview(screenWood);
#if !MACCATALYST
        AddSubview(statusDivider);
#endif
        controls.InsertSubview(controlWood,0);AddSubview(playerOptions);
        mapLoading.Hidden=true;mapLoading.TextAlignment=UITextAlignment.Center;
        mapLoading.BackgroundColor=UIColor.FromRGBA(35,25,15,240);
        mapLoading.Layer.BorderWidth=1;mapLoading.Layer.BorderColor=UIColor.FromRGB(173,132,63).CGColor;
        sceneCaption.Hidden=true;sceneCaption.AccessibilityIdentifier="cutscene-caption";sceneCaption.TextAlignment=UITextAlignment.Center;sceneCaption.BackgroundColor=UIColor.FromRGBA(35,25,15,240);sceneCaption.UserInteractionEnabled=false;AddSubview(sceneCaption);
        mapLoading.AccessibilityIdentifier="map-loading";AddSubview(mapLoading);
        mapName.Hidden=true;mapName.AccessibilityIdentifier="map-name-popup";mapName.TextAlignment=UITextAlignment.Center;
        mapName.UserInteractionEnabled=false;mapName.BackgroundColor=UIColor.FromRGBA(35,25,15,220);
        mapName.Layer.BorderWidth=1;mapName.Layer.BorderColor=UIColor.FromRGB(173,132,63).CGColor;
        AddSubview(mapName);
        worldMessage.Hidden=true;ConfigureWorldNotice(worldMessage,"hud-notice");AddSubview(worldMessage);
        SetupWorldFeedback();
        SetupTransfers(assetRoot);SetupLocker(assetRoot);SetupChest(assetRoot);SetupBoard(assetRoot);SetupWorldConfirmation(assetRoot);SetupSkillTrainer(assetRoot);SetupClassReset(assetRoot);SetupTextItem(assetRoot);SetupPartyInvitation();SetupPartyControls();SetupDocuments(assetRoot);SetupLookup(assetRoot);SetupLuckyCharm(assetRoot);SetupFrontItemUse();SetupTileSkills();SetupServerInformation();SetupAuction();SetupMore(assetRoot);SetupModals();
#if MACCATALYST
        SetupDesktopBoard(assetRoot);
#endif
        RefreshPanel();
    }
    private static UILabel Text(string value,nfloat size)=>new(){Text=value,TextColor=UIColor.FromRGB(240,225,180),Font=EoTypography.Body(size),Lines=0};
    private static UIButton Button(string title,Action action)
    {
        var b=new HudButton();b.SetTitle(title,UIControlState.Normal);b.SetTitleColor(UIColor.FromRGB(245,226,177),UIControlState.Normal);
        b.SetTitleColor(UIColor.FromRGB(139,127,100),UIControlState.Disabled);
        b.BackgroundColor=UIColor.FromRGBA(38,29,16,190);b.Layer.BorderWidth=1;b.Layer.BorderColor=UIColor.FromRGB(142,116,57).CGColor;
        EoTypography.StyleAction(b,16.5f);b.TouchUpInside+=(_,_)=>action();return b;
    }
    private double VisibleZoom=>MapRenderView is {} view?WorldZoom.Magnification(view):zoom;
    public double RenderScale=>WorldZoom.Scale(VisibleZoom,RenderSize.Width);
    public (int Width,int Height) RenderSize
    {
        get
        {
            // Both modes use the same density budget; zooming farther out never
            // creates a second renderer or an increasingly large framebuffer.
            var ratio=(double)World.Bounds.Height/Math.Max(1,(double)World.Bounds.Width);
            var width=Math.Min(WorldZoom.RasterWidth(VisibleZoom),(int)(1536/Math.Max(1,ratio)));
            return(width,Math.Clamp((int)(width*ratio),64,1536));
        }
    }
    public bool UpdateVitals(WorldActor? player)=>bars.UpdateVitals(player);
#if DEBUG
    internal int HudLayoutPasses {get;private set;}
    internal void SetVitalsPreviewDiagnostics(string value)=>bars.SetPreviewDiagnostics(value);
#endif
    public void Update(WorldActor? player,bool canMove,bool canAttack=true)
    {
        var postureChanged=currentPlayer?.Sitting!=player?.Sitting;
        var ownIdChanged=currentPlayer?.Id!=player?.Id;
        canChangePosture=!sceneLocked && canMove && player is {Hp:>0,Downed:false};
        if(player is {Sitting:false})movementStanding=false;
        currentPlayer=player;journal.UpdateCharacter(player?.Name,player?.Gender,questClass);stats.Update(player,currentInventory,experience?.Total,attributes);
        if(ownIdChanged)players.Update(nearbyActors,player?.Id);
        sit.Enabled=!sceneLocked && player is {Hp:>0,Downed:false};sit.Selected=false;
        if(postureChanged){var title=player?.Sitting==true?"Stand":"Sit";postureGlyph.Image=player?.Sitting==true?standGlyph:sitGlyph;sit.AccessibilityLabel=title;}
        sit.AccessibilityValue=player?.Sitting==true?"Sitting":"Standing";
        if(PaperdollOpen)RefreshPaperdoll();
        if(selected=="Stats")panelMessage.Text=player?.Name??"Character unavailable";

        UpdateVitals(player);
        joystick.Facing=player?.Direction;
        joystick.CanMove=!sceneLocked && canMove && player is {Sitting:false,Downed:false};
        if(controls.ViewWithTag(10) is UIButton attack)attack.Enabled=!sceneLocked && (canAttack || canChangePosture && player?.Sitting==true) && player is {Hp: >0,Downed:false};
    }


}
