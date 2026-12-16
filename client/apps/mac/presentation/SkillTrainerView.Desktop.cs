#if MACCATALYST
using CoreAnimation;
using CoreGraphics;
using Endless.Apple.Protocol;
using Endless.Apple.World;
using UIKit;

namespace Endless.Apple.iOS;

internal sealed partial class SkillTrainerView
{
    private readonly DesktopHudArt desktopArt;
    private readonly DesktopExchangePlacement desktopPlacement=new(new CGRect(49,13,284,290),new CGPoint(10,8),new CGPoint(346,19));
    private UIImage? desktopFrame;
    private bool showingOffers;
    private readonly UIButton offerMenu=new HudButton(),forgetMenu=new HudButton();
    internal Func<WorldSkills?>? OwnedSkills {get;set;}
    internal Func<WorldSkill,bool>? CanForget {get;set;}
    internal Action<WorldSkill>? ForgetRequested {get;set;}
    internal DesktopDialog? ForgetPrompt {get;set;}

    private void ConfigureDesktopTrainer()
    {
        desktopPlacement.AllowDragging(this,title);
        foreach(var menu in new[]{offerMenu,forgetMenu})
        {
            menu.SetBackgroundImage(button,UIControlState.Normal);
            menu.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);
            menu.TitleLabel!.Font=EoTypography.Body(13);
            panel.AddSubview(menu);
        }
        offerMenu.AccessibilityIdentifier="trainer-offers";
        offerMenu.SetTitle("Learn skills",UIControlState.Normal);
        offerMenu.TouchUpInside+=(_,_)=>{if(!waiting){showingOffers=true;Refresh();}};
        forgetMenu.AccessibilityIdentifier="trainer-forget";
        forgetMenu.SetTitle("Forget skill",UIControlState.Normal);
        forgetMenu.TouchUpInside+=(_,_)=>OpenDesktopForget();
        backdrop.Layer.MagnificationFilter=backdrop.Layer.MinificationFilter=CALayer.FilterNearest;
        foreach(var well in new[]{list,details})
        {
            well.BackgroundColor=UIColor.Clear;
            well.Layer.BorderWidth=0;
        }
        foreach(var label in new[]{title,status,balance,body,empty})label.Font=EoTypography.Body(12);
        title.Lines=balance.Lines=1;
        foreach(var control in new[]{back,learn,close})control.TitleLabel!.Font=EoTypography.Body(13);
    }

    private void RefreshDesktopTrainer()
    {
        var menu=current is not null && !showingOffers;
        offerMenu.Hidden=forgetMenu.Hidden=!menu;
        offerMenu.Enabled=!waiting;
        forgetMenu.Enabled=!waiting && OwnedSkills?.Invoke()?.Entries.Any(skill=>CanForget?.Invoke(skill)==true)==true;
        if(menu)list.Hidden=true;
        if(showingOffers && selected is null)
        {
            back.Hidden=false;
            back.SetTitle("Back",UIControlState.Normal);
        }
    }

    private void OpenDesktopForget()
    {
        if(current is not {} trainer || waiting || OwnedSkills?.Invoke() is not {} roster ||
            Window?.RootViewController is not {} host || host.PresentedViewController is not null)return;
        var form=new DesktopForgetSkill(ForgetPrompt,
            text=>roster.Entries.FirstOrDefault(skill=>string.Equals(catalog.Find(skill.Id)?.Name,text,StringComparison.OrdinalIgnoreCase)),
            skill=>catalog.Find(skill.Id)?.Name??"Skill",
            skill=>ReferenceEquals(current,trainer) && !Hidden && CanForget?.Invoke(skill)==true,
            skill=>ForgetRequested?.Invoke(skill))
            {ModalPresentationStyle=UIModalPresentationStyle.OverFullScreen,ModalInPresentation=true};
        host.PresentViewController(form,false,null);
    }

    private void ConfigureDesktopOffer(HudButton row,WorldSkillOffer offer)
    {
        var skill=catalog.Find(offer.SkillId);
        var name=skill?.Name??"Unknown skill";
        var description=$"{name}\n{offer.Cost:N0} Eons";
        var caption=Label(12);
        caption.Text=description;
        caption.Frame=new CGRect(53,0,174,36);
        var image=new UIImageView(skillIcon(skill?.Icon??0)){Frame=new CGRect(7,3,31,31),ContentMode=UIViewContentMode.ScaleAspectFit};
        image.Layer.MagnificationFilter=image.Layer.MinificationFilter=CALayer.FilterNearest;
        row.AddSubviews(image,caption);
        row.AccessibilityLabel=description;
    }

    private void LayoutDesktopTrainer()
    {
        if(Hidden)return;
        desktopPlacement.Apply(panel,Bounds);
        backdrop.Image=desktopFrame??=desktopArt.CropCurrent(52,0,0,284,290);
        backdrop.Frame=panel.Bounds;
        title.Frame=new CGRect(20,10,158,25);
        balance.Frame=new CGRect(180,10,81,25);
        balance.TextAlignment=UITextAlignment.Right;

        offerMenu.Frame=new CGRect(20,48,232,37);
        forgetMenu.Frame=new CGRect(20,85,232,37);
        list.Frame=details.Frame=new CGRect(15,45,251,196);
        empty.Frame=new CGRect(8,6,226,28);
        for(var i=0;i<rows.Count;i++)rows[i].Frame=new CGRect(2,3+i*37,232,37);
        list.ContentSize=new CGSize(list.Bounds.Width,rows.Count*37+3);
        icon.Frame=new CGRect(6,7,35,35);
        var height=body.SizeThatFits(new CGSize(181,nfloat.MaxValue)).Height;
        body.Frame=new CGRect(47,5,181,height);
        details.ContentSize=new CGSize(details.Bounds.Width,Math.Max(46,height+10));
        status.Frame=new CGRect(17,241,247,15);
        close.Frame=!showingOffers && selected is null?new CGRect(96,257,92,23):new CGRect(179,257,89,23);
        back.Frame=new CGRect(15,257,74,23);
        learn.Frame=new CGRect(96,257,76,23);
    }

    internal void DismissDesktopChoice()
    {
        if(selected is not null && !waiting)back.SendActionForControlEvents(UIControlEvent.TouchUpInside);
        else if(showingOffers && !waiting)ReturnToDesktopTrainerMenu();
        else close.SendActionForControlEvents(UIControlEvent.TouchUpInside);
    }

    private void ReturnToDesktopTrainerMenu()
    {
        showingOffers=false;
        Refresh();
    }

#if DEBUG
    internal void PreviewDesktopForget()=>forgetMenu.SendActionForControlEvents(UIControlEvent.TouchUpInside);
    internal void PreviewDesktopOffers()=>offerMenu.SendActionForControlEvents(UIControlEvent.TouchUpInside);
    internal void PreviewDesktopReview()
    {
        if(rows.Count==0)throw new InvalidOperationException("Expected trainer offers.");
        rows[0].SendActionForControlEvents(UIControlEvent.TouchUpInside);
        learn.SendActionForControlEvents(UIControlEvent.TouchUpInside);
        if(!review || !learn.Enabled || body.Text?.Contains("100 Eons")!=true)
            throw new InvalidOperationException("The trainer review did not show its quoted price.");
    }
#endif
}
#endif
