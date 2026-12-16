namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    private HudMoreMenu moreMenu=null!;
#if !MACCATALYST
    private ServerInformationView appInformation=null!;
    private readonly UIKit.UIControl playersOverlayDismiss=new(){Hidden=true};
#endif
    private readonly AttentionBorder collectionBorder=new(),auctionCollectionBorder=new();
    private void UpdateCollectionAttention(bool available)
    {
        if(collectionBorder.Superview is null && NavigationButtons.FirstOrDefault(b=>b.AccessibilityIdentifier=="hud-more") is {} button)
        {button.AddSubview(collectionBorder);collectionBorder.Frame=button.Bounds;collectionBorder.AutoresizingMask=UIKit.UIViewAutoresizing.FlexibleWidth|UIKit.UIViewAutoresizing.FlexibleHeight;}
        if(auctionCollectionBorder.Superview is null && moreMenu.ActionButton("more-auction") is {} auction)
        {auction.AddSubview(auctionCollectionBorder);auctionCollectionBorder.Frame=auction.Bounds;auctionCollectionBorder.AutoresizingMask=UIKit.UIViewAutoresizing.FlexibleWidth|UIKit.UIViewAutoresizing.FlexibleHeight;}
        var changed=collectionBorder.Hidden==available || auctionCollectionBorder.Hidden==available;
        collectionBorder.Hidden=auctionCollectionBorder.Hidden=!available;
        if(!changed)return;
        RefreshStatPointPulse();RefreshMoreButton();
        if(moreMenu.ActionButton("more-auction") is {} target)target.AccessibilityValue=available?"Items available to collect":"";
    }
    public Func<bool>? BankViewRequested {get;set;}
    private void OpenRemoteBank()
    {
        DismissChatKeyboard();PrepareModal();CancelItemChoices();
        if(BankViewRequested?.Invoke()!=true)UpdateWorldMessage("Bank view unavailable. Finish the current action and try again.");
    }
    public Func<bool>? WorldRefreshRequested {get;set;}
    public Func<int>? WorldRefreshCooldownRemaining {get;set;}
    private void RequestManualRefresh()
    {
        var accepted=WorldRefreshRequested?.Invoke()==true;
        UpdateWorldMessage(accepted?"World refresh requested.":"Wait until the current action finishes. World refresh is limited to once every 10 seconds.");
        UpdateRefreshCooldown();
    }
    private void UpdateRefreshCooldown()
    {
        if(moreMenu?.ActionButton("more-world-refresh") is HudButton button)
            button.SetCooldown(WorldRefreshCooldownRemaining?.Invoke()??0,Endless.Apple.Protocol.RechargedWorldState.WorldRefreshCooldownMilliseconds);
    }
    private void SetupMore(string root)
    {
#if !MACCATALYST
        playersOverlayDismiss.TouchUpInside+=(_,_)=>{expanded=false;RefreshPanel();};
        AddSubview(playersOverlayDismiss);
#endif
        var control=new DesktopHudArt(root).ControlButton();images.Add(control);
        moreMenu=new(worldChoiceWood,worldChoiceButton,control,[
            new("more-auction","Auction Market",OpenAuction),
#if !MACCATALYST
            new("phone-waypoints","Fast travel",OpenPhoneWaypoints),
            new("phone-events","Event schedule",OpenPhoneEvents),
#endif
            new("more-bank","Bank",OpenRemoteBank),
            new("more-item-lookup","Item lookup",()=>OpenLookup(false)),
            new("more-world-refresh","Refresh world",RequestManualRefresh,KeepOpen:true),
#if MACCATALYST
            new("more-range","Nearby coordinates",()=>OpenLookup(true)),
            new("desktop-channels","Channels",OpenDesktopChannels),
            new(DesktopInputSettings.WhisperReceptionKey,"Hear whispers",ChangeDesktopWhisperReception,KeepOpen:true),
            new(DesktopInputSettings.ShowAllDropsKey,"Other players’ drop notices",()=>ToggleDesktopPreference(DesktopInputSettings.ShowAllDropsKey),KeepOpen:true),
            new(DesktopInputSettings.SystemToLocalKey,"System notices in Local",()=>ToggleDesktopPreference(DesktopInputSettings.SystemToLocalKey),KeepOpen:true),
            new(DesktopInputSettings.NpcSpeechLogKey,"NPC speech in Local",()=>ToggleDesktopPreference(DesktopInputSettings.NpcSpeechLogKey),KeepOpen:true),
            new(DesktopInputSettings.DialogLanguageKey,"Game text language",CycleDesktopDialogLanguage,KeepOpen:true),
            new(DesktopInputSettings.ChatFilterKey,"Chat filter",CycleDesktopChatFilter,KeepOpen:true),
            new(DesktopInputSettings.ChatTimestampsKey,"Chat timestamps",()=>ToggleDesktopPreference(DesktopInputSettings.ChatTimestampsKey),KeepOpen:true),
            new(DesktopInputSettings.ChatTranscriptKey,"Save local chat transcript",()=>ToggleDesktopPreference(DesktopInputSettings.ChatTranscriptKey),
                "Includes whispers while enabled. Saved on this Mac.",KeepOpen:true),
            new(DesktopInputSettings.ExperienceDisplayKey,"Experience display",ChangeDesktopExperienceDisplay,KeepOpen:true),
            new(DesktopInputSettings.StatusWidgetKey,"Status display",CycleDesktopStatusWidget,KeepOpen:true),
            new("desktop-status-reset","Reset session timer",ResetDesktopStatusTimer,KeepOpen:true),
            new("desktop-toggle-vitals","Toggle all vital readouts",ToggleDesktopMeters,KeepOpen:true),
            ..DesktopInputSettings.MeterOptions.Select((option,index)=>
                new HudMenuAction(option.Key,option.Label,()=>CycleDesktopMeter(index),KeepOpen:true)),
            new("desktop-social","Friends and ignore",OpenDesktopSocial),
            new(DesktopInputSettings.InteractionKey,"Incoming interactions",()=>ToggleDesktopPreference(DesktopInputSettings.InteractionKey),
                "Show incoming trade and party invitations.",KeepOpen:true),
            new("desktop-screenshot","Save screenshot",SaveDesktopScreenshot),
            new(DesktopInputSettings.PrintScreenKey,"Print Screen shortcut",()=>ToggleDesktopPreference(DesktopInputSettings.PrintScreenKey),KeepOpen:true),
            new(DesktopInputSettings.HotkeyNotificationsKey,"Hotkey notifications",()=>ToggleDesktopPreference(DesktopInputSettings.HotkeyNotificationsKey),KeepOpen:true),
            new(DesktopInputSettings.BalloonsKey,"Speech balloons",()=>ToggleDesktopPreference(DesktopInputSettings.BalloonsKey),KeepOpen:true),
            new(DesktopInputSettings.BalloonNamesKey,"Balloon speaker names",()=>ToggleDesktopPreference(DesktopInputSettings.BalloonNamesKey),KeepOpen:true),
            ..DesktopInputSettings.BalloonColors.Select((option,index)=>
                new HudMenuAction(option.Key,option.Label,()=>CycleDesktopBalloonColor(index),KeepOpen:true)),
            new("desktop-manual","Game manual",()=>OpenDesktopManual(root)),
            new("desktop-rest","Sit / Stand",()=>{if(sit.Enabled)sit.SendActionForControlEvents(UIKit.UIControlEvent.TouchUpInside);}),
            new(DesktopInputSettings.ShowFpsKey,"Show FPS",()=>ToggleDesktopCounter(DesktopInputSettings.ShowFpsKey),KeepOpen:true),
            new(DesktopInputSettings.ShowBandwidthKey,"Show bandwidth",()=>ToggleDesktopCounter(DesktopInputSettings.ShowBandwidthKey),KeepOpen:true),
            new(DesktopInputSettings.AutoInventoryKey,"Open inventory with paperdoll",()=>ToggleDesktopPreference(DesktopInputSettings.AutoInventoryKey),KeepOpen:true),
            new(DesktopInputSettings.ShowShadowsKey,"Show shadows",()=>ToggleDesktopPreference(DesktopInputSettings.ShowShadowsKey),KeepOpen:true),
            new(DesktopInputSettings.WeatherDetailKey,"Weather detail",CycleDesktopWeatherDetail,KeepOpen:true),
            new(DesktopInputSettings.QuestMarkersKey,"Quest markers",()=>ToggleDesktopPreference(DesktopInputSettings.QuestMarkersKey),KeepOpen:true),
            new(DesktopInputSettings.MapModeKey,"Map button",ChangeDesktopMapMode,KeepOpen:true),
            new(DesktopInputSettings.RadarCornerKey,"Radar position",ChangeRadarCorner,KeepOpen:true),
            new(DesktopInputSettings.RadarCoordsKey,"Radar coordinates",ToggleRadarCoordinates,KeepOpen:true),
            new(DesktopInputSettings.CraftWarningsKey,"Craft warnings",()=>ToggleDesktopPreference(DesktopInputSettings.CraftWarningsKey),KeepOpen:true),
            new(DesktopInputSettings.ElementalIconsKey,"Elemental icons",()=>ToggleDesktopPreference(DesktopInputSettings.ElementalIconsKey),KeepOpen:true),
            new(DesktopInputSettings.ExtendedItemTooltipsKey,"Extended item tooltips",()=>ToggleDesktopPreference(DesktopInputSettings.ExtendedItemTooltipsKey),KeepOpen:true),
            new(DesktopInputSettings.GridCursorKey,"Tile cursor",()=>ToggleDesktopPreference(DesktopInputSettings.GridCursorKey),KeepOpen:true),
            new(DesktopInputSettings.MapGridKey,"Map tile grid",()=>ToggleDesktopMapSetting(DesktopInputSettings.MapGridKey),KeepOpen:true),
            new(DesktopInputSettings.MapIconsKey,"Map icon artwork",()=>ToggleDesktopMapSetting(DesktopInputSettings.MapIconsKey),KeepOpen:true),
            new(DesktopInputSettings.GhostableNpcsKey,"Ghostable NPCs",()=>ToggleDesktopPreference(DesktopInputSettings.GhostableNpcsKey),KeepOpen:true),
            new("desktop-wasd","WASD movement",()=>ToggleDesktopInput(DesktopInputSettings.WasdKey),KeepOpen:true),
            new("desktop-click-walk","Mouse pathfinding",()=>ToggleDesktopInput(DesktopInputSettings.ClickWalkKey),KeepOpen:true),
            new("desktop-click-attack","Mouse close attack",()=>ToggleDesktopInput(DesktopInputSettings.ClickAttackKey),KeepOpen:true),
#endif
            new("more-players","Players",
#if MACCATALYST
                ()=>Select("Players")),
#else
                ()=>{PrepareModal();CancelItemChoices();selected="Players";expanded=true;RefreshPanel();SetNeedsLayout();}),
#endif
#if !MACCATALYST
            new("more-player-safety","Player safety",OpenPhonePlayerSafety),
            new("more-privacy","Privacy & licenses",()=>ShowModal(appInformation,()=>AppInformation.Show(appInformation))),
#endif
            new("hud-audio","Audio",()=>ShowAudio(root))
        ]);
#if !MACCATALYST
        AddSubview(appInformation=new(worldChoiceWood,worldChoiceButton)
        {
            Frame=Bounds,
            AutoresizingMask=UIKit.UIViewAutoresizing.FlexibleWidth|UIKit.UIViewAutoresizing.FlexibleHeight
        });
#endif
        moreMenu.UpdateActions=UpdateRefreshCooldown;
        moreMenu.Closed+=RefreshMoreButton;AddSubview(moreMenu);
    }
    private void ShowMore()
    {
        if(sceneLocked)return;
        if(!moreMenu.Hidden){moreMenu.Hide();return;}
        PrepareModal();DismissEmotes();CancelItemChoices();DismissAudio();
#if MACCATALYST
        UpdateDesktopInputLabels();
#endif
        moreMenu.Show();RefreshMoreButton();BringSubviewToFront(moreMenu);
    }
    private void RefreshMoreButton()
    {
        var button=NavigationButtons.FirstOrDefault(button=>button.AccessibilityIdentifier=="hud-more");
        if(button is null)return;
        button.Selected=!moreMenu.Hidden;button.AccessibilityValue=(button.Selected?"Open":"Closed")+(collectionBorder.Hidden?"":" · Items available to collect");
    }
}
