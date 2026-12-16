#if MACCATALYST
using CoreAnimation;
using CoreGraphics;
using Endless.Apple.Protocol;
using UIKit;
namespace Endless.Apple.iOS;

internal sealed class DesktopQuestReward : UIView
{
    private readonly UIImage atlas;
    private readonly UILabel title,taskText;
    private readonly UIImageView banner;
    private readonly (UIImageView Icon,UILabel Amount)[] rows=new (UIImageView,UILabel)[2];
    internal DesktopQuestReward(string root)
    {
        UserInteractionEnabled=false;AccessibilityIdentifier="desktop-quest-reward";IsAccessibilityElement=true;
        atlas=NativeWorldImage.CreateTransparent(ClientAssets.For(root).Archive("gfx/gfx003.egf").Bitmap(41));
        banner=Sprite(new(50,0,291,40),new(0,0,291,40));
        title=Text(new(0,15,291,25));
        taskText=Text(new(-45,0,381,46));taskText.Lines=2;taskText.Hidden=true;
        for(int i=0;i<rows.Length;i++)
        {
            var icon=Sprite(new(50+i*25,82,24,21),new(104,46+i*24,24,21));
            var amount=Text(new(137,46+i*24,104,21));amount.TextAlignment=UITextAlignment.Left;
            rows[i]=(icon,amount);
        }
    }
    private UIImageView Sprite(CGRect source,CGRect dest)
    {
        var view=new UIImageView(atlas){Frame=dest};
        view.Layer.ContentsRect=new(source.X/atlas.Size.Width,source.Y/atlas.Size.Height,
            source.Width/atlas.Size.Width,source.Height/atlas.Size.Height);
        view.Layer.MagnificationFilter=CALayer.FilterNearest;AddSubview(view);return view;
    }
    private UILabel Text(CGRect frame)
    {
        var label=new UILabel{Frame=frame,Font=EoTypography.Body(12),TextColor=UIColor.White,TextAlignment=UITextAlignment.Center,
            ShadowColor=UIColor.Black,ShadowOffset=new CGSize(1,1),AdjustsFontSizeToFitWidth=true};
        AddSubview(label);return label;
    }
    internal void Show(WorldQuestReward value,string name)
    {
        taskText.Hidden=true;banner.Hidden=title.Hidden=false;
        title.Text=$"‘{name}’";int line=0;
        for(int i=0;i<rows.Length;i++)
        {
            var (icon,label)=rows[i];int amount=i==0?value.Experience:value.Bonus;
            icon.Hidden=label.Hidden=amount<=0;if(amount<=0)continue;
            int y=46+line++*24;
            icon.Frame=new CGRect(104,y,24,21);label.Frame=new CGRect(137,y,104,21);label.Text=$"+{amount:N0}";
        }
        AccessibilityLabel=$"{name}, quest reward. {value.Experience} experience. Bonus {value.Bonus}.";
    }
    internal void ShowTask(string message)
    {
        banner.Hidden=title.Hidden=true;
        foreach(var (icon,label) in rows)icon.Hidden=label.Hidden=true;
        taskText.Hidden=false;taskText.Text=message;AccessibilityLabel=message;
    }

}
public sealed partial class GameHudView
{
    private DesktopQuestReward? questRewardDisplay;
    private WorldQuestReward? displayedReward;
    private WorldQuestTaskNotice? displayedTask;
    internal void UpdateQuestReward(WorldQuestReward? value,WorldQuestTaskNotice? task)
    {
        if(ReferenceEquals(value,displayedReward) && ReferenceEquals(task,displayedTask))return;
        displayedReward=value;displayedTask=task;
        if(value is null && task is null){if(questRewardDisplay is {} old)old.Hidden=true;return;}
        if(questRewardDisplay is null)
        {
            questRewardDisplay=new(desktopAssetRoot){Frame=new CGRect((World.Bounds.Width-291)/2,World.Bounds.Height/2,291,92),
                AutoresizingMask=UIViewAutoresizing.FlexibleLeftMargin|UIViewAutoresizing.FlexibleRightMargin|
                    UIViewAutoresizing.FlexibleTopMargin|UIViewAutoresizing.FlexibleBottomMargin};
            World.AddSubview(questRewardDisplay);
        }
        var frame=questRewardDisplay.Frame;
        frame.Y=World.Bounds.Height*(value is null?260:160)/300;
        questRewardDisplay.Frame=frame;questRewardDisplay.Hidden=false;
        if(value is not null)questRewardDisplay.Show(value,questCatalog.Find(value.QuestId)??$"Quest {value.QuestId}");
        else questRewardDisplay.ShowTask(task!.Message(questCatalog.Find));
    }
}
#endif
