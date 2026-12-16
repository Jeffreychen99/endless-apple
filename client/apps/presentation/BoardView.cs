using CoreGraphics;
using UIKit;
using Endless.Apple.Protocol;
namespace Endless.Apple.iOS;

internal sealed partial class BoardView:UIView
{
    private readonly UIView panel=new();
    private readonly UIImageView backdrop;
    private readonly UIScrollView scroll=new();
    private readonly UILabel title=Label(18),status=Label(14),body=Label(16);
    private readonly UIButton close=new HudButton(),back=new HudButton(),write=new HudButton(),delete=new HudButton();
    private readonly UIImage wood,button;
    private readonly List<UIButton> rows=new();
    private readonly BoardComposerView composer;
    public nfloat KeyboardTop {get;set;}=nfloat.MaxValue;
    public Func<WorldBoard,WorldBoardEntry,bool>? CanDelete {get;set;}
    public event Action<WorldBoard,WorldBoardEntry>? DeleteRequested;
    private int selectedId;
    private bool deleting;
    public Func<bool>? CanWrite {get;set;}
    public event Action<WorldBoard,WorldBoardDraft>? WriteRequested;
    private WorldBoard? board;
    private WorldBoardPost? post;
    private bool waiting,reading;
    private string? selectedTitle;
    public event Action? Closed;
    public event Action<int>? PostRequested;
    private static UILabel Label(nfloat size)=>new(){Font=EoTypography.Body(size),TextColor=UIColor.FromRGB(245,225,178),Lines=0};
    public BoardView(string root)
    {
        PanelOutsideDismiss.Install(this,close);
        Hidden=true;AccessibilityIdentifier="notice-board";AccessibilityViewIsModal=true;
        wood=new DesktopLoginArt(root).CleanPanel();var hudArt=new DesktopHudArt(root);button=hudArt.Button();
        backdrop=new UIImageView(wood){UserInteractionEnabled=false};panel.AddSubview(backdrop);AddSubview(panel);panel.AddSubviews(title,status,scroll,back,close,write,delete);scroll.AddSubview(body);
        scroll.BackgroundColor=UIColor.FromRGB(49,38,22);scroll.Layer.BorderWidth=2;scroll.Layer.BorderColor=UIColor.FromRGB(45,29,11).CGColor;
        title.Text="Notice board";status.AccessibilityIdentifier="board-status";body.AccessibilityIdentifier="board-post-text";
        foreach(var b in new[]{back,close,write,delete})
        {b.SetBackgroundImage(button,UIControlState.Normal);b.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);EoTypography.StyleAction(b,16.5f);}
        composer=new(wood,button,new DesktopLoginArt(root).WoodBoard());AddSubview(composer);composer.CanPost=()=>CanWrite?.Invoke()==true;composer.Requested+=(value,draft)=>WriteRequested?.Invoke(value,draft);
        write.SetTitle("Write",UIControlState.Normal);write.AccessibilityIdentifier="board-write";write.TouchUpInside+=(_,_)=>{if(board is {} value && CanWrite?.Invoke()==true)composer.Show(value);};
        delete.SetTitle("Delete",UIControlState.Normal);delete.AccessibilityIdentifier="board-delete";delete.TouchUpInside+=(_,_)=>
        {
            if(board is not {} current || current.Entries.FirstOrDefault(e=>e.Id==selectedId) is not {} entry || CanDelete?.Invoke(current,entry)!=true)return;
            if(!deleting){deleting=true;Refresh();return;}
            deleting=reading=false;DeleteRequested?.Invoke(current,entry);Refresh();
        };
        back.SetTitle("Back",UIControlState.Normal);back.AccessibilityIdentifier="board-back";back.TouchUpInside+=(_,_)=>{if(deleting)deleting=false;else reading=false;Refresh();};
#if MACCATALYST
        ConfigureDesktop(hudArt);
#endif
        close.SetTitle("Close",UIControlState.Normal);close.AccessibilityIdentifier="board-close";close.TouchUpInside+=(_,_)=>{composer.Hide();Hidden=true;Closed?.Invoke();};
    }
    public void Update(WorldBoard? value,WorldBoardPost? message,string? feedback,bool pending,bool visible)
    {
        if(!visible && Hidden && board is null && value is null)return;
        if(Hidden && visible){reading=deleting=false;scroll.ContentOffset=CGPoint.Empty;}
        var changed=!ReferenceEquals(board,value);board=value;post=message;waiting=pending;status.Text=feedback;Hidden=!visible;
        if(changed)
        {
            reading=deleting=false;
            foreach(var row in rows){row.RemoveFromSuperview();row.Dispose();}rows.Clear();
            if(value is not null)foreach(var entry in value.Entries)
            {
                var row=new HudButton{IsTextAction=false,AccessibilityIdentifier=$"board-post-{entry.Id}"};
#if MACCATALYST
                StyleDesktopRow(row,entry);
#else
                row.SetBackgroundImage(button,UIControlState.Normal);row.SetTitle(entry.Title+"\n"+entry.Author,UIControlState.Normal);
#endif
                row.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);
#if MACCATALYST
                row.TitleLabel!.Font=EoTypography.Body(12);row.TitleLabel.LineBreakMode=UILineBreakMode.TailTruncation;
#else
                row.TitleLabel!.Font=EoTypography.Body(15.5f);row.TitleLabel.Lines=2;
#endif
                row.TouchUpInside+=(_,_)=>{reading=true;deleting=false;selectedId=entry.Id;selectedTitle=entry.Title;PostRequested?.Invoke(entry.Id);Refresh();};
                rows.Add(row);scroll.AddSubview(row);
            }
        }
        composer.Update(value,visible && !pending && CanWrite?.Invoke()==true);Refresh();
    }
    public void CancelComposition()=>composer.Hide();
    private void Refresh()
    {
        write.Hidden=reading || board is null;write.Enabled=!waiting && CanWrite?.Invoke()==true;
        var entry=board?.Entries.FirstOrDefault(e=>e.Id==selectedId);delete.Hidden=!reading || entry is null || CanDelete?.Invoke(board!,entry)!=true;delete.Enabled=!waiting;delete.SetTitle(deleting?"Delete notice":"Delete",UIControlState.Normal);
        title.Text=deleting?"Delete notice?":reading?selectedTitle??"Notice":"Notice board";back.Hidden=!reading;back.Enabled=!waiting;
        foreach(var row in rows){row.Hidden=reading;row.Enabled=!waiting;}
        body.Hidden=!reading && (board is null || board.Entries.Count>0);
        body.Text=deleting?$"Delete {selectedTitle}\nby {entry?.Author}?\n\nThis removes it from the public board.":reading?((post?.Id==selectedId?post.Text:null)??(waiting?"Loading notice…":"Notice unavailable.")):"No notices.";
#if MACCATALYST
        RefreshDesktop(entry);
#endif
        SetNeedsLayout();
    }
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();composer.Frame=Bounds;composer.KeyboardTop=KeyboardTop;composer.SetNeedsLayout();
#if MACCATALYST
#if DEBUG
        if(!previewPhoneLayout){LayoutDesktop();return;}
#else
        LayoutDesktop();return;
#endif
#endif
        LayoutPhone();
    }
    private void LayoutPhone()
    {
        var w=Math.Min(430,Bounds.Width-24);var h=Math.Min(540,Bounds.Height-SafeAreaInsets.Top-SafeAreaInsets.Bottom-24);
        panel.Frame=new CGRect((Bounds.Width-w)/2,SafeAreaInsets.Top+12,w,h);backdrop.Frame=panel.Bounds;
        title.Frame=new CGRect(16,12,w-32,44);status.Frame=new CGRect(16,58,w-32,44);scroll.Frame=new CGRect(16,106,w-32,h-(delete.Hidden?176:230));
        if(reading || rows.Count==0)
        {var size=body.SizeThatFits(new CGSize(w-48,nfloat.MaxValue));body.Frame=new CGRect(8,8,w-48,Math.Max(30,size.Height));scroll.ContentSize=new CGSize(w-32,body.Frame.Height+16);}
        else
        {for(var i=0;i<rows.Count;i++)rows[i].Frame=new CGRect(4,4+i*68,w-40,62);scroll.ContentSize=new CGSize(w-32,rows.Count*68+8);}
        delete.Frame=new CGRect(16,h-112,w-32,44);
        var half=(w-44)/2;back.Frame=write.Frame=new CGRect(16,h-58,half,44);close.Frame=new CGRect(w/2+6,h-58,half,44);
    }
#if DEBUG
    private bool previewPhoneLayout;
    internal void PreviewReading(UIImage frame,UIImage plaque)
    {
        previewPhoneLayout=true;Hidden=false;reading=true;backdrop.Image=frame;
        title.Text="Notice board";title.Font=EoTypography.Body(18);
        status.Text="Village news";status.Font=EoTypography.Body(14);
        body.Font=EoTypography.Body(16);body.Hidden=false;
        body.Text="Welcome, travelers!\n\nMeet beside the village fountain for today's gathering. Bring your favorite equipment and leave room in your bag.\n\nEveryone is welcome.";
        scroll.BackgroundColor=UIColor.FromRGB(49,38,22);scroll.Layer.BorderWidth=2;
        scroll.Layer.BorderColor=UIColor.FromRGB(45,29,11).CGColor;
        write.Hidden=delete.Hidden=true;back.Hidden=false;
        foreach(var action in new[]{back,close,write,delete})
        {action.SetBackgroundImage(plaque,UIControlState.Normal);EoTypography.StyleAction(action,16.5f);}
#if MACCATALYST
        author.Hidden=true;
#endif
    }
#endif
    protected override void Dispose(bool disposing)
    {if(disposing){composer.Dispose();
#if MACCATALYST
        DisposeDesktop();
#endif
        foreach(var row in rows)row.Dispose();wood.Dispose();button.Dispose();}base.Dispose(disposing);}
}
