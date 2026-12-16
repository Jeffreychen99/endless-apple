#if MACCATALYST
using CoreAnimation;
using CoreGraphics;
using Foundation;
using Endless.Apple.Protocol;
using Endless.Apple.World;
using UIKit;
namespace Endless.Apple.iOS;

internal sealed partial class DesktopClassProgress(string root,RechargedWorldState world,ClassCatalog classes,SkillsView skills,
    WorldArtwork? artwork,WorldActor? actor,IReadOnlyList<ClassProgress> initial):DesktopBitmapPanel(root,83,new CGRect(105,43,405,250),tabWidth:24)
{
    private enum Page {Progress,General,Class,Attributes,Classes}
    private readonly List<UIView> transient=[];
    private readonly UIImageView portrait=new(){Frame=new CGRect(33,81,71,96),ContentMode=UIViewContentMode.ScaleAspectFit};
    private UIImage? portraitImage;
    private Page page=Page.Class;
    private int selected=Math.Clamp(world.ConfirmedClassId??1,1,7),direction=actor?.Direction??0;
    private (IReadOnlyList<ClassProgress>?,WorldSkills?,WorldAttributes?,WorldPointBalances?,bool,string?) last;
    private static readonly Lazy<ClassExperienceTables?> thresholds=new(()=>
    {
        try{return ClassExperienceTables.Load(ClientBundle.WorldAssets);}
        catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException){return null;}
    });
    private string ClassName(int id)=>classes.Find(id)??$"Class {id}";
    private T Show<T>(T view) where T:UIView {transient.Add(view);return view;}
    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        portrait.Layer.MagnificationFilter=CALayer.FilterNearest;portrait.UserInteractionEnabled=true;
        portrait.AddGestureRecognizer(new UITapGestureRecognizer(()=>{direction=(direction+1)%4;DrawPortrait();}));
        Canvas.AddSubview(portrait);DrawPortrait();
        DismissButton("Close",new CGRect(157,211,90,31),()=>{world.CloseClassProgress();DismissViewController(false,null);});
        if(world.Skills is null)world.RequestSkills();
        Draw();
    }
    private void DrawPortrait()
    {
        if(actor is null || artwork is null)return;
        using var data=NSData.FromArray(WorldRenderer.Png(WorldRenderer.Portrait(actor with {Direction=direction},artwork)));
        var previous=portraitImage;portrait.Image=portraitImage=UIImage.LoadFromData(data);previous?.Dispose();
    }
    private void Select(Page next)
    {
        page=next;Array.Clear(deltas);Draw();
    }
    private void Draw()
    {
        foreach(var v in transient){v.RemoveFromSuperview();v.Dispose();}transient.Clear();
        last=(world.ClassProgressRows,world.Skills,world.Attributes,world.Points,world.StatSpendPending,world.StatSpendStatus);
        var names=new[]{"Progress","General skills","Class skills","Attributes","Classes"};
        Show(Text(ClassName(selected)+"   /   "+names[(int)page],new CGRect(21,8,356,28)));
        Show(Text(actor?.Name??"",new CGRect(27,172,102,23))).TextAlignment=UITextAlignment.Center;
        for(int i=0;i<names.Length;i++)
        {
            if(i==4 && (world.ConfirmedClassId??1)<2)break;
            var next=(Page)i;
            var b=Show(Button("",new CGRect(400,52+i*26+(i==4?4:0),26,25),()=>Select(next)));
            b.AccessibilityLabel=names[i];b.BackgroundColor=i==(int)page?UIColor.FromRGB(107,80,46):UIColor.FromRGB(56,44,31);
            using var image=new DesktopHudArt(AssetRoot).Crop(83,16+15*i,290,13,14);
            b.SetImage(image.ImageWithRenderingMode(UIImageRenderingMode.AlwaysOriginal),UIControlState.Normal);
            b.ImageView!.Layer.MagnificationFilter=CALayer.FilterNearest;
        }
        switch(page)
        {
            case Page.Progress:
                var rows=world.ClassProgressRows??initial;
                if(selected<=rows.Count)
                {
                    var row=rows[selected-1];var caps=classes.ProgressCaps(selected);
                    Progress("Training",row.TrainingLevel,row.TrainingTotal,caps?.Training??0,false,52);
                    Progress("Knowledge",row.KnowledgeLevel,row.KnowledgeTotal,caps?.Knowledge??0,true,127);
                }
                break;
            case Page.General: case Page.Class: SkillGrid();break;
            case Page.Attributes: DrawTraining();break;
            case Page.Classes:
                for(int id=2;id<=Math.Min(7,classes.Count);id++)
                {
                    int chosen=id;
                    Show(Button(ClassName(id),new CGRect(146,49+24*(id-2),209,23),()=>{selected=chosen;Select(Page.Progress);}));
                }
                break;
        }
    }
    private void Progress(string title,int level,int total,int cap,bool knowledge,int y)
    {
        var shown=thresholds.Value?.Display(level,total,cap,knowledge);
        Show(Text($"{title}   Lv {level}",new CGRect(151,y,205,19)));
        Show(Text($"{shown?.Total??total:N0}    TNL  {shown?.NextLevel??0:N0}",new CGRect(151,y+19,205,18)));
        var bar=Show(new UIProgressView(UIProgressViewStyle.Default){Frame=new CGRect(151,y+40,198,5),
            ProgressTintColor=UIColor.FromRGB(200,164,100),Progress=(float)(thresholds.Value?.Fraction(level,total,cap,knowledge)??0)});
        Canvas.AddSubview(bar);
    }
    private void SkillGrid()
    {
        var list=Show(new UIScrollView{Frame=new CGRect(153,51,216,148)});
        Canvas.AddSubview(list);int count=0;
        var owned=(world.Skills?.Entries??[]).Select(s=>s.Id).ToHashSet();
        var caption=Show(Text("",new CGRect(16,211,137,31)));
        for(int id=1;id<=skills.Catalog.Count;id++)
        {
            var skill=skills.Catalog.Find(id);
            if(skill is null || skill.ClassId!=(page==Page.General?0:selected) || !skill.ShowInClassWindow && !owned.Contains(id))continue;
            int index=count++;
            var tile=new UIView{Frame=new CGRect(8+48*(index%4),5+48*(index/4),45,45),BackgroundColor=UIColor.FromRGB(54,44,32)};
            var icon=new UIImageView(skills.Icon(skill.Icon)){Frame=new CGRect(3,3,39,39),ContentMode=UIViewContentMode.ScaleAspectFit,
                Alpha=owned.Contains(id)?1f:.45f,UserInteractionEnabled=true,AccessibilityLabel=skill.Name};
            icon.Layer.MagnificationFilter=CALayer.FilterNearest;
            icon.AddGestureRecognizer(new UITapGestureRecognizer(()=>caption.Text=skill.Name));
            if(owned.Contains(id))skills.EnableDesktopSpellDrag(icon,id);
            tile.AddSubview(icon);list.AddSubview(tile);
        }
        if(count==0)Show(Text("No skills to display.",new CGRect(154,65,197,24)));
        list.ContentSize=new CGSize(210,Math.Max(148,((count+3)/4)*48+6));
    }
    internal void Refresh()
    {
        if(!IsViewLoaded)return;
        var now=(world.ClassProgressRows,world.Skills,world.Attributes,world.Points,world.StatSpendPending,world.StatSpendStatus);
        if(last==now)return;
        if(last.Item3!=now.Attributes || last.Item4!=now.Points)Array.Clear(deltas);
        Draw();
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing){portrait.Image=null;portraitImage?.Dispose();}
        base.Dispose(disposing);
    }
}
public sealed partial class GameHudView
{
#if DEBUG
    internal void PreviewClassProgress(WorldActor actor,WorldArtwork artwork,IReadOnlyList<ClassProgress> rows)
    {
        var panel=new DesktopClassProgress(desktopAssetRoot,new RechargedWorldState(actor.Id),ClassCatalog.Load(desktopAssetRoot),
            skills,artwork,actor,rows){ModalPresentationStyle=UIModalPresentationStyle.OverFullScreen};
        Window?.RootViewController?.PresentViewController(panel,false,null);
    }
#endif
    private DesktopClassProgress? classProgress;
    internal void UpdateClassProgress(RechargedWorldState world,ClassCatalog classes,WorldArtwork? artwork)
    {
        if(world.ClassProgressRows is not {} rows || sceneLocked || world.HumanVerificationRequired)
        {
            if(classProgress is {} old){classProgress=null;old.DismissViewController(false,old.Dispose);}
            return;
        }
        if(classProgress is {} visible){visible.Refresh();return;}
        if(Window?.RootViewController is not {} host || host.PresentedViewController is not null)return;
        classProgress=new(desktopAssetRoot,world,classes,skills,artwork,world.Player,rows){ModalPresentationStyle=UIModalPresentationStyle.OverFullScreen};
        StopControls();host.PresentViewController(classProgress,false,null);
    }
}
#endif
