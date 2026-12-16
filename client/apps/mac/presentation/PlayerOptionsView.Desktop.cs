#if MACCATALYST
using CoreGraphics;
using Endless.Apple.Protocol;
using UIKit;
namespace Endless.Apple.iOS;

internal sealed partial class PlayerOptionsView
{
    internal Action<string>? Whisper;
    internal Action<WorldActor,SocialListKind>? EditContact;
    internal Action<WorldActor>? Report;
    private readonly List<UIImage> desktopImages=[];
    private UIButton[] desktopActions=[];
    private void SetupDesktopActions(DesktopHudArt art,UIImageView background)
    {
        background.Hidden=true;name.Hidden=true;
        UIButton Extra(string label,Action<WorldActor> action)
        {
            var button=new HudButton{AccessibilityLabel=label};panel.AddSubview(button);
            button.TouchUpInside+=(_,_)=>{if(Target is {} target){Hide();action(target);}};
            return button;
        }
        desktopActions=[inspect,join,invite,trade,Extra("Whisper",a=>Whisper?.Invoke(a.Name)),
            Extra("Friend",a=>EditContact?.Invoke(a,SocialListKind.Friends)),Extra("Ignore",a=>EditContact?.Invoke(a,SocialListKind.Ignored)),
            Extra("Report",a=>Report?.Invoke(a))];
        var labels=new[]{"Paperdoll","Ask to join party","Invite to party","Trade","Whisper","Friend","Ignore","Report"};
        var plaque=art.Button();desktopImages.Add(plaque);
        for(int i=0;i<desktopActions.Length;i++)
        {
            var b=desktopActions[i];b.ViewWithTag(1)?.RemoveFromSuperview();
            b.SetTitle(labels[i],UIControlState.Normal);EoTypography.StyleAction(b,11);
            b.SetBackgroundImage(plaque,UIControlState.Normal);b.SetBackgroundImage(plaque,UIControlState.Disabled);
            b.AddGestureRecognizer(new UIHoverGestureRecognizer(g=>b.Selected=b.Enabled && g.State is UIGestureRecognizerState.Began or UIGestureRecognizerState.Changed));
        }
        panel.BackgroundColor=UIColor.Black;
        var frame=new DesktopLoginArt(ClientBundle.WorldAssets).CleanPanel();desktopImages.Add(frame);
        var backing=new UIImageView(frame){UserInteractionEnabled=false,AutoresizingMask=UIViewAutoresizing.FlexibleWidth|UIViewAutoresizing.FlexibleHeight};
        backing.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;panel.InsertSubview(backing,0);
    }
    private void LayoutDesktopActions()
    {
        var scale=Math.Clamp(Bounds.Width/640,1,2);
        var width=152*scale;var height=192*scale;
        panel.Frame=new CGRect(Math.Clamp(anchor.X,0,Math.Max(0,Bounds.Width-width)),Math.Clamp(anchor.Y,0,Math.Max(0,Bounds.Height-height)),width,height);
        foreach(var child in panel.Subviews.OfType<UIImageView>())child.Frame=panel.Bounds;
        for(int i=0;i<desktopActions.Length;i++)desktopActions[i].Frame=new CGRect(5*scale,(8+22*i)*scale,width-10*scale,22*scale);
    }
}
public sealed partial class GameHudView
{
    private void OpenPlayerReport(RechargedWorldState state,string name)
    {
        if(Window?.RootViewController is not {} host || host.PresentedViewController is not null)return;
        var scene=state.SceneRevision;
        var form=new DesktopPlayerReport(name,report=>
        {
            if(!ReferenceEquals(desktopSocialWorld,state) || state.SceneRevision!=scene || !state.RequestPlayerReport(report))
                UpdateWorldMessage("Could not send the report.");
        });
        StopControls();form.Open(host);
    }
}
#endif
