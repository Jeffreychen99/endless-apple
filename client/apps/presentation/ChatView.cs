using CoreGraphics;
using Foundation;
using UIKit;
using Endless.Apple.Protocol;

namespace Endless.Apple.iOS;

/// <summary>One desktop-style log, with a mobile composer; in-memory history and no message diagnostics.</summary>
internal sealed class ChatView:UIView
{
    private readonly UITextView log=new(){Editable=false,Selectable=true,BackgroundColor=UIColor.FromRGB(69,47,23),
        Font=EoTypography.Body(13.75f),TextColor=UIColor.FromRGB(246,228,187),AccessibilityIdentifier="chat-history"};
#if MACCATALYST
    internal Action<string>? WhisperToSpeaker {get;set;}
    private readonly List<(int Start,int Length,string Speaker)> speakerRanges=[];
    internal WorldChatChannel SelectedChannel=>channel==WorldChatChannel.System?WorldChatChannel.Local:channel;
    private readonly UIButton systemChannel=new HudButton();
    private bool systemNoticesInLocal;
    internal void SetSystemNoticesInLocal(bool enabled)
    {
        if(systemNoticesInLocal==enabled)return;
        systemNoticesInLocal=enabled;
        if(channel==WorldChatChannel.Local)RefreshLog(false);
    }
    internal string? WhisperRecipient=>recipient.Text?.Trim();
    private readonly Dictionary<string,UIButton> whisperTabs=new(StringComparer.OrdinalIgnoreCase);
    private bool revealNamedTab;
    internal Action<string?>? WhisperTabChanged {get;set;}
    private readonly Dictionary<string,string> whisperDrafts=new(StringComparer.OrdinalIgnoreCase);
    internal string? NamedWhisper {get;private set;}
    private static double WhisperTabWidth(UIButton tab)=>Math.Max(64,tab.TitleLabel!.SizeThatFits(new CGSize(350,44)).Width+14);
#if DEBUG
    internal string PreviewLog=>log.Text??"";
    internal bool PreviewComposerEnabled=>composer.Enabled;
    internal void PreviewSystemChannel(bool system)=>(system?systemChannel:channels[0]).SendActionForControlEvents(UIControlEvent.TouchUpInside);
#endif
    internal void LeaveNamedWhisper()
    {
        if(NamedWhisper is not null)SelectWhisperTab(null);
    }
    internal void SelectWhisperTab(string? name)
    {
        if(channel!=WorldChatChannel.Whisper)SwitchChannel(WorldChatChannel.Whisper);
        if(string.Equals(NamedWhisper,name,StringComparison.OrdinalIgnoreCase))return;
        if(NamedWhisper is {} previous)whisperDrafts[previous]=composer.Text??"";
        else drafts[channel]=composer.Text??"";
        NamedWhisper=name;WhisperTabChanged?.Invoke(name);revealNamedTab=name is not null;
        composer.Text=name is null?drafts.GetValueOrDefault(channel,""):whisperDrafts.GetValueOrDefault(name,"");
        RefreshLog(true);RefreshControls();SetNeedsLayout();
    }
    private void UpdateWhisperTabs()
    {
        var peers=entries.Select(WorldChat.WhisperPartner).OfType<string>().Where(name=>name.Length>0)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach(var old in whisperTabs.Keys.Where(name=>!peers.Contains(name)).ToArray())
        {
            if(string.Equals(NamedWhisper,old,StringComparison.OrdinalIgnoreCase))LeaveNamedWhisper();
            var b=whisperTabs[old];b.RemoveFromSuperview();b.Dispose();whisperTabs.Remove(old);whisperDrafts.Remove(old);
        }
        foreach(var peer in peers)
        {
            if(whisperTabs.ContainsKey(peer))continue;
            var b=new HudButton{IsTextAction=false};Style(b,peer);b.AccessibilityLabel=$"Whispers with {peer}";
            b.TouchUpInside+=(_,_)=>SelectWhisperTab(peer);
            channelStrip.AddSubview(b);whisperTabs.Add(peer,b);
        }
        SetNeedsLayout();
    }
    private void SelectDesktopSpeaker(UITapGestureRecognizer click)
    {
        var point=click.LocationInView(log);
        if(log.GetClosestPositionToPoint(point) is not {} position)return;
        var offset=log.GetOffsetFromPosition(log.BeginningOfDocument,position);
        foreach(var (start,length,speaker) in speakerRanges)
        {
            if(offset<start || offset>start+length)continue;
            var first=log.GetPosition(log.BeginningOfDocument,start);
            var last=log.GetPosition(log.BeginningOfDocument,start+length);
            if(first is null || last is null || log.GetTextRange(first,last) is not {} range)continue;
            if(log.GetFirstRectForRange(range).Contains(point)){WhisperToSpeaker?.Invoke(speaker);return;}
        }
    }
#endif
    private readonly UITextField composer=Field("Message", "chat-message"),recipient=Field("Character name","chat-recipient");
    private readonly UILabel status=new(){Font=EoTypography.Body(13.75f),TextColor=UIColor.FromRGB(246,228,187),AccessibilityIdentifier="chat-status",Lines=2};
    private readonly UIButton send=new HudButton(),emotes=new HudButton();
    private readonly UIImage? emoteIcon;
    public event Action? EmotesRequested;
    private readonly UIButton[] channels=[new HudButton(),new HudButton(),new HudButton(),new HudButton(),new HudButton(),new HudButton(),new HudButton()];
    private static readonly WorldChatChannel[] channelOrder=[WorldChatChannel.Local,WorldChatChannel.Global,WorldChatChannel.Whisper,WorldChatChannel.Guild,WorldChatChannel.Party,WorldChatChannel.Guide,WorldChatChannel.Announcement];
    private readonly UIImage button,control,toolbarArt;
    private readonly UIView keyboardToolbar=new();
    private readonly UIScrollView channelStrip=new(){ShowsHorizontalScrollIndicator=false};
    private readonly UILabel keyboardStatus=new(){Font=EoTypography.Body(13.75f),TextColor=UIColor.FromRGB(246,228,187),Lines=2,AccessibilityIdentifier="chat-keyboard-status",Hidden=true};
    private WorldChatChannel channel;
    private IReadOnlyList<WorldChatEntry> entries=[];
    private readonly Dictionary<WorldChatChannel,string> drafts=[];
    private string? lastStatus,globalStatus,partyStatus;
    private string? ChannelStatus=>channel==WorldChatChannel.Global?globalStatus??lastStatus:channel==WorldChatChannel.Party?partyStatus??lastStatus:channel==WorldChatChannel.AdminCommand?lastStatus??"Enter a $ command. Server replies appear here.":channel==WorldChatChannel.Announcement?lastStatus??"Server announcement. Hold Admin for commands.":channel==WorldChatChannel.Guide?guideChatAllowed?lastStatus??"Private Shadow Guide channel.":"Guide chat is read-only.":lastStatus;
    private int revision=-1;
    private bool available,globalAvailable,partyAvailable,guideChatAllowed,guideChatAvailable,guideChatReceived;
    private bool disposing,scrollToLatest,logVisible,logDirty,logForceBottom;
    private bool announceAllowed,announceAvailable,adminCommandsAllowed;
    private WorldChatChannel AdminChannel=>announceAllowed?WorldChatChannel.Announcement:WorldChatChannel.AdminCommand;
    private bool GuideVisible=>guideChatAllowed || guideChatReceived;
    public bool Editing=>composer.IsFirstResponder || recipient.IsFirstResponder;
    public nfloat PreferredHeight=>channel==WorldChatChannel.Whisper?260:212;
    public nfloat HeaderTrailingSpace {get;set;}=52;
    public event Action<bool>? EditingChanged;
    public event Action? LayoutChanged;
    public Func<WorldChatSubmission,bool>? SendRequested {get;set;}
    public Func<bool,bool>? GlobalRequested {get;set;}
    private static UITextField Field(string placeholder,string id)
    {
        var result=new UITextField {Placeholder=placeholder,AccessibilityIdentifier=id,Font=EoTypography.Body(16.5f),
            TextColor=UIColor.FromRGB(255,237,193),BackgroundColor=UIColor.FromRGB(51,35,19),BorderStyle=UITextBorderStyle.None,
            AutocorrectionType=UITextAutocorrectionType.No,SpellCheckingType=UITextSpellCheckingType.No,
            AutocapitalizationType=UITextAutocapitalizationType.None,ReturnKeyType=UIReturnKeyType.Send,
            SmartQuotesType=UITextSmartQuotesType.No,SmartDashesType=UITextSmartDashesType.No};
        result.Layer.BorderWidth=1;result.Layer.BorderColor=UIColor.Black.CGColor;
        result.LeftView=new UIView(new CGRect(0,0,8,1));result.LeftViewMode=UITextFieldViewMode.Always;return result;
    }
    public ChatView(string root)
    {
        AccessibilityIdentifier="chat-panel";
#if MACCATALYST
        log.AddGestureRecognizer(new UITapGestureRecognizer(SelectDesktopSpeaker){ButtonMaskRequired=UIEventButtonMask.Secondary});
#endif
        var art=new DesktopHudArt(root);button=art.Button();control=art.ControlButton();
        toolbarArt=new DesktopLoginArt(root).WoodBoard(); // Shared original blank board, matching the HUD.
        AddSubviews(log,status,recipient,composer,send,emotes,channelStrip);
        Style(emotes,"");emotes.SetBackgroundImage(control,UIControlState.Normal);emotes.AccessibilityLabel="Emotes";emotes.AccessibilityIdentifier="chat-emotes";
        if(new Endless.Apple.World.WorldArtwork(root).EmoteSheet is {} sheet){emoteIcon=EmotePickerView.Icon(sheet,1);emotes.SetImage(emoteIcon,UIControlState.Normal);emotes.ContentMode=UIViewContentMode.Center;emotes.ImageView!.ContentMode=UIViewContentMode.ScaleAspectFit;}
        emotes.TouchUpInside+=(_,_)=>{DismissKeyboard();EmotesRequested?.Invoke();};
        var names=new[]{"Local","Global","Whisper","Guild","Party","Guides","Admin"};
        for(var i=0;i<channels.Length;i++)
        {
            var index=i;var b=channels[i];Style(b,names[i]);b.AccessibilityIdentifier="chat-"+names[i].ToLowerInvariant();
            b.TouchUpInside+=(_,_)=>SwitchChannel(index==6?AdminChannel:channelOrder[index]);channelStrip.AddSubview(b);
        }
        channels[6].AddGestureRecognizer(new UILongPressGestureRecognizer(g=>{if(g.State==UIGestureRecognizerState.Began && adminCommandsAllowed)SwitchChannel(channel==WorldChatChannel.AdminCommand && announceAllowed?WorldChatChannel.Announcement:WorldChatChannel.AdminCommand);}));
        channels[6].AccessibilityHint="Hold for administrative commands";
#if MACCATALYST
        Style(systemChannel,"System");systemChannel.AccessibilityIdentifier="chat-system";
        systemChannel.TouchUpInside+=(_,_)=>SwitchChannel(WorldChatChannel.System);
        channelStrip.AddSubview(systemChannel);
#endif
        Style(send,"Send");send.AccessibilityIdentifier="chat-send";send.TouchUpInside+=(_,_)=>Submit();
        var done=new HudButton();Style(done,"Done");done.AccessibilityIdentifier="chat-keyboard-done";
        keyboardToolbar.Frame=new CGRect(0,0,390,44);keyboardToolbar.AutoresizingMask=UIViewAutoresizing.FlexibleWidth;
        var wood=new UIImageView(toolbarArt){Frame=keyboardToolbar.Bounds,AutoresizingMask=UIViewAutoresizing.FlexibleWidth|UIViewAutoresizing.FlexibleHeight};
        wood.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;keyboardToolbar.AddSubview(wood);
        keyboardToolbar.Layer.BorderWidth=1;keyboardToolbar.Layer.BorderColor=UIColor.Black.CGColor;
        done.Frame=new CGRect(294,0,88,44);done.AutoresizingMask=UIViewAutoresizing.FlexibleLeftMargin;keyboardToolbar.AddSubview(done);
        done.TouchUpInside+=(_,_)=>DismissKeyboard();
        keyboardStatus.Frame=new CGRect(8,0,276,44);keyboardStatus.AutoresizingMask=UIViewAutoresizing.FlexibleWidth;keyboardToolbar.AddSubview(keyboardStatus);
        foreach(var field in new[]{composer,recipient})
        {
            field.InputAccessoryView=keyboardToolbar;
            field.EditingDidBegin+=(_,_)=>{if(disposing)return;EditingChanged?.Invoke(true);SetNeedsLayout();};
            field.EditingDidEnd+=(_,_)=>{if(!disposing)BeginInvokeOnMainThread(()=>{if(disposing)return;EditingChanged?.Invoke(Editing);SetNeedsLayout();});};
        }
        composer.ShouldReturn=_=>{Submit();return false;};recipient.ShouldReturn=_=>{composer.BecomeFirstResponder();return false;};
        composer.EditingChanged+=(_,_)=>RefreshControls();recipient.EditingChanged+=(_,_)=>RefreshControls();
        log.Layer.BorderWidth=1;log.Layer.BorderColor=UIColor.Black.CGColor;log.TextContainerInset=new UIEdgeInsets(6,5,6,5);
        log.ContentInsetAdjustmentBehavior=UIScrollViewContentInsetAdjustmentBehavior.Never;
        RefreshControls();
    }
    private void Style(UIButton b,string title)
    {
        b.SetBackgroundImage(button,UIControlState.Normal);b.SetTitle(title,UIControlState.Normal);b.TitleLabel!.Font=EoTypography.Body(16.5f);
        b.SetTitleColor(UIColor.FromRGB(255,238,194),UIControlState.Normal);b.SetTitleColor(UIColor.FromRGB(155,133,92),UIControlState.Disabled);
    }
    public void Update(IReadOnlyList<WorldChatEntry> history,int version,bool canSend,string? message,bool canGlobal,string? globalMessage,bool canParty,string? partyMessage)
    {
        var controlsChanged=available!=canSend || globalAvailable!=canGlobal || partyAvailable!=canParty;
        available=canSend;globalAvailable=canGlobal;partyAvailable=canParty;
        if(lastStatus!=message || globalStatus!=globalMessage || partyStatus!=partyMessage)
        {lastStatus=message;globalStatus=globalMessage;partyStatus=partyMessage;status.Text=ChannelStatus??"";SetNeedsLayout();}
        if(revision!=version)
        {var wasVisible=GuideVisible;entries=history;revision=version;
#if MACCATALYST
        UpdateWhisperTabs();
#endif
        guideChatReceived=entries.Any(e=>e.Channel==WorldChatChannel.Guide);if(!GuideVisible && channel==WorldChatChannel.Guide)SwitchChannel(WorldChatChannel.Local);RefreshLog(false);if(wasVisible!=GuideVisible)RefreshGuideLayout();}
        if(controlsChanged)RefreshControls();
    }
    private void SwitchChannel(WorldChatChannel value)
    {
        if(value==WorldChatChannel.Guide && !GuideVisible || value==WorldChatChannel.Announcement && !announceAllowed || value==WorldChatChannel.AdminCommand && !adminCommandsAllowed)return;
#if MACCATALYST
        LeaveNamedWhisper();
#endif
        if(channel==value){if(value==WorldChatChannel.Global)GlobalRequested?.Invoke(true);return;}
        var leavingGlobal=channel==WorldChatChannel.Global;
        drafts[channel]=composer.Text??"";channel=value;composer.Text=drafts.GetValueOrDefault(value,"");
        status.Text=ChannelStatus??"";
        if(recipient.IsFirstResponder && value!=WorldChatChannel.Whisper){recipient.ResignFirstResponder();composer.BecomeFirstResponder();}
        RefreshLog(true);RefreshControls();SetNeedsLayout();LayoutChanged?.Invoke();
        if(leavingGlobal)GlobalRequested?.Invoke(false);
        if(value==WorldChatChannel.Global)GlobalRequested?.Invoke(true);
    }
    private WorldChatSubmission Submission()
    {
#if MACCATALYST
        return WorldChat.DesktopSubmission(composer.Text?.Trim()??"",channel,recipient.Text?.Trim(),NamedWhisper);
#else
        return new(channel,composer.Text??"",recipient.Text?.Trim());
#endif
    }
    private bool CanSendTo(WorldChatChannel destination)=>available && destination switch
    {
        WorldChatChannel.System=>false,
        WorldChatChannel.Announcement or WorldChatChannel.AdminCommand=>announceAvailable,
        WorldChatChannel.Global=>globalAvailable,
        WorldChatChannel.Party=>partyAvailable,
        WorldChatChannel.Guide=>guideChatAvailable,
        _=>true
    };
    private void Submit()
    {
        var value=Submission();
        if(!CanSendTo(value.Channel))return;
        if(WorldChat.Validate(value) is {} issue){status.Text=issue;SetNeedsLayout();return;}
        if(SendRequested?.Invoke(value)==true){composer.Text="";RefreshControls();}
    }
    private void RefreshControls()
    {
        for(var i=0;i<channels.Length;i++){channels[i].Selected=(i==6?channel is WorldChatChannel.Announcement or WorldChatChannel.AdminCommand:channelOrder[i]==channel);channels[i].AccessibilityValue=(i==6?channel is WorldChatChannel.Announcement or WorldChatChannel.AdminCommand:channelOrder[i]==channel)?"Selected":"";}
#if MACCATALYST
        if(NamedWhisper is not null){channels[2].Selected=false;channels[2].AccessibilityValue="";}
        systemChannel.Selected=channel==WorldChatChannel.System;systemChannel.AccessibilityValue=systemChannel.Selected?"Selected":"";
        foreach(var (peer,tab) in whisperTabs)
        {
            tab.Selected=peer==NamedWhisper;tab.AccessibilityValue=tab.Selected?"Selected":"";
            tab.Layer.BorderWidth=tab.Selected?2:0;tab.Layer.BorderColor=UIColor.FromRGB(232,194,112).CGColor;
        }
#endif
        recipient.Hidden=channel!=WorldChatChannel.Whisper;
        send.Enabled=!string.IsNullOrWhiteSpace(composer.Text) && CanSendTo(Submission().Channel);
        composer.Placeholder=channel==WorldChatChannel.AdminCommand?"$ administrative command":channel==WorldChatChannel.Announcement?"Server announcement":channel==WorldChatChannel.Guide?"Message to guides":"Message";
        composer.Enabled=channel!=WorldChatChannel.System && (channel!=WorldChatChannel.Guide || guideChatAllowed) && (channel!=WorldChatChannel.Announcement || announceAllowed);
    }
    public void UpdateAnnouncementAccess(bool allowed,bool canSend,bool commandsAllowed=false)
    {
        if(adminCommandsAllowed==commandsAllowed && announceAllowed==allowed && announceAvailable==canSend)return;
        adminCommandsAllowed=commandsAllowed;announceAllowed=allowed;announceAvailable=canSend;
        if(!allowed)drafts.Remove(WorldChatChannel.Announcement);
        if(!commandsAllowed)drafts.Remove(WorldChatChannel.AdminCommand);
        if(channel==WorldChatChannel.Announcement && !allowed || channel==WorldChatChannel.AdminCommand && !commandsAllowed)
        {
            var previous=channel;composer.Text="";SwitchChannel(commandsAllowed?WorldChatChannel.AdminCommand:allowed?WorldChatChannel.Announcement:WorldChatChannel.Local);drafts.Remove(previous);
        }
        RefreshGuideLayout();
    }
    public void UpdateGuideChatAccess(bool allowed,bool canSend)
    {
        if(guideChatAllowed==allowed && guideChatAvailable==canSend)return;
        guideChatAllowed=allowed;guideChatAvailable=canSend;
        if(!allowed)
        {
            drafts.Remove(WorldChatChannel.Guide);
            if(channel==WorldChatChannel.Guide){composer.Text="";SwitchChannel(WorldChatChannel.Local);drafts.Remove(WorldChatChannel.Guide);}
        }
        RefreshGuideLayout();status.Text=ChannelStatus??"";
    }
    private void RefreshGuideLayout()
    {
        foreach(var b in channels)b.TitleLabel!.Font=EoTypography.Body(GuideVisible?13.75f:16.5f);
        RefreshControls();SetNeedsLayout();
    }
    internal void SetLogVisible(bool visible)
    {
        if(logVisible==visible)return;
        logVisible=visible;
        if(visible && logDirty)RefreshLog(logForceBottom);
    }
    private void RefreshLog(bool forceBottom)
    {
        if(!logVisible){logDirty=true;logForceBottom|=forceBottom;return;}
        logDirty=logForceBottom=false;
        var bottom=forceBottom || log.ContentOffset.Y+log.Bounds.Height>=log.ContentSize.Height-24;
        using var text=new NSMutableAttributedString();
        using var paragraph=new NSMutableParagraphStyle {ParagraphSpacing=4};
        var body=new UIStringAttributes {Font=EoTypography.Body(13.75f),ForegroundColor=log.TextColor,ParagraphStyle=paragraph};
        // UIKit's stroke width is a percentage of the font size. Use the
        // pixel font's existing contours and keep the log's line metrics.
        var speaker=new UIStringAttributes {Font=body.Font,ForegroundColor=log.TextColor,
            StrokeColor=log.TextColor,StrokeWidth=-5,ParagraphStyle=paragraph};
#if MACCATALYST
        speakerRanges.Clear();
#endif
        foreach(var entry in entries)
        {
            if(entry.DisplayMessage.Length==0)continue;
            var includeSystem=entry.Channel==WorldChatChannel.System
#if MACCATALYST
                && channel==WorldChatChannel.Local && systemNoticesInLocal
#endif
                ;
            if(entry.Channel!=channel && !includeSystem && !(entry.Channel==WorldChatChannel.Announcement && entry.Delivery==WorldChatDelivery.Received))continue;
#if MACCATALYST
            if(NamedWhisper is {} peer && entry.Channel==WorldChatChannel.Whisper &&
                !string.Equals(peer,WorldChat.WhisperPartner(entry),StringComparison.OrdinalIgnoreCase))continue;
#endif
            if(text.Length>0){using var separator=new NSAttributedString("\n",body);text.Append(separator);}
            if(entry.LocalTime is {} timestamp)
            {
                using var clock=new NSAttributedString(timestamp.ToString("T")+": ",body);
                text.Append(clock);
            }
            var name=entry.Channel==WorldChatChannel.Whisper && entry.Delivery!=WorldChatDelivery.Received?$"To {entry.Recipient}":entry.Speaker;
            var result=entry.Delivery switch {WorldChatDelivery.Sending=>" · sending",WorldChatDelivery.Failed=>" · not sent",WorldChatDelivery.Unconfirmed=>" · unconfirmed",WorldChatDelivery.SentToServer=>" · sent",_=>""};
#if MACCATALYST
            var recipientName=entry.Channel==WorldChatChannel.Whisper && entry.Delivery!=WorldChatDelivery.Received?entry.Recipient:entry.Speaker;
            if(entry.Channel!=WorldChatChannel.System && recipientName is {Length:>0})
                speakerRanges.Add(((int)text.Length,name.Length,recipientName));
#endif
            using var heading=new NSAttributedString(name,entry.Channel==WorldChatChannel.System?body:speaker);text.Append(heading);
            using var message=new NSAttributedString($"{result}: {entry.DisplayMessage}",body);text.Append(message);
        }
        var offset=log.ContentOffset;log.AttributedText=text;
        scrollToLatest=bottom;
        if(!bottom)log.SetContentOffset(offset,false);
        SetNeedsLayout();
    }
    // Keyboard frame notifications can exclude the shared accessory after a field/channel switch.
    // Query its real position rather than assuming a toolbar height or notification variant.
    internal nfloat? AccessoryTop(UIView container)
    {
        if(!Editing || keyboardToolbar.Window is null)return null;
        var rect=keyboardToolbar.ConvertRectToView(keyboardToolbar.Bounds,container);
        return rect.IntersectsWith(container.Bounds)?rect.Y:null;
    }

    public void DismissKeyboard(){composer.ResignFirstResponder();recipient.ResignFirstResponder();EditingChanged?.Invoke(false);}
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();var w=Bounds.Width;var h=Bounds.Height;if(w<44 || h<1)return;
        var count=5+(GuideVisible?1:0)+(announceAllowed || adminCommandsAllowed?1:0);
#if MACCATALYST
        count++;
#endif
        var headerWidth=w-HeaderTrailingSpace;var col=Math.Max(52,(headerWidth-4*(count-1))/count);
#if MACCATALYST
        if(whisperTabs.Count>0)
        {
            double reserved=0;
            foreach(var tab in whisperTabs.Values)reserved+=WhisperTabWidth(tab)+4;
            col=Math.Max(52,(headerWidth-reserved-4*(count-1))/count);
        }
#endif
        var keepBottom=scrollToLatest || log.ContentOffset.Y+log.Bounds.Height>=log.ContentSize.Height-24;
        var whisper=channel==WorldChatChannel.Whisper;
        var singleField=Editing && h<100;
        var compact=Editing;
        channelStrip.Frame=new CGRect(0,0,headerWidth,44);channelStrip.ContentSize=new CGSize(count*(col+4)-4,44);channelStrip.Hidden=compact;
        var column=0;
        for(var i=0;i<channels.Length;i++)
        {
            var visible=i<5 || i==5 && GuideVisible || i==6 && (announceAllowed || adminCommandsAllowed);
            channels[i].Hidden=compact || !visible;
            if(visible){channels[i].Frame=new CGRect(column++*(col+4),0,col,44);channels[i].TitleLabel!.Font=EoTypography.Body(count>5?11:13.75f);channels[i].TitleLabel!.AdjustsFontSizeToFitWidth=true;channels[i].TitleLabel!.MinimumScaleFactor=.75f;}
        }
#if MACCATALYST
        systemChannel.Hidden=compact;
        systemChannel.Frame=new CGRect(column*(col+4),0,col,44);
        systemChannel.TitleLabel!.Font=EoTypography.Body(11);
        foreach(var (name,tab) in whisperTabs)
        {
            var width=WhisperTabWidth(tab);
            tab.Frame=new CGRect(channelStrip.ContentSize.Width+4,0,width,44);
            channelStrip.ContentSize=new CGSize(tab.Frame.Right,44);tab.Hidden=compact;
        }
        if(revealNamedTab && NamedWhisper is {} selectedPeer && whisperTabs.TryGetValue(selectedPeer,out var selectedTab))
        {channelStrip.ScrollRectToVisible(selectedTab.Frame,false);revealNamedTab=false;}
        whisper&=NamedWhisper is null;
#endif
        var y=compact?0:50.0;
        recipient.Hidden=!whisper;
        if(whisper && !Editing){recipient.Frame=new CGRect(0,y,w,44);y+=48;}
        var recipientWidth=whisper && Editing?Math.Clamp((double)w*.3,88,112):0;
        var composerX=recipientWidth>0?recipientWidth+6:0;
        if(recipientWidth>0)recipient.Frame=new CGRect(0,h-44,recipientWidth,44);
        composer.Frame=new CGRect(composerX,h-44,w-118-composerX,44);
        emotes.Frame=new CGRect(w-114,h-44,44,44);send.Frame=new CGRect(w-66,h-44,66,44);
        var statusHeight=string.IsNullOrEmpty(status.Text)?0:Math.Clamp((double)status.SizeThatFits(new CGSize(w,36)).Height,18,36);
        status.Hidden=Editing || singleField || h-50-statusHeight<y;
        if(status.Hidden)statusHeight=0;
        keyboardStatus.Text=status.Text;keyboardStatus.Hidden=!Editing || !status.Hidden || string.IsNullOrEmpty(status.Text);
        status.Frame=new CGRect(0,h-48-statusHeight,w,statusHeight);var logHeight=(double)h-48-statusHeight-y;
        log.Hidden=singleField || logHeight<24;log.Frame=new CGRect(0,y,Editing?w-52:w,Math.Max(1,logHeight));
        if(!log.Hidden && keepBottom)
        {
            // Text and keyboard/status resizing settle together. Scroll using the
            // new well height, retaining the user's position when reading earlier rows.
            log.LayoutIfNeeded();
            var bottom=Math.Max(0,log.ContentSize.Height-log.Bounds.Height);
            if(Math.Abs((double)(log.ContentOffset.Y-bottom))>.5)log.SetContentOffset(new CGPoint(0,bottom),false);
            scrollToLatest=false;
        }
#if DEBUG
        AccessibilityValue=$"History bottom gap {Math.Max(0,(double)(log.ContentSize.Height-log.Bounds.Height-log.ContentOffset.Y)):0}";
#endif
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing && !this.disposing)
        {
            this.disposing=true;EditingChanged=null;LayoutChanged=null;
            composer.ResignFirstResponder();recipient.ResignFirstResponder();
#if MACCATALYST
            systemChannel.Dispose();
            foreach(var tab in whisperTabs.Values)tab.Dispose();
#endif
            emoteIcon?.Dispose();button.Dispose();control.Dispose();toolbarArt.Dispose();keyboardToolbar.Dispose();
        }
        base.Dispose(disposing);
    }
}
