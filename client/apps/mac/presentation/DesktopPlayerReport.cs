#if MACCATALYST
using CoreGraphics;
using Endless.Apple.Protocol;
using UIKit;

namespace Endless.Apple.iOS;

// Windows 0.4.59: 6d3fa8 builds the report form; the two edit fields
// use limits 16 and 48. Keep transport validation in WorldPlayerReport.
internal sealed class DesktopPlayerReport(string target,Action<WorldPlayerReport> submit):DesktopServiceForm(null)
{
    private UITextField name=null!,reason=null!;
    private UIButton send=null!;
    private bool closing;
    protected override CGSize? MaximumFormSize=>new CGSize(430,310);

    internal void Open(UIViewController host)
    {
        ModalPresentationStyle=UIModalPresentationStyle.OverFullScreen;ModalInPresentation=true;
        host.PresentViewController(this,true,null);
    }
    protected override void Draw()
    {
        View!.BackgroundColor=UIColor.Black.ColorWithAlpha(.45f);
        Label("Report Player",true);
        Label("Who do you want to report, and why?");
        Label("Name");
        name=Input("Name","");name.Text=target;name.AutocapitalizationType=UITextAutocapitalizationType.None;
        Label("Reason");
        reason=Input("Reason","");
        send=Button("Send report",()=>Finish(true));
        DismissButton("Cancel",()=>Finish(false));
        name.EditingChanged+=(_,_)=>Review();reason.EditingChanged+=(_,_)=>Review();
        Review();
    }
    private WorldPlayerReport Draft=>new(name.Text?.Trim()??"",reason.Text?.Trim()??"");
    private void Review()=>send.Enabled=!closing && Draft.Valid;
    private void Finish(bool accept)
    {
        if(closing)return;
        var report=Draft;
        if(accept && !report.Valid)return;
        closing=true;ViewIfLoaded?.EndEditing(true);
        DismissViewController(false,accept?()=>submit(report):null);
    }
#if DEBUG
    internal void VerifyPreview()
    {
        if(send.Enabled)throw new InvalidOperationException("Blank report reason enabled.");
        reason.Text=new string('a',49);Review();
        if(send.Enabled)throw new InvalidOperationException("Oversized report reason enabled.");
        reason.Text="Synthetic report for layout verification.";Review();
        if(!send.Enabled)throw new InvalidOperationException("Valid report draft disabled.");
        VerifyServicePreview("player-report");
    }
#endif
}
#endif
