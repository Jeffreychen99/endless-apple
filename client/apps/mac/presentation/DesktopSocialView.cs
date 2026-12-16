#if MACCATALYST
using CoreGraphics;
using CoreAnimation;
using Foundation;
using UIKit;
using Endless.Apple.Protocol;
namespace Endless.Apple.iOS;

internal sealed partial class DesktopSocialView: UIView
{
    private static readonly CGSize BoardSize=new(284,290);
    private readonly UIView board=new(){Bounds=new CGRect(CGPoint.Empty,BoardSize)};
    private readonly UIImage background,plaque;
    private readonly ContactRows source;
    private readonly UIButton friends=Button("Friends"),ignored=Button("Ignore"),add=Button("Add"),close=Button("Close");
    private readonly UITextField input=new(){Placeholder="Character name",TextColor=UIColor.FromRGB(249,230,183),
        BorderStyle=UITextBorderStyle.RoundedRect,AutocapitalizationType=UITextAutocapitalizationType.None,AutocorrectionType=UITextAutocorrectionType.No};
    private readonly UILabel status=new(){Font=EoTypography.Body(14),TextColor=UIColor.FromRGB(247,225,171),Lines=2};
    private readonly UITableView scroll=new(){Frame=new CGRect(16,76,234,161),RowHeight=27,
        BackgroundColor=UIColor.Clear,SeparatorStyle=UITableViewCellSeparatorStyle.None};
    private SocialListKind kind;
    private IReadOnlyList<string>? shown;
    private WorldOnlinePlayers? shownOnline;
    private bool wasPending;
    internal Action<string>? Whisper;
    internal RechargedWorldState? World {get;set;}
    internal RechargedSocialDirectory? Directory {get;set;}

    internal DesktopSocialView(string root)
    {
        var art=new DesktopHudArt(root);
        // 4370e8 loads original GFX002 resource 152 (graphic 52).
        background=art.Crop(52,0,0,(int)BoardSize.Width,(int)BoardSize.Height);plaque=art.Button();
        var image=new UIImageView(background){Frame=board.Bounds,UserInteractionEnabled=false};
        image.Layer.MagnificationFilter=image.Layer.MinificationFilter=CALayer.FilterNearest;
        Hidden=true;BackgroundColor=UIColor.FromRGBA(0,0,0,120);
        source=new(this);scroll.Source=source;
        AddSubview(board);board.AddSubviews(image,friends,ignored,add,close,input,status,scroll,import);
        foreach(var control in new[]{friends,ignored,add,close,import})control.SetBackgroundImage(plaque,UIControlState.Normal);
        friends.Frame=new CGRect(15,10,119,24);ignored.Frame=new CGRect(141,10,119,24);
        input.Frame=new CGRect(17,46,165,24);add.Frame=new CGRect(185,46,64,24);
        input.BorderStyle=UITextBorderStyle.None;input.Font=EoTypography.Body(13);
        status.Frame=new CGRect(16,242,250,18);status.Font=EoTypography.Body(11);status.Lines=1;
        status.AdjustsFontSizeToFitWidth=true;
        import.Frame=new CGRect(16,262,86,21);close.Frame=new CGRect(178,262,86,21);
        import.TouchUpInside+=(_,_)=>ChooseImportFile();
        friends.TouchUpInside+=(_,_)=>Select(SocialListKind.Friends);ignored.TouchUpInside+=(_,_)=>Select(SocialListKind.Ignored);
        close.TouchUpInside+=(_,_)=>Hide();add.TouchUpInside+=(_,_)=>AddName();input.ShouldReturn=_=>{AddName();return false;};
        input.EditingChanged+=(_,_)=>Update();AccessibilityIdentifier="desktop-social";
    }
    private static UIButton Button(string text)
    {
        var b=new HudButton();b.SetTitle(text,UIControlState.Normal);b.TitleLabel!.Font=EoTypography.Body(13);
        b.SetTitleColor(UIColor.FromRGB(241,222,173),UIControlState.Normal);
        b.SetTitleColor(UIColor.FromRGB(152,137,110),UIControlState.Disabled);return b;
    }
    internal void ReviewClear()
    {
        if(World is not {} state || state.SocialDirectory is not {Friends:{} confirmedFriends,Ignored:{} confirmedIgnored} ||
            Window?.RootViewController is not {} host || host.PresentedViewController is not null)return;
        var message=$"Remove all {confirmedFriends.Count} friends and {confirmedIgnored.Count} ignored characters from this account?";
        new DesktopConfirmation(null,"Clear contacts",message,"Clear both lists",()=>
        {
            if(!ReferenceEquals(World,state) || !ReferenceEquals(confirmedFriends,state.SocialDirectory.Friends) ||
                !ReferenceEquals(confirmedIgnored,state.SocialDirectory.Ignored) || !state.RequestClearContacts())
                status.Text="Check the current lists before clearing.";
            else Update();
        },()=>{}).Open(host);
    }
    private void AddName()
    {
        if(World?.RequestSocialEdit(kind,input.Text??"",true)!=true){status.Text="Enter a character name that is not on this list.";return;}
        input.Text="";input.ResignFirstResponder();Update();
    }
    private void Select(SocialListKind list){kind=list;input.Text="";Update(true);scroll.SetContentOffset(CGPoint.Empty,false);}
    internal void Show(){Hidden=false;World?.SetSocialPanel(true);World?.RequestOnlinePlayers();Select(SocialListKind.Friends);SetNeedsLayout();}
    internal void Hide(){input.ResignFirstResponder();if(!Hidden)World?.SetSocialPanel(false);Hidden=true;}
    internal void Update(bool force=false)
    {
        if(Hidden)return;
        var names=Directory?.Names(kind);
        var online=World?.OnlinePlayers;
        bool pending=World?.SocialEditPending==true || World?.SocialImportPending==true;
        import.Enabled=names is not null && !pending;
        friends.Selected=kind==SocialListKind.Friends;ignored.Selected=!friends.Selected;
        friends.Layer.BorderWidth=friends.Selected?2:0;ignored.Layer.BorderWidth=ignored.Selected?2:0;
        friends.Layer.BorderColor=ignored.Layer.BorderColor=UIColor.FromRGB(227,195,125).CGColor;
        add.Enabled=!pending && names is not null && !string.IsNullOrWhiteSpace(input.Text);
        var note=World?.SocialStatus??(names is null?"Waiting for the server’s list.":names.Count==0?"This list is empty.":$"{names.Count} characters");
        if(status.Text!=note)status.Text=note;
        if(!force && ReferenceEquals(names,shown) && ReferenceEquals(online,shownOnline) && pending==wasPending)return;
        shown=names;shownOnline=online;wasPending=pending;
        var active=online?.Entries.Select(p=>p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        source.Entries=names?.Order(StringComparer.OrdinalIgnoreCase)
            .Select(name=>new Contact(name,active?.Contains(name)==true)).ToArray()??[];
        scroll.ReloadData();
    }
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();if(Hidden)return;
        var scale=Math.Clamp(Math.Min((Bounds.Width-24)/BoardSize.Width,(Bounds.Height-24)/BoardSize.Height),.1,1.8);
        board.Transform=CGAffineTransform.MakeScale((nfloat)scale,(nfloat)scale);
        board.Center=new CGPoint(Bounds.Width/2,Bounds.Height/2);
    }
    private readonly record struct Contact(string Name,bool Online);
    private sealed class ContactCell:UITableViewCell
    {
        private readonly UIButton name=Button(""),remove=Button("Remove");
        private Contact entry;
        internal ContactCell(DesktopSocialView owner):base(UITableViewCellStyle.Default,"contacts")
        {
            BackgroundColor=UIColor.Clear;SelectionStyle=UITableViewCellSelectionStyle.None;
            name.HorizontalAlignment=UIControlContentHorizontalAlignment.Left;
            remove.SetBackgroundImage(owner.plaque,UIControlState.Normal);
            ContentView.AddSubviews(name,remove);
            name.TouchUpInside+=(_,_)=>{owner.Hide();owner.Whisper?.Invoke(entry.Name);};
            remove.TouchUpInside+=(_,_)=>{owner.World?.RequestSocialEdit(owner.kind,entry.Name,false);owner.Update();};
        }
        public override void LayoutSubviews()
        {
            base.LayoutSubviews();var width=ContentView.Bounds.Width;
            name.Frame=new CGRect(4,0,Math.Max(1,width-70),ContentView.Bounds.Height);
            remove.Frame=new CGRect(width-66,3,64,21);
        }
        internal void Bind(Contact value,SocialListKind kind,bool pending)
        {
            entry=value;name.SetTitle(value.Name+(value.Online?" · Online":""),UIControlState.Normal);
            name.Enabled=kind==SocialListKind.Friends;
            name.AccessibilityLabel=name.Enabled?$"Whisper to {value.Name}":value.Name;
            remove.Enabled=!pending;remove.AccessibilityLabel=$"Remove {value.Name}";
        }
    }
    private sealed class ContactRows(DesktopSocialView owner):UITableViewSource
    {
        public Contact[] Entries=[];
        public override nint RowsInSection(UITableView table,nint section)=>Entries.Length;
        public override UITableViewCell GetCell(UITableView table,NSIndexPath index)
        {
            var cell=table.DequeueReusableCell("contacts") as ContactCell??new ContactCell(owner);
            cell.Bind(Entries[index.Row],owner.kind,owner.wasPending);return cell;
        }
    }
#if DEBUG
    internal async Task VerifyPreview()
    {
        await Capture("friends");
        if(scroll.VisibleCells.Length is <1 or >8)throw new InvalidOperationException("Contact list did not reuse visible rows.");
        scroll.ScrollToRow(NSIndexPath.FromRowSection(source.Entries.Length-1,0),UITableViewScrollPosition.Bottom,false);
        await Capture("last");
        ignored.SendActionForControlEvents(UIControlEvent.TouchUpInside);await Capture("ignore");
        if(source.Entries.Length!=1 || source.Entries[0].Name!="Visitor")
            throw new InvalidOperationException("Ignore tab retained the friends list.");
        async Task Capture(string name)
        {
            SetNeedsLayout();LayoutIfNeeded();scroll.LayoutIfNeeded();await Task.Delay(130);
            using var renderer=new UIGraphicsImageRenderer(Bounds.Size);
            using var image=renderer.CreateImage(context=>Layer.RenderInContext(context.CGContext));
            using var png=image.AsPNG();File.WriteAllBytes($"/tmp/mac-social-native-{name}.png",png!.ToArray());
        }
    }
#endif
    protected override void Dispose(bool disposing)
    {
        if(disposing){scroll.Source=null;source.Dispose();background.Dispose();plaque.Dispose();}
        base.Dispose(disposing);
    }

}

public sealed partial class GameHudView
{
    internal string? DesktopServerAddress {get;set;}
    private DesktopSocialView? social;
    private RechargedWorldState? desktopSocialWorld;
    internal void BindDesktopSocial(RechargedWorldState state)
    {
        desktopSocialWorld=state;ApplyDesktopInteractionPreference(state);ApplyDesktopNpcGhosting(state);ApplyDesktopDropNotices(state);ApplyDesktopChatSettings();ApplyDesktopChatTranscript();
        playerOptions.Whisper=WhisperToDesktopPlayer;
        playerOptions.EditContact=(actor,kind)=>
        {
            var names=state.SocialDirectory.Names(kind);
            bool already=names?.Contains(actor.Name,StringComparer.OrdinalIgnoreCase)==true;
            if(names is null){OpenDesktopSocial();return;}
            if(already){UpdateWorldMessage($"{actor.Name} is already on that list.");return;}
            if(!state.RequestSocialEdit(kind,actor.Name,true))UpdateWorldMessage(state.SocialStatus??"Could not update the list.");
        };
        playerOptions.Report=actor=>OpenPlayerReport(state,actor.Name);
    }
    internal void UpdateDesktopSocial()
    {
        players.UpdateRosterContext(currentPlayer?.Name,desktopSocialWorld?.SocialDirectory.Friends,desktopSocialWorld?.OwnGuildTag);
        social?.Update();
    }
    private void OpenDesktopSocial()
    {
        if(social is null)
        {
            social=new(desktopAssetRoot){Whisper=WhisperToDesktopPlayer};
            AddSubview(social);modals.Register(social,HudModalBehavior.CancelChoice|HudModalBehavior.SceneLock,social.Hide);
        }
        social.World=desktopSocialWorld;social.Directory=desktopSocialWorld?.SocialDirectory;PrepareModal();social.Frame=Bounds;social.Show();BringSubviewToFront(social);
    }
}
#endif
