#if MACCATALYST
using CoreGraphics;
using Endless.Apple.Protocol;
using Endless.Apple.World;
using UIKit;

namespace Endless.Apple.iOS;

internal sealed class DesktopForgetSkill(DesktopDialog? prompt,Func<string,WorldSkill?> find,
    Func<WorldSkill,string> name,Func<WorldSkill,bool> allowed,Action<WorldSkill> forget):DesktopServiceForm(null)
{
    private WorldSkill? selected;
#if DEBUG
    private UITextField? previewInput;
    private UIButton? previewReview,previewConfirm;
    internal void PreviewReview(string skillName)
    {
        previewInput!.Text=skillName;
        previewReview!.SendActionForControlEvents(UIControlEvent.TouchUpInside);
        if(selected is null || previewConfirm?.Enabled!=true)
            throw new InvalidOperationException("Expected a reviewed permanent skill removal.");
    }
    internal void PreviewConfirm()=>previewConfirm!.SendActionForControlEvents(UIControlEvent.TouchUpInside);
#endif

    protected override CGSize? MaximumFormSize=>new CGSize(430,270);

    protected override void Draw()
    {
        View!.BackgroundColor=UIColor.Black.ColorWithAlpha(.45f);
        Label(prompt?.Title??"Forget skill",true);
        if(selected is {} skill)
        {
            Label($"Permanently forget {name(skill)}?");
            var confirm=Button("Forget permanently",()=>
            {
                if(!allowed(skill))return;
                DismissViewController(false,null);
                forget(skill);
            });
            confirm.Enabled=allowed(skill);
#if DEBUG
            previewConfirm=confirm;
#endif
        }
        else
        {
            Label(prompt?.Text??"Enter the full name of the skill you want to remove permanently.");
            var input=Input("Skill name");
            var status=Label("");
            var review=Button("Review",()=>
            {
                if(find(input.Text?.Trim()??"") is not {} candidate || !allowed(candidate))
                {
                    status.Text="That skill is not available to forget.";
                    View.SetNeedsLayout();
                    return;
                }
                input.ResignFirstResponder();
                selected=candidate;
                Clear();
                Draw();
                View.SetNeedsLayout();
            });
#if DEBUG
            previewInput=input;previewReview=review;
#endif
        }
        DismissButton("Cancel",()=>DismissViewController(false,null));
    }
}
#endif
