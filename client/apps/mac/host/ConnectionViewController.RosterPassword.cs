#if MACCATALYST
using Endless.Apple.Protocol;
using UIKit;
namespace Endless.Apple.iOS;

public sealed partial class ConnectionViewController
{
    private UIViewController? rosterPasswordDialog;
    private void OpenRosterPassword(string account,Func<string,string,bool> passwordSubmit,Func<string,string,bool>? emailSubmit=null,bool email=false)
    {
        if(PresentedViewController is not null)return;
        var title=email?"Change recovery email":"Change password";
        var labels=email?new[]{"Current recovery email","New recovery email","Confirm new email"}:
            new[]{"Current password","New password","Confirm new password"};
        var form=new DesktopAccountForm(title,email?account:$"{account} · Use 6–16 characters with an uppercase letter, a lowercase letter and a number or symbol.",
            labels.Select(label=>new DesktopAccountField(label,!email,email?UIKeyboardType.EmailAddress:UIKeyboardType.Default)).ToArray(),
            title,v=>v[1]==v[2] && (email?new RosterEmailChange(account,v[0],v[1]).Valid:new RosterPasswordChange(account,v[0],v[1]).Valid),
            v=>{rosterPasswordDialog=null;if(!(email?emailSubmit!:passwordSubmit)(v[0],v[1]))detail.Text="Reopen Password to try again.";},
            ()=>rosterPasswordDialog=null,emailSubmit is null?null:email?"Password…":"Recovery email…",
            emailSubmit is null?null:()=>{rosterPasswordDialog=null;if(rosterRegion?.Hidden==false)OpenRosterPassword(account,passwordSubmit,emailSubmit,!email);});
        rosterPasswordDialog=form;PresentViewController(form,true,null);
    }
    private void ShowRosterAccountResult(string title,string message)
    {
        var alert=UIAlertController.Create(title,message,UIAlertControllerStyle.Alert);
        alert.AddAction(UIAlertAction.Create("OK",UIAlertActionStyle.Default,_=>rosterPasswordDialog=null));
        void Show(){if(cancellation is null || rosterRegion?.Hidden!=false)return;rosterPasswordDialog=alert;PresentViewController(alert,true,null);}
        if(PresentedViewController is {} form)form.DismissViewController(false,Show);
        else Show();
    }
    private void DismissRosterPassword()
    {
        if(rosterPasswordDialog is not {} dialog)return;
        if(dialog is DesktopAccountForm form)form.ClearSecrets();
        if(dialog is UIAlertController alert)foreach(var field in alert.TextFields??[])field.Text="";
        dialog.DismissViewController(false,null);rosterPasswordDialog=null;
    }
}
#endif
