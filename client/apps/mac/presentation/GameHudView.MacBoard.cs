#if MACCATALYST
using CoreGraphics;
using UIKit;
namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    private readonly UIImageView desktopChrome=new(){UserInteractionEnabled=false};
    private readonly List<(UIButton Button,CGRect Rect)> desktopTargets=[];
    private readonly UILabel pointerLabel=new(){Hidden=true,UserInteractionEnabled=false,
        Font=EoTypography.Body(13),TextColor=UIColor.FromRGB(250,230,170),
        BackgroundColor=UIColor.FromRGBA(33,27,18,220),TextAlignment=UITextAlignment.Center};
    internal Func<double,double,string?>? DescribePointer {get;set;}
    internal Action<double,double>? InspectPointer {get;set;}
    internal Func<int,bool>? SwitchOwnLoadout {set=>characterDetails.SwitchLoadout=value;}
    private string? lastLoadoutStatus;
    internal void UpdateLoadoutStatus(string? text)
    {
        if(lastLoadoutStatus==text)return;
        lastLoadoutStatus=text;
        if(text is not null && PaperdollOpen)characterDetails.SetStatus(text);
    }
    private string desktopAssetRoot=null!;
    private DesktopManual? desktopManual;
    private InventoryItemArt? desktopItemArt;
    private readonly UIView floatingHotkeys=new(){Hidden=true};
    private bool hotkeysOpen;
    private void ToggleDesktopHotkeys()
    {
        hotkeysOpen=!hotkeysOpen;
        foreach(var slot in quickCasts)
            (hotkeysOpen?floatingHotkeys:(UIView)skills).AddSubview(slot);
        skills.SetNeedsLayout();SetNeedsLayout();
    }
    private CGPoint? hoveredWorldPoint;
    private long nextPointerRefresh;
    private void SetupDesktopBoard(string root)
    {
        // Gfx002/1 is the full 640×480 frame shipped with Recharged 0.4.59.
        desktopAssetRoot=root;ShowQuestMarkers=DesktopInputSettings.Read(DesktopInputSettings.QuestMarkersKey);ShowMapShadows=DesktopInputSettings.Read(DesktopInputSettings.ShowShadowsKey);ApplyDesktopMapSettings();ApplyDesktopSpeechSettings();
        players.GroupSettingsRequested=()=>
        {
            if(desktopSocialWorld?.OpenGroupSettings()!=true)UpdateWorldMessage("Join a group to view group settings.");
        };
        skills.BindDesktopHotkeys(quickCasts);
        desktopItemArt=new InventoryItemArt(root,itemCatalog);
        skills.DesktopItemIcon=desktopItemArt.Get;
        SetupDesktopPaperdoll();
        SetupDesktopBagTip();
        inventory.DesktopItemDrop=(item,point)=>DropOnDesktopTransfer(item,point) || DropOnDesktopPaperdoll(item,point) || skills.BindDesktopItem(item,point);
        floatingHotkeys.AccessibilityIdentifier="desktop-hotkeys";
        AddSubviews(floatingHotkeys,hotkeyNotice);
        var frame=ClientAssets.For(root).Archive("gfx/gfx002.egf").Bitmap(1);
        using var data=Foundation.NSData.FromArray(Endless.Apple.World.WorldRenderer.Png(frame));
        desktopChrome.Image=UIImage.LoadFromData(data);
        images.Add(desktopChrome.Image!);
        desktopChrome.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;
        InsertSubview(desktopChrome,0);
        UIButton Target(string title,int x,int y,int w,int h,Action action)
        {
            var button=new HudButton {AccessibilityLabel=title,AccessibilityIdentifier="desktop-"+title.ToLowerInvariant().Replace(' ','-')};
            button.TouchUpInside+=(_,_)=>action();
            desktopTargets.Add((button,new CGRect(x,y,w,h)));
            InsertSubviewAbove(button,desktopChrome);
            return button;
        }
        Target("Fast travel",598,311,18,20,()=>
        {
            if(desktopSocialWorld?.OpenWaypoints()!=true)UpdateWorldMessage("Fast travel is currently unavailable.");
        });
        Target("Map",63,328,35,20,CycleDesktopMap);
        Target("Inventory",63,348,35,20,()=>Select("Bag"));
        Target("Skills",63,369,35,20,()=>Select("Skills"));
        Target("Quests",63,389,35,20,()=>Select("Quests"));
        Target("Chat",63,409,35,20,ShowChat);
        Target("Stats",63,429,35,20,()=>Select("Stats")).AddSubview(statPointBorder);
        Target("Party",590,388,36,20,()=>{players.SetPartyMode();SelectDesktopPlayers();});
        Target("Hotkeys",590,368,36,20,ToggleDesktopHotkeys);
        Target("Online players",590,348,36,20,()=>{players.SetMode(true);SelectDesktopPlayers();});
        Target("Paperdoll",590,408,36,20,()=>Select("Paperdoll"));
        Target("Options",590,428,36,20,ShowMore).AddSubview(collectionBorder);
        collectionBorder.AutoresizingMask=UIViewAutoresizing.FlexibleWidth|UIViewAutoresizing.FlexibleHeight;
        SetupDesktopComposer();
        ApplyDesktopChatSettings();
        var secondary=new UITapGestureRecognizer(g=>
        {
            var p=g.LocationInView(World);
            InspectPointer?.Invoke(p.X/World.Bounds.Width,p.Y/World.Bounds.Height);
        }){ButtonMaskRequired=UIEventButtonMask.Secondary};
        World.AddGestureRecognizer(secondary);
        World.AddGestureRecognizer(new UIHoverGestureRecognizer(g=>
        {
            if(g.State is UIGestureRecognizerState.Ended or UIGestureRecognizerState.Cancelled)
            {hoveredWorldPoint=null;pointerLabel.Hidden=desktopGridCursor.Hidden=true;return;}
            SetDesktopPointer(g.LocationInView(World));
        }));
        World.AddSubview(desktopGridCursor);World.AddSubview(pointerLabel);
        ApplyDesktopGridCursor();
        SetupDesktopCounters();
        SetupDesktopStatusWidget();
        SetupDesktopChannelShortcut(root);
        SetupDesktopQuestOffers();
    }
    internal void SetDesktopPointer(CGPoint point)
    {
        hoveredWorldPoint=point;RefreshDesktopPointer(true);
    }
    internal void RefreshDesktopPointer(bool pointerMoved=false)
    {
        if(hoveredWorldPoint is not {} p)return;
        if(sceneLocked || modals.AnyVisible || !mapOverview.Hidden || !World.Bounds.Contains(p) || World.Bounds.IsEmpty)
        {pointerLabel.Hidden=desktopGridCursor.Hidden=true;return;}
        var x=p.X/World.Bounds.Width;var y=p.Y/World.Bounds.Height;
        RefreshDesktopGridCursor(x,y);
        var now=Environment.TickCount64;
        if(!pointerMoved && now<nextPointerRefresh)return;
        nextPointerRefresh=now+100;
        var text=DescribePointer?.Invoke(x,y);
        if(!pointerMoved && pointerLabel.Text==text && pointerLabel.Hidden==string.IsNullOrEmpty(text))return;
        pointerLabel.Hidden=string.IsNullOrEmpty(text);
        if(pointerLabel.Hidden)return;
        pointerLabel.Text=text;
        var width=Math.Min(World.Bounds.Width,pointerLabel.SizeThatFits(World.Bounds.Size).Width+12);
        pointerLabel.Frame=new CGRect(Math.Clamp(p.X+10,0,World.Bounds.Width-width),
            Math.Clamp(p.Y+16,0,Math.Max(0,World.Bounds.Height-24)),width,24);
    }
    private void SelectDesktopPlayers(){selected="Players";expanded=true;RefreshPanel();}
    internal void UpdateGuildLookup(Endless.Apple.Protocol.RechargedWorldState world)
    {
        if(desktopManual is not {GuildVisible:true} manual)return;
        manual.UpdateLookup(world.GuildInformation,world.GuildLookupPending,world.GuildIssue,world.CanApplyToGuild,world.GuildApplicationStatus);
        manual.UpdateDeparture(world.GuildWelcome,world.OwnGuildTag,world.CanLeaveGuild,world.DepartureStatus,world.MustTransferBeforeLeaving);
        manual.UpdateDescription(world.GuildWelcome is not null && world.OwnGuildTag is not null,world.CanEditGuildDescription,world.DescriptionDraft,world.DescriptionStatus);
        manual.UpdateFormationWait(world.FormationWait);
        manual.UpdateFounder(world.OwnGuildTag is null?world.GuildWelcome:null,world.CanRegisterGuild,world.RegistrationQuote);
        manual.UpdateRanks(world.RanksDraft);manual.UpdateAssignment(world.CanAssignMemberRank);manual.UpdateOwnership(world.CanTransferGuildOwnership);manual.UpdateRemoval(world.CanRemoveGuildMember,world.Player?.Name);
        manual.UpdateBanner(world.CanEditGuildBanner);
        manual.UpdateDeposit(world.CanDepositGuildEons,world.OwnGuildTag is not null && world.Inventory is not null && !world.InventoryUnsupported?world.GuildWallet:null,world.GuildBankBalance);
    }
#if DEBUG
    internal async void ShowGlobalAgreementPreview()
    {
        OpenDesktopManual(desktopAssetRoot);
        await desktopManual!.VerifyGlobalAgreementPreview();
    }
    internal async void ShowManualNavigationPreview()
    {
        OpenDesktopManual(desktopAssetRoot);
        await desktopManual!.VerifyManualPreview();
    }
    internal void ShowGuildControlPreview()
    {
        ShowGuildProfilePreview(true);
        desktopManual!.UpdateDeparture(new(348,"Welcome"),"EOA",true,null);
        desktopManual.UpdateDescription(true,true,null,null);desktopManual.UpdateRanks(null);
        desktopManual.UpdateAssignment(true);desktopManual.UpdateOwnership(true);desktopManual.UpdateRemoval(true,"Preview");
        desktopManual.UpdateDeposit(true,4500,12000);desktopManual.UpdateBanner(true);desktopManual.VerifyGuildControls();
        Foundation.NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(350),_=>desktopManual?.VerifyBannerReview());
    }
    internal void ShowRemovalPreview()
    {
        ShowGuildProfilePreview(true);desktopManual?.UpdateDeparture(new(348,"Welcome"),"EOA",true,null);
        desktopManual?.UpdateDescription(true,true,null,null);desktopManual?.UpdateRanks(null);desktopManual?.UpdateOwnership(true);
        desktopManual?.UpdateRemoval(true,"Preview");
        Foundation.NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(350),_=>desktopManual?.PreviewNamedRemoval());
    }
    internal void ShowGuildDepositPreview()
    {
        ShowGuildMaster("Welcome");desktopManual?.UpdateDeparture(new(348,"Welcome"),"EOA",true,null);
        desktopManual?.UpdateDescription(true,true,null,null);desktopManual?.UpdateRanks(null);desktopManual?.UpdateDeposit(true,4500,12000);
        Foundation.NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(350),_=>{desktopManual?.ReviewDeposit();desktopManual?.VerifyDepositReview();});
    }
    internal void ShowOwnershipPreview()
    {
        ShowGuildProfilePreview(true);desktopManual?.UpdateDeparture(new(348,"Welcome"),"EOA",true,null);
        desktopManual?.UpdateDescription(true,true,null,null);desktopManual?.UpdateRanks(null);desktopManual?.UpdateOwnership(true);
        Foundation.NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(350),_=>{desktopManual?.ReviewOwnership();desktopManual?.VerifyOwnershipReview();});
    }
    internal void ShowFormationWaitPreview()
    {
        ShowGuildMaster("Welcome");
        desktopManual?.UpdateFormationWait(new("Seafarers",10,new[]{"Marin","Bay","Reed"}));
    }
    internal void ShowFounderPreview(bool confirm)
    {
        ShowGuildMaster("Welcome");var master=new Endless.Apple.Protocol.WorldGuildWelcome(348,"Welcome"){RegistrationFee=25000,RequiredMembers=10};
        desktopManual?.UpdateFounder(master,true,null);
        Foundation.NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(350),_=>
        {
            if(confirm)desktopManual?.UpdateFounder(master,false,new(master,"SEA","Seafarers","Ocean exploration"));
            else desktopManual?.ShowRegistrationForm();
            desktopManual?.VerifyFounderForm(confirm);
        });
    }
    internal void ShowGuildAssignmentPreview()
    {
        ShowGuildProfilePreview(true);desktopManual?.UpdateDeparture(new(348,"Welcome"),"EOA",true,null);
        desktopManual?.UpdateDescription(true,true,null,null);desktopManual?.UpdateRanks(null);desktopManual?.UpdateAssignment(true);
        Foundation.NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(350),_=>{desktopManual?.ReviewAssignment();desktopManual?.VerifyAssignmentReview();});
    }
    internal void ShowGuildRanksPreview()
    {
        ShowGuildMaster("Welcome");desktopManual?.UpdateDeparture(new(348,"Welcome"),"EOA",true,null);
        desktopManual?.UpdateDescription(true,true,null,null);
        desktopManual?.UpdateRanks(new("EOA",new[]{"Captain","Navigator","","Scout","","","","","Recruit"}));
        Foundation.NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(350),_=>desktopManual?.VerifyRanksPreview());
    }
    internal void ShowGuildDescriptionPreview()
    {
        ShowGuildMaster("Welcome");
        desktopManual?.UpdateDeparture(new(348,"Welcome"),"EOA",true,null);
        Foundation.NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(350),_=>
        {
            desktopManual?.UpdateDescription(true,true,new("EOA","An ocean exploration guild."),null);
            desktopManual?.VerifyDescriptionReview();
        });
    }
    internal void ShowGuildDeparturePreview(bool founder=false)
    {
        ShowGuildMaster("Welcome");
        desktopManual?.UpdateDeparture(new(348,"Welcome"),"EOA",!founder,null,founder);
        Foundation.NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(350),_=>{desktopManual?.ReviewDeparture();desktopManual?.VerifyDepartureReview(founder);});
    }
    internal void ShowGuildRecruitmentPreview()
    {
        ShowGuildProfilePreview(true);
        Foundation.NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(350),_=>{desktopManual?.ReviewRecruitment();desktopManual?.VerifyRecruitmentReview();});
    }
    internal void ShowGuildProfilePreview(bool members=false)
    {
        ShowGuildMaster("Welcome");
        desktopManual?.UpdateLookup(new("EOA","Explorers","An ocean exploration guild.")
            {Founder="Marin",Since="2026-09-12",Level=3,LevelProgress=45200,BankRating=2,Banner=new(0,0,0),
                Ranks=[new(1,"captain"),new(2,"navigator"),new(4,"scout")],
                Members=members?[new("Marin","captain",0){RankPosition=1},new("Reed","navigator",1){RankPosition=2},new("Bay","scout",4){RankPosition=4}]:null},false,null,members);
        Foundation.NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(200),_=>desktopManual?.VerifyNativeGuildProfile());
    }
#endif
    internal void ShowGuildMaster(string text)=>OpenDesktopManual(desktopAssetRoot,text);
    internal void CloseGuildMasterView()=>desktopManual?.CloseGuildFromServer();
    private void OpenDesktopManual(string root,string? guildText=null)
    {
        if(desktopManual is null)
        {
            desktopManual=new DesktopManual(root,dialogs){LookupGuild=tag=>desktopSocialWorld?.RequestGuildInformation(tag)==true,
                BeginRegistration=draft=>desktopSocialWorld?.BeginRegistration(draft)==true,
                DecideRegistration=(draft,pay)=>desktopSocialWorld?.DecideRegistration(draft,pay)==true,
                RemoveMember=(profile,name)=>desktopSocialWorld?.RequestGuildRemoval(profile,name)==true,
                SaveBanner=(profile,banner)=>desktopSocialWorld?.RequestGuildBanner(profile,banner)==true,
                DepositEons=(master,tag,amount,wallet)=>desktopSocialWorld?.RequestGuildDeposit(master,tag,amount,wallet)==true,
                TransferOwnership=(master,tag,name)=>desktopSocialWorld?.RequestGuildOwnershipTransfer(master,tag,name)==true,
                CanAssignRank=(profile,name,rank)=>desktopSocialWorld?.CanAssignRankTo(profile,name,rank)!=false,
                AssignRank=(profile,name,rank)=>desktopSocialWorld?.RequestMemberRank(profile,name,rank)==true,
                RequestRanks=()=>desktopSocialWorld?.RequestGuildRanks()==true,
                SaveRanks=(draft,titles)=>desktopSocialWorld?.SaveGuildRanks(draft,titles)==true,
                CancelRanks=draft=>desktopSocialWorld?.CancelGuildRanks(draft),
                RequestDescription=()=>desktopSocialWorld?.RequestGuildDescription()==true,
                CancelDescription=draft=>desktopSocialWorld?.CancelGuildDescription(draft),
                SaveDescription=(draft,text)=>desktopSocialWorld?.SaveGuildDescription(draft,text)==true,
                LeaveGuild=(master,tag)=>desktopSocialWorld?.RequestGuildDeparture(master,tag)==true,
                ApplyToGuild=(profile,recruiter)=>desktopSocialWorld?.RequestGuildRecruitment(profile,recruiter)==true,
                LoadMembers=()=>desktopSocialWorld?.RequestGuildMembers()==true,GuildClosed=()=>desktopSocialWorld?.CloseGuildMaster()};
            AddSubview(desktopManual);
            modals.Register(desktopManual,HudModalBehavior.CancelChoice|HudModalBehavior.SceneLock,desktopManual.Hide);
        }
        PrepareModal();desktopManual.Frame=Bounds;desktopManual.Show(guildText);BringSubviewToFront(desktopManual);
    }
    private (nfloat WorldBottom,nfloat PanelBottom,nfloat PanelLeft,nfloat PanelWidth)
        LayoutDesktopBoard(nfloat top,nfloat bottom,nfloat width)
    {
        var sx=width/640;
        var sy=(bottom-top)/480;
        var panelLeft=100*sx;
        var panelWidth=485*sx;
        desktopChrome.Frame=new CGRect(0,top,width,bottom-top);
        desktopStatusWidget.Frame=new CGRect(550*sx,top+455*sy,82*sx,18*sy);
        floatingHotkeys.Hidden=!hotkeysOpen || sceneLocked || modals.AnyVisible || audioOptions is not null;
        if(!floatingHotkeys.Hidden)
        {
            var barWidth=Math.Min(480,width*.66);
            floatingHotkeys.Frame=new CGRect((width-barWidth)/2,top+309*sy-72,barWidth,68);
            for(var i=0;i<quickCasts.Length;i++)
                quickCasts[i].Frame=DesktopHotkeys.Frame(i,(nfloat)barWidth,0);
        }
        hotkeyNotice.Frame=new CGRect(20*sx,top+24+20*sy,Math.Min(260,width-40*sx),34);
        desktopComposer.Frame=new CGRect(20*sx,top+309*sy,558*sx,18*sy);
        desktopComposer.Hidden=sceneLocked;
        foreach(var (button,rect) in desktopTargets)
        {
            button.Frame=new CGRect(rect.X*sx,top+rect.Y*sy,rect.Width*sx,rect.Height*sy);
            button.Hidden=sceneLocked;
        }
        collectionBorder.Frame=collectionBorder.Superview!.Bounds;
        bars.Frame=new CGRect(0,top,width,24);bars.SetNeedsLayout();
        UpdateChatPresentation();
        headerWood.Hidden=footerWood.Hidden=worldBorder.Hidden=screenWood.Hidden=true;
        tabs.Hidden=footerActions.Hidden=controls.Hidden=decorativeFooter.Hidden=true;
        if(desktopManual is not null)desktopManual.Frame=Bounds;
        if(social is not null)social.Frame=Bounds;
        return (top+309*sy,top+451*sy,panelLeft,panelWidth);
    }
}
#endif
