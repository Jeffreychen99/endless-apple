#if MACCATALYST
using Foundation;
using Endless.Apple.Protocol;
using Endless.Apple.World;
using UIKit;
namespace Endless.Apple.iOS;

internal static class DesktopInputSettings
{
    internal const string WasdKey="desktop-wasd",ClickWalkKey="desktop-click-walk",ClickAttackKey="desktop-click-attack",ShowFpsKey="desktop-show-fps",ShowBandwidthKey="desktop-show-bandwidth";
    internal const string MapGridKey="desktop-map-grid",MapIconsKey="desktop-map-icons";
    internal const string BalloonsKey="desktop-balloons",BalloonNamesKey="desktop-balloon-names",PrintScreenKey="desktop-print-screen";
    internal const string HotkeyNotificationsKey="desktop-hotkey-notifications";
    internal const string AutoInventoryKey="desktop-paperdoll-inventory";
    internal const string QuestMarkersKey="desktop-quest-markers",ShowShadowsKey="desktop-show-shadows";
    internal const string WeatherDetailKey="desktop-weather-detail";
    internal static readonly string[] WeatherDetailLabels=["Low","Medium","Good","Best"];
    internal static int WeatherDetail=>ReadChoice(WeatherDetailKey,WeatherDetailLabels.Length,3);
    internal const string WhisperReceptionKey="desktop-hear-whispers";
    internal const string InteractionKey="desktop-incoming-interactions";
    internal const string GhostableNpcsKey="desktop-ghostable-npcs";
    internal const string CraftWarningsKey="desktop-craft-warnings";
    internal const string ElementalIconsKey="desktop-elemental-icons";
    internal const string ExtendedItemTooltipsKey="desktop-extended-item-tooltips";
    internal const string GridCursorKey="desktop-grid-cursor";
    internal const string NpcSpeechLogKey="desktop-npc-speech-log",ChatTimestampsKey="desktop-chat-timestamps";
    internal const string DialogLanguageKey="desktop-dialog-language";
    internal static readonly string[] DialogLanguages=["English","Nederlands","Svenska","Português"];
    internal static int DialogLanguage=>ReadChoice(DialogLanguageKey,DialogLanguages.Length,0);
    internal const string ChatFilterKey="desktop-chat-filter";
    internal static int ChatFilterChoice=>ReadChoice(ChatFilterKey,3,1);
    internal const string ChatTranscriptKey="desktop-chat-transcript";
    internal const string SystemToLocalKey="desktop-system-notices-in-local";
    internal const string ShowAllDropsKey="desktop-show-all-drop-notices";
    internal const string StatusWidgetKey="desktop-status-widget";
    internal const string AlwaysShowVitalsKey="desktop-always-show-vitals";
    internal static readonly (string Key,string Label)[] MeterOptions=
        [("desktop-dropbar-hp","Health readout"),("desktop-dropbar-tp","TP readout"),
         ("desktop-dropbar-sp","Stamina readout"),("desktop-dropbar-exp","XP readout")];
    internal static int MeterMode(int index)=>ReadChoice(MeterOptions[index].Key,3,Read(AlwaysShowVitalsKey)?2:1);
    internal static readonly (string Key,string Label,DesktopSpeechName Default)[] BalloonColors=
        [("desktop-balloon-player-color","Player name color",DesktopSpeechName.Player),
         ("desktop-balloon-npc-color","NPC name color",DesktopSpeechName.Npc),
         ("desktop-balloon-group-color","Group name color",DesktopSpeechName.Party)];
    internal static readonly string[] BalloonColorNames=["Dark","Red","Green","Blue","Purple","Teal","Gold"];
    internal static DesktopSpeechName BalloonColor(int index)
    {
        var option=BalloonColors[index];
        return (DesktopSpeechName)ReadChoice(option.Key,BalloonColorNames.Length,(int)option.Default);
    }
    internal const string ExperienceDisplayKey="desktop-experience-display";
    internal static WhisperReception Whispers=>(WhisperReception)ReadChoice(WhisperReceptionKey,3,2);
    internal const string MapModeKey="desktop-map-mode",RadarCornerKey="desktop-radar-corner",RadarCoordsKey="desktop-radar-coordinates";
    internal static int ReadChoice(string key,int count,int fallback)
    {
        var store=NSUserDefaults.StandardUserDefaults;
        if(store[key] is null)return fallback;
        var value=store.IntForKey(key);
        return value>=0 && value<count?(int)value:fallback;
    }
    internal static int CycleChoice(string key,int count,int fallback)
    {
        int value=(ReadChoice(key,count,fallback)+1)%count;
        NSUserDefaults.StandardUserDefaults.SetInt(value,key);return value;
    }
    // Defaults come from the 0.4.59 distribution's config/setup.ini.
    internal static bool Wasd=>Read(WasdKey);
    internal static bool ClickWalk=>Read(ClickWalkKey);
    internal static bool ClickAttack=>Read(ClickAttackKey);
    internal static bool Read(string key)=>NSUserDefaults.StandardUserDefaults[key] is null
        ? key is ClickWalkKey or ClickAttackKey or MapIconsKey or BalloonsKey or BalloonNamesKey or PrintScreenKey or QuestMarkersKey or RadarCoordsKey or AutoInventoryKey or HotkeyNotificationsKey or ShowShadowsKey or ShowAllDropsKey or GridCursorKey or ExtendedItemTooltipsKey or ElementalIconsKey or CraftWarningsKey or InteractionKey : NSUserDefaults.StandardUserDefaults.BoolForKey(key);
    internal static void Toggle(string key)=>NSUserDefaults.StandardUserDefaults.SetBool(!Read(key),key);
}
public sealed partial class GameHudView
{
    internal bool ShowMapShadows {get;private set;}=true;

    internal Action<WhisperReception>? DesktopWhisperReceptionChanged {get;set;}
    private void ChangeDesktopWhisperReception()
    {
        var choice=(WhisperReception)DesktopInputSettings.CycleChoice(DesktopInputSettings.WhisperReceptionKey,3,2);
        DesktopWhisperReceptionChanged?.Invoke(choice);
        UpdateDesktopInputLabels();
    }
    private void ToggleDesktopInput(string key)
    {
        StopControls();DesktopInputSettings.Toggle(key);UpdateDesktopInputLabels();
    }
    private void ToggleDesktopMapSetting(string key)
    {
        DesktopInputSettings.Toggle(key);
        ApplyDesktopMapSettings();SetNeedsLayout();UpdateDesktopInputLabels();
    }
    private void ToggleDesktopPreference(string key)
    {
        DesktopInputSettings.Toggle(key);
        if(key==DesktopInputSettings.QuestMarkersKey)
        {
            ShowQuestMarkers=DesktopInputSettings.Read(key);ViewportChanged?.Invoke();
        }
        else if(key is DesktopInputSettings.ExtendedItemTooltipsKey or DesktopInputSettings.ElementalIconsKey)ApplyDesktopBagTipPreference();
        else if(key==DesktopInputSettings.GridCursorKey)ApplyDesktopGridCursor();
        else if(key is DesktopInputSettings.SystemToLocalKey or DesktopInputSettings.NpcSpeechLogKey or DesktopInputSettings.ChatTimestampsKey)ApplyDesktopChatSettings();
        else if(key==DesktopInputSettings.ChatTranscriptKey)ApplyDesktopChatTranscript();
        else if(key==DesktopInputSettings.InteractionKey && desktopSocialWorld is {} interactionWorld)
            ApplyDesktopInteractionPreference(interactionWorld);
        else if(key==DesktopInputSettings.GhostableNpcsKey && desktopSocialWorld is {} movementWorld)
            ApplyDesktopNpcGhosting(movementWorld);
        else if(key==DesktopInputSettings.ShowAllDropsKey && desktopSocialWorld is {} world)ApplyDesktopDropNotices(world);
        else if(key==DesktopInputSettings.ShowShadowsKey)
        {
            ShowMapShadows=DesktopInputSettings.Read(key);ViewportChanged?.Invoke();
        }
        else if(key is DesktopInputSettings.BalloonsKey or DesktopInputSettings.BalloonNamesKey)ApplyDesktopSpeechSettings();
        else if(key==DesktopInputSettings.HotkeyNotificationsKey && !DesktopInputSettings.Read(key))hotkeyNotice.Clear();
        UpdateDesktopInputLabels();
    }
    private void CycleDesktopMeter(int index)
    {
        var key=DesktopInputSettings.MeterOptions[index].Key;
        NSUserDefaults.StandardUserDefaults.SetInt((DesktopInputSettings.MeterMode(index)+1)%3,key);
        bars.ApplyDesktopMeterModes();
        UpdateDesktopMeterLabels();
    }

    private void ToggleDesktopMeters()
    {
        var mode=Enumerable.Range(0,DesktopInputSettings.MeterOptions.Length)
            .Any(index=>DesktopInputSettings.MeterMode(index)==2)?1:2;
        foreach(var (key,_) in DesktopInputSettings.MeterOptions)
            NSUserDefaults.StandardUserDefaults.SetInt(mode,key);
        bars.ApplyDesktopMeterModes();
        UpdateDesktopMeterLabels();
    }

    private void UpdateDesktopMeterLabels()
    {
        string[] modes=["On click","On change","Always"];
        for(var index=0;index<DesktopInputSettings.MeterOptions.Length;index++)
        {
            var (key,label)=DesktopInputSettings.MeterOptions[index];
            if(moreMenu.ActionButton(key) is not {} button)continue;
            var mode=modes[DesktopInputSettings.MeterMode(index)];
            button.SetTitle($"{label} · {mode}",UIControlState.Normal);
            button.AccessibilityValue=mode;
        }
    }

    private void CycleDesktopDialogLanguage()
    {
        DesktopInputSettings.CycleChoice(DesktopInputSettings.DialogLanguageKey,DesktopInputSettings.DialogLanguages.Length,0);
        UpdateDesktopDialogLanguage();
        UpdateWorldMessage("Game text language applies the next time you enter the world.");
    }

    private void UpdateDesktopDialogLanguage()
    {
        if(moreMenu.ActionButton(DesktopInputSettings.DialogLanguageKey) is not {} button)return;
        var language=DesktopInputSettings.DialogLanguages[DesktopInputSettings.DialogLanguage];
        button.SetTitle($"Game text language · {language}",UIControlState.Normal);
        button.AccessibilityValue=language;
    }

    private void CycleDesktopChatFilter()
    {
        DesktopInputSettings.CycleChoice(DesktopInputSettings.ChatFilterKey,3,1);
        ApplyDesktopChatSettings();
    }

    private void ApplyDesktopChatSettings()
    {
        UpdateDesktopDialogLanguage();
        chat.SetSystemNoticesInLocal(DesktopInputSettings.Read(DesktopInputSettings.SystemToLocalKey));
        var filter=DesktopInputSettings.ChatFilterChoice;
        if(moreMenu.ActionButton(DesktopInputSettings.ChatFilterKey) is {} button)
        {
            var label=filter switch {0=>"Off",1=>"Standard",_=>"Strict"};
            button.SetTitle($"Chat filter · {label}",UIControlState.Normal);
            button.AccessibilityValue=label;
        }
        if(desktopSocialWorld is not {} world)return;
        world.ChatFilterLevel=filter==2?3:filter;
        world.LogNpcSpeech=DesktopInputSettings.Read(DesktopInputSettings.NpcSpeechLogKey);
        world.TimestampChat=DesktopInputSettings.Read(DesktopInputSettings.ChatTimestampsKey);
    }
    private static void ApplyDesktopInteractionPreference(RechargedWorldState world)
        =>world.ReceiveInteractionInvitations=DesktopInputSettings.Read(DesktopInputSettings.InteractionKey);
    private static void ApplyDesktopNpcGhosting(RechargedWorldState world)
    {
        if(world.WalkingNpcCollisionMode is not null)
            world.GhostableNpcs=DesktopInputSettings.Read(DesktopInputSettings.GhostableNpcsKey);
    }
    private static void ApplyDesktopDropNotices(RechargedWorldState world)=>world.DropNotices=
        DesktopInputSettings.Read(DesktopInputSettings.ShowAllDropsKey)?GroundDropNotices.All:GroundDropNotices.Own;
#if DEBUG
    internal void VerifyDesktopChatPreferences()
    {
        var store=NSUserDefaults.StandardUserDefaults;
        var filterKey=DesktopInputSettings.ChatFilterKey;
        var languageKey=DesktopInputSettings.DialogLanguageKey;
        var savedFilter=store[filterKey];var savedLanguage=store[languageKey];
        var savedWorld=desktopSocialWorld;
        try
        {
            store.RemoveObject(filterKey);store.RemoveObject(languageKey);
            var world=new RechargedWorldState(42);
            desktopSocialWorld=world;
            ShowMore();ApplyDesktopChatSettings();
            var filter=moreMenu.ActionButton(filterKey)??throw new InvalidOperationException("Missing chat filter option.");
            var language=moreMenu.ActionButton(languageKey)??throw new InvalidOperationException("Missing language option.");
            if(world.ChatFilterLevel!=1 || filter.AccessibilityValue!="Standard" || language.AccessibilityValue!="English")
                throw new InvalidOperationException("Incorrect chat filter or language defaults.");
            filter.SendActionForControlEvents(UIControlEvent.TouchUpInside);
            language.SendActionForControlEvents(UIControlEvent.TouchUpInside);
            if(world.ChatFilterLevel!=3 || filter.AccessibilityValue!="Strict" ||
                language.AccessibilityValue!="Nederlands" || DesktopInputSettings.DialogLanguage!=1)
                throw new InvalidOperationException("Chat filter or language selection did not update.");
            filter.SendActionForControlEvents(UIControlEvent.TouchUpInside);
            if(world.ChatFilterLevel!=0 || filter.AccessibilityValue!="Off")
                throw new InvalidOperationException("The Off setting did not reach the current session.");
            Console.WriteLine("PASS: native chat filter choices and persistent game text language.");
        }
        finally
        {
            if(savedFilter is null)store.RemoveObject(filterKey);else store[filterKey]=savedFilter;
            if(savedLanguage is null)store.RemoveObject(languageKey);else store[languageKey]=savedLanguage;
            desktopSocialWorld=savedWorld;
        }
    }

    internal void VerifyDesktopNpcGhostOption()
    {
        var preferences=NSUserDefaults.StandardUserDefaults;
        var key=DesktopInputSettings.GhostableNpcsKey;
        var original=preferences[key];
        var interactionKey=DesktopInputSettings.InteractionKey;
        var originalInteraction=preferences[interactionKey];
        var originalWorld=desktopSocialWorld;
        try
        {
            preferences.RemoveObject(key);
            preferences.RemoveObject(interactionKey);
            var world=new RechargedWorldState(42){WalkingNpcCollisionMode=_=>0,WalkingNpcType=_=>2};
            desktopSocialWorld=world;ApplyDesktopNpcGhosting(world);ApplyDesktopInteractionPreference(world);
            ShowMore();LayoutIfNeeded();moreMenu.LayoutIfNeeded();
            var option=moreMenu.ActionButton(key)??throw new InvalidOperationException("Missing NPC ghosting preference.");
            if(world.GhostableNpcs || option.AccessibilityValue!="Off")
                throw new InvalidOperationException("The shipped NPC ghosting preference defaults to off.");
            option.SendActionForControlEvents(UIControlEvent.TouchUpInside);
            if(!world.GhostableNpcs || option.AccessibilityValue!="On")
                throw new InvalidOperationException("Enabling NPC ghosting did not reach the session.");
            if(option.Superview is UIScrollView list)
            {
                var frame=option.Frame;
                list.ScrollRectToVisible(new CoreGraphics.CGRect(frame.X,frame.Y-130,frame.Width,frame.Height+260),false);
            }
            CaptureDesktopPreview("eo-desktop-npc-ghost-offline");
            option.SendActionForControlEvents(UIControlEvent.TouchUpInside);
            if(world.GhostableNpcs || option.AccessibilityValue!="Off")
                throw new InvalidOperationException("Disabling NPC ghosting did not reach the session.");
            moreMenu.Hide();ShowMore();LayoutIfNeeded();moreMenu.LayoutIfNeeded();
            var interactions=moreMenu.ActionButton(interactionKey)??throw new InvalidOperationException("Missing incoming interactions preference.");
            if(!world.ReceiveInteractionInvitations || interactions.AccessibilityValue!="On")
                throw new InvalidOperationException("Incoming interactions should default on.");
            interactions.SendActionForControlEvents(UIControlEvent.TouchUpInside);
            if(world.ReceiveInteractionInvitations || interactions.AccessibilityValue!="Off")
                throw new InvalidOperationException("Disabling incoming interactions did not reach the session.");
            if(interactions.Superview is UIScrollView menu)
            {
                var frame=interactions.Frame;
                menu.ScrollRectToVisible(new CoreGraphics.CGRect(frame.X,frame.Y,frame.Width,frame.Height+100),false);
            }
            CaptureDesktopPreview("eo-desktop-interactions-offline");
            interactions.SendActionForControlEvents(UIControlEvent.TouchUpInside);
            if(!world.ReceiveInteractionInvitations || interactions.AccessibilityValue!="On")
                throw new InvalidOperationException("Re-enabling incoming interactions did not reach the session.");
            Console.WriteLine("PASS: desktop movement and invitation preferences follow original defaults and update the active session.");
        }
        finally
        {
            moreMenu.Hide();
            if(originalInteraction is null)preferences.RemoveObject(interactionKey);
            else preferences[interactionKey]=originalInteraction;
            if(original is null)preferences.RemoveObject(key);
            else preferences[key]=original;
            desktopSocialWorld=originalWorld;
            UpdateDesktopInputLabels();
        }
    }

    internal void VerifyDesktopDropNoticeOption()
    {
        var preferences=NSUserDefaults.StandardUserDefaults;
        var key=DesktopInputSettings.ShowAllDropsKey;
        var original=preferences[key];
        var originalWorld=desktopSocialWorld;
        try
        {
            preferences.RemoveObject(key);
            var world=new RechargedWorldState(42);
            desktopSocialWorld=world;ApplyDesktopDropNotices(world);
            if(world.DropNotices!=GroundDropNotices.All)throw new InvalidOperationException("Default should show all drop notices.");
            var option=moreMenu.ActionButton(key)??throw new InvalidOperationException("Missing drop notice option.");
            option.SendActionForControlEvents(UIControlEvent.TouchUpInside);
            if(world.DropNotices!=GroundDropNotices.Own || option.AccessibilityValue!="Off")
                throw new InvalidOperationException("Disabling other drop notices also affected own notices.");
            option.SendActionForControlEvents(UIControlEvent.TouchUpInside);
            if(world.DropNotices!=GroundDropNotices.All || option.AccessibilityValue!="On")
                throw new InvalidOperationException("Drop notices did not re-enable.");
            Console.WriteLine("PASS: Mac drop notice preference preserves own notices.");
        }
        finally
        {
            if(original is null)preferences.RemoveObject(key);
            else preferences[key]=original;
            desktopSocialWorld=originalWorld;
            UpdateDesktopInputLabels();
        }
    }
#endif
    private void ApplyDesktopSpeechSettings()
    {
        worldSpeech.SetDesktopColors(DesktopInputSettings.BalloonColor(0),DesktopInputSettings.BalloonColor(1),DesktopInputSettings.BalloonColor(2));
        worldSpeech.SetDisplay(DesktopInputSettings.Read(DesktopInputSettings.BalloonsKey),DesktopInputSettings.Read(DesktopInputSettings.BalloonNamesKey));
    }

    private void CycleDesktopBalloonColor(int index)
    {
        var option=DesktopInputSettings.BalloonColors[index];
        DesktopInputSettings.CycleChoice(option.Key,DesktopInputSettings.BalloonColorNames.Length,(int)option.Default);
        ApplyDesktopSpeechSettings();
        UpdateDesktopBalloonColorLabels();
    }

    private void UpdateDesktopBalloonColorLabels()
    {
        for(var index=0;index<DesktopInputSettings.BalloonColors.Length;index++)
        {
            var (key,label,_)=DesktopInputSettings.BalloonColors[index];
            if(moreMenu.ActionButton(key) is not {} button)continue;
            var name=DesktopInputSettings.BalloonColorNames[(int)DesktopInputSettings.BalloonColor(index)];
            button.SetTitle($"{label} · {name}",UIControlState.Normal);
            button.AccessibilityValue=name;
        }
    }
    private void ApplyDesktopMapSettings()=>mapOverview.SetMapDisplay(
        DesktopInputSettings.Read(DesktopInputSettings.MapGridKey),DesktopInputSettings.Read(DesktopInputSettings.MapIconsKey));
    private void CycleDesktopWeatherDetail()
    {
        var detail=DesktopInputSettings.CycleChoice(DesktopInputSettings.WeatherDetailKey,
            DesktopInputSettings.WeatherDetailLabels.Length,3);
        weatherOverlay?.SetDetail(detail);
        UpdateDesktopWeatherDetailLabel();
    }

    private void UpdateDesktopWeatherDetailLabel()
    {
        if(moreMenu.ActionButton(DesktopInputSettings.WeatherDetailKey) is not {} button)return;
        var detail=DesktopInputSettings.WeatherDetailLabels[DesktopInputSettings.WeatherDetail];
        button.SetTitle($"Weather detail · {detail}",UIControlState.Normal);
        button.AccessibilityValue=detail;
    }

    private void UpdateDesktopInputLabels()
    {
        UpdateRadarOptionLabels();
        UpdateDesktopExperienceOptionLabel();
        UpdateDesktopStatusOptionLabel();
        UpdateDesktopWeatherDetailLabel();
        UpdateDesktopMeterLabels();
        UpdateDesktopBalloonColorLabels();
        if(moreMenu.ActionButton(DesktopInputSettings.WhisperReceptionKey) is {} whispers)
        {
            var mode=DesktopInputSettings.Whispers;
            whispers.SetTitle($"Hear whispers · {mode}",UIControlState.Normal);
            whispers.AccessibilityValue=mode.ToString();
        }
        foreach(var (key,label) in new[]{(DesktopInputSettings.WasdKey,"WASD movement"),
            (DesktopInputSettings.BalloonsKey,"Speech balloons"),(DesktopInputSettings.BalloonNamesKey,"Balloon speaker names"),(DesktopInputSettings.PrintScreenKey,"Print Screen shortcut"),
            (DesktopInputSettings.HotkeyNotificationsKey,"Hotkey notifications"),(DesktopInputSettings.AutoInventoryKey,"Open inventory with paperdoll"),(DesktopInputSettings.QuestMarkersKey,"Quest markers"),(DesktopInputSettings.ShowShadowsKey,"Show shadows"),(DesktopInputSettings.GridCursorKey,"Tile cursor"),(DesktopInputSettings.ExtendedItemTooltipsKey,"Extended item tooltips"),(DesktopInputSettings.ElementalIconsKey,"Elemental icons"),(DesktopInputSettings.CraftWarningsKey,"Craft warnings"),(DesktopInputSettings.MapGridKey,"Map tile grid"),(DesktopInputSettings.MapIconsKey,"Map icon artwork"),
            (DesktopInputSettings.InteractionKey,"Incoming interactions"),(DesktopInputSettings.GhostableNpcsKey,"Ghostable NPCs"),(DesktopInputSettings.ClickWalkKey,"Mouse pathfinding"),(DesktopInputSettings.ClickAttackKey,"Mouse close attack"),(DesktopInputSettings.NpcSpeechLogKey,"NPC speech in Local"),(DesktopInputSettings.ChatTimestampsKey,"Chat timestamps"),(DesktopInputSettings.ChatTranscriptKey,"Save local chat transcript"),(DesktopInputSettings.SystemToLocalKey,"System notices in Local"),(DesktopInputSettings.ShowAllDropsKey,"Other players’ drop notices"),(DesktopInputSettings.ShowFpsKey,"Show FPS"),(DesktopInputSettings.ShowBandwidthKey,"Show bandwidth")})
        {
            var button=moreMenu.ActionButton(key);
            var enabled=DesktopInputSettings.Read(key);
            var value=enabled?"On":"Off";
            if(enabled && key==DesktopInputSettings.ChatTranscriptKey && DesktopChatTranscript.Shared.Unavailable)value="Unavailable";
            button?.SetTitle($"{label} · {value}",UIControlState.Normal);
            if(button is not null)button.AccessibilityValue=value;
        }
    }
}
#endif
