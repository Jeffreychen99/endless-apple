using CoreGraphics;
using Foundation;
using UIKit;
using Endless.Apple.Protocol;
using Endless.Apple.World;
namespace Endless.Apple.iOS;

internal sealed class QuestDialogueView : UIView
{
    private readonly UIView panel=new();
    private readonly UIImageView portrait=new(){ContentMode=UIViewContentMode.ScaleAspectFit,UserInteractionEnabled=false};
    private readonly NpcCatalog npcs;
    private readonly QuestCatalog quests;
    private readonly string assetRoot;
    private int portraitId=-1;
    private readonly UILabel title=new(){Font=EoTypography.Body(16.5f),TextColor=UIColor.FromRGB(245,225,178),Lines=2};
    private readonly UIScrollView scroll=new();
    private readonly UILabel moreAbove=new(){Text="▴",TextColor=UIColor.FromRGB(237,207,126),Font=EoTypography.Body(18),TextAlignment=UITextAlignment.Center,UserInteractionEnabled=false};
    private readonly UILabel moreBelow=new(){Text="▾",TextColor=UIColor.FromRGB(237,207,126),Font=EoTypography.Body(18),TextAlignment=UITextAlignment.Center,UserInteractionEnabled=false};
    private void UpdateScrollCues()
    {
        moreAbove.Hidden=scroll.ContentOffset.Y<=1;
        moreBelow.Hidden=scroll.ContentOffset.Y+scroll.Bounds.Height>=scroll.ContentSize.Height-1;
    }
    private readonly UILabel speech=new(){Font=EoTypography.Body(16.5f),TextColor=UIColor.FromRGB(245,225,178),Lines=0};
    private readonly UIButton close=new HudButton(),ok=new HudButton();
    private readonly UIButton closeWindow;
    private readonly List<UIButton> choices=[];
    private readonly UIImage wood,button,control;
    private WorldQuestDialog? current;
    public event Action<int?>? Reply;
    public event Action<int>? QuestSelected;
    public event Action? Dismissed;
    public QuestDialogueView(string root)
    {
        assetRoot=root;npcs=ClientAssets.For(root).Store.Npcs;quests=ClientAssets.For(root).Store.Quests;
        portrait.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;
        portrait.Layer.MinificationFilter=CoreAnimation.CALayer.FilterNearest;
        Hidden=true;AccessibilityViewIsModal=true;AccessibilityIdentifier="quest-dialogue";
        wood=new DesktopLoginArt(root).CleanPanel();button=new DesktopHudArt(root).Button();control=new DesktopHudArt(root).ControlButton();
        closeWindow=WindowCloseButton.Create(control,"dialogue-close","Close dialogue",Dismiss);
        PanelOutsideDismiss.Install(this,closeWindow);
        var background=new UIImageView(wood){AutoresizingMask=UIViewAutoresizing.FlexibleWidth|UIViewAutoresizing.FlexibleHeight};
        panel.AddSubview(background);AddSubview(panel);
        scroll.BackgroundColor=UIColor.FromRGB(49,38,22);scroll.Layer.BorderWidth=1;scroll.Layer.BorderColor=UIColor.FromRGB(164,126,62).CGColor;
        title.BackgroundColor=UIColor.FromRGB(49,38,22);title.Layer.BorderWidth=1;title.Layer.BorderColor=UIColor.FromRGB(164,126,62).CGColor;
        panel.AddSubviews(title,scroll,moreAbove,moreBelow,close,ok,closeWindow);
        scroll.Scrolled+=(_,_)=>UpdateScrollCues();scroll.AddSubviews(portrait,speech);
        foreach(var b in new[]{close,ok})
        {
            b.SetBackgroundImage(button,UIControlState.Normal);EoTypography.StyleAction(b,16.5f);
            b.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);
        }
        close.SetAttributedTitle(EoTypography.Title("Cancel",18),UIControlState.Normal);
        ok.SetAttributedTitle(EoTypography.Title("OK",18),UIControlState.Normal);
        close.TouchUpInside+=(_,_)=>Dismiss();
        ok.TouchUpInside+=(_,_)=>Send(null);
    }
    private void Dismiss(){Hidden=true;current=null;Dismissed?.Invoke();}
    private void Send(int? id)
    {
        if(current is null)return;
        current=null;ok.Enabled=false;foreach(var b in choices)b.Enabled=false;Reply?.Invoke(id);
    }
    public void Update(WorldQuestDialog? dialog,string? status)
    {
        if(dialog is null)
        {
            if(status is null){Hidden=true;current=null;return;}
            Hidden=false;title.Text=" Conversation";speech.Text=status;current=null;ok.Enabled=false;
            foreach(var b in choices){b.RemoveFromSuperview();b.Dispose();}choices.Clear();SetNeedsLayout();return;
        }
        if(ReferenceEquals(dialog,current))return;
        current=dialog;Hidden=false;ok.Enabled=true;
        var questTitle=dialog.Title(quests.Find);
        var npcName=npcs.Name(dialog.NpcDefinitionId);
        title.Text=string.IsNullOrWhiteSpace(npcName)?$" {questTitle}":$" {npcName}\n {questTitle}";
        UpdatePortrait(dialog.NpcDefinitionId);
        speech.Text=string.Join("\n\n",dialog.Pages);
        foreach(var b in choices){b.RemoveFromSuperview();b.Dispose();}choices.Clear();
        foreach(var quest in dialog.Titles)
        {
            if(dialog.Titles.Count==1 && quest.Id==dialog.QuestId)continue;
            var b=DialogueChoice(string.IsNullOrWhiteSpace(quest.Title)?quests.Find(quest.Id) ?? $"Quest {quest.Id}":quest.Title);
            b.Enabled=quest.Id!=dialog.QuestId;
            b.TouchUpInside+=(_,_)=>{current=null;foreach(var option in choices)option.Enabled=false;ok.Enabled=false;QuestSelected?.Invoke(quest.Id);};
            choices.Add(b);scroll.AddSubview(b);
        }
        foreach(var choice in dialog.Choices)
        {
            var b=DialogueChoice(choice.Text);
            b.TouchUpInside+=(_,_)=>Send(choice.Id);choices.Add(b);scroll.AddSubview(b);
        }
        scroll.ContentOffset=CGPoint.Empty;SetNeedsLayout();
    }
    private static HudButton DialogueChoice(string text)
    {
        // Original client responses are underlined prose, not single-line action plaques.
        var b=new HudButton{IsTextAction=false,HorizontalAlignment=UIControlContentHorizontalAlignment.Left};
        foreach(var state in new[]{UIControlState.Normal,UIControlState.Disabled})
        {
            using var caption=new NSAttributedString(text,new UIStringAttributes{
                Font=EoTypography.Body(16.5f),UnderlineStyle=NSUnderlineStyle.Single,
                ForegroundColor=state==UIControlState.Disabled?UIColor.FromRGB(143,123,87):UIColor.FromRGB(245,225,178)});
            b.SetAttributedTitle(caption,state);
        }
        b.TitleLabel!.Lines=0;b.TitleLabel.AdjustsFontSizeToFitWidth=false;
        b.TitleLabel.LineBreakMode=UILineBreakMode.WordWrap;b.TitleLabel.TextAlignment=UITextAlignment.Left;
        return b;
    }
#if DEBUG
    internal void PreviewMaterials(UIImage panelArt,UIImage actionArt,UIImage controlArt)
    {
        ((UIImageView)panel.Subviews[0]).Image=panelArt;
        close.SetBackgroundImage(actionArt,UIControlState.Normal);ok.SetBackgroundImage(actionArt,UIControlState.Normal);
        closeWindow.SetBackgroundImage(controlArt,UIControlState.Normal);
    }
#endif
    private void UpdatePortrait(int definition)
    {
        if(portraitId==definition)return;
        portraitId=definition;var previous=portrait.Image;portrait.Image=null;previous?.Dispose();
        var graphic=npcs.Graphic(definition);
        if(graphic is <=0 or >1600)return;
        // Same current-client standing frame used by the world renderer; no invented portrait.
        var raster=ClientAssets.For(assetRoot).Archive("gfx/gfx024.egf").OptionalBitmap((graphic-1)*40+1);
        if(raster is null)return;
        using var data=NSData.FromArray(WorldRenderer.Png(raster));
        portrait.Image=UIImage.LoadFromData(data);
        portrait.AccessibilityLabel=npcs.Name(definition);
    }
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();var width=Math.Min(430,Bounds.Width-24);var height=Math.Min(400,Bounds.Height-SafeAreaInsets.Top-SafeAreaInsets.Bottom-40);
        panel.Frame=new CGRect((Bounds.Width-width)/2,SafeAreaInsets.Top+Math.Max(16,(Bounds.Height-SafeAreaInsets.Top-SafeAreaInsets.Bottom-height)/2),width,height);
        panel.Subviews[0].Frame=panel.Bounds;title.Frame=new CGRect(16,12,width-92,44);closeWindow.Frame=new CGRect(width-60,12,44,44);
        scroll.Frame=new CGRect(16,60,width-46,height-132);
        moreAbove.Frame=new CGRect(width-28,60,14,20);moreBelow.Frame=new CGRect(width-28,height-92,14,20);
        var portraitWidth=portrait.Image is null?0:60;
        portrait.Frame=new CGRect(10,12,portraitWidth,96);
        var textX=portraitWidth>0?80:10;
        var textWidth=scroll.Bounds.Width-textX-10;var size=speech.SizeThatFits(new CGSize(textWidth,nfloat.MaxValue));
        speech.Frame=new CGRect(textX,10,textWidth,size.Height);var y=size.Height+22;
        foreach(var b in choices){var h=Math.Max(44,b.TitleLabel!.SizeThatFits(new CGSize(textWidth,nfloat.MaxValue)).Height+16);b.Frame=new CGRect(textX,y,textWidth,h);y+=(nfloat)h+4;}
        scroll.ContentSize=new CGSize(scroll.Bounds.Width,Math.Max(y+12,portraitWidth>0?120:0));
        UpdateScrollCues();
        close.Frame=new CGRect(16,height-58,(width-44)/2,44);ok.Frame=new CGRect(width/2+6,height-58,(width-44)/2,44);
    }
    protected override void Dispose(bool disposing){if(disposing){portrait.Image?.Dispose();wood.Dispose();button.Dispose();control.Dispose();}base.Dispose(disposing);}
}
