using Endless.Apple.Protocol;
using UIKit;
namespace Endless.Apple.iOS;

public sealed partial class ConnectionViewController
{
    private readonly UIButton createAccount=new HudButton();
    private CancellationTokenSource? registration;
    // Session-only draft: passwords are never retained for retry or written to preferences.
    private string[] registrationDraft=["","","","","","",Environment.MachineName];
    private void RememberRegistration(IReadOnlyList<string> values)
        =>registrationDraft=values.Select((value,index)=>index is 1 or 2?"":value).ToArray();
    private void OpenRegistration(object? sender,EventArgs args)
    {
        if(registration is not null){registration.Cancel();return;}
        if(cancellation is not null || PresentedViewController is not null)return;
        var dialog=RegistrationForm(StartRegistration,registrationDraft,RememberRegistration,CheckRegistrationNameAsync);
        PresentViewController(dialog,true,null);
    }
    private static DesktopAccountForm RegistrationForm(Action<NewAccountDetails> submit,string[]? draft=null,
        Action<IReadOnlyList<string>>? changed=null,Func<string,CancellationToken,Task<string>>? checkName=null)
    {
        draft??=["","","","","","",Environment.MachineName];
        string? Ascii(IReadOnlyList<string> values,int index)=>values[index].Length<=128 && values[index].All(c=>c is >= ' ' and <= '~')?null:"Use at most 128 printable ASCII characters.";
        NewAccountDetails Details(IReadOnlyList<string> v)=>new(v[0],v[1],v[3],v[4],v[5],v[6]);
        return new("Create account",
            "Endless Online receives these details, your device name and this installation’s identifier. Account names use 1–16 printable ASCII characters without spaces. Passwords use 6–16 characters with uppercase, lowercase and a number or symbol. Enter a valid email to receive your PIN.",
            [new("Account name",Initial:draft[0],ContentType:UITextContentType.Username,
                Error:v=>RechargedAccountNameCheck.ValidInput(v[0])?null:"Use 1–16 printable ASCII characters without spaces."),
             new("Password",true,ContentType:UITextContentType.NewPassword,
                Error:v=>RechargedCredentials.ValidNewPassword(v[1])?null:"Use 6–16 characters with uppercase, lowercase and a number or symbol."),
             new("Confirm password",true,ContentType:UITextContentType.NewPassword,Error:v=>v[2]==v[1] && v[2].Length>0?null:"Passwords must match."),
             new("Real name",Initial:draft[3],ContentType:UITextContentType.Name,Error:v=>Ascii(v,3)),
             new("Location",Initial:draft[4],Error:v=>Ascii(v,4)),
             new("Email",Keyboard:UIKeyboardType.EmailAddress,Initial:draft[5],ContentType:UITextContentType.EmailAddress,
                Error:v=>v[5].Contains('@') && v[5].Length<=100 && Ascii(v,5) is null?null:"Enter an email address using at most 100 ASCII characters."),
             new("Device name",Initial:draft[6],Error:v=>v[6].Length>0 && Ascii(v,6) is null?null:"Enter a device name using at most 128 ASCII characters.")],
            "Create account",v=>RechargedRegistration.Valid(Details(v)) && v[1]==v[2],v=>submit(Details(v)),changed:changed,checkName:checkName);
    }
    private async void StartRegistration(NewAccountDetails data)
    {
        if(cancellation is not null)return;
        using var operation=new CancellationTokenSource();
        cancellation=registration=operation;
        signIn.Enabled=recoveryButton.Enabled=false;
        createAccount.SetTitle("Cancel registration",UIControlState.Normal);
        status.Hidden=detail.Hidden=false;status.Text="Create account";detail.Text="Checking the proposed account name…";
        try
        {
            detail.Text=await RechargedRegistration.RunAsync(ServerProfile.Official,InstallationIdentity.GetOrCreate(),data,
                ct=>AskRecoveryField(RecoveryField.Pin,data.Email,ct,true),message=>detail.Text=message,operation.Token);
        }
        catch(OperationCanceledException){detail.Text=operation.IsCancellationRequested?"Registration canceled.":"Registration timed out.";}
        catch(Exception e) when(e is IOException or InvalidDataException or System.Net.Sockets.SocketException or ArgumentException)
        {detail.Text="Registration ended. "+e.Message;}
        finally
        {
            registration=null;connectionAttempts.Complete(operation);createAccount.SetTitle("Create account",UIControlState.Normal);
            signIn.Enabled=recoveryButton.Enabled=true;
        }
    }
    private async Task<string> CheckRegistrationNameAsync(string name,CancellationToken token)
    {
        if(cancellation is not null)return "Another connection is active. Try again when it finishes.";
        using var operation=CancellationTokenSource.CreateLinkedTokenSource(token);
        cancellation=operation;
        try{return await RechargedAccountNameCheck.CheckAsync(ServerProfile.Official,InstallationIdentity.GetOrCreate(),name,operation.Token);}
        catch(OperationCanceledException){return "The name check was canceled or timed out. You can try again.";}
        catch(Exception e) when(e is IOException or InvalidDataException or System.Net.Sockets.SocketException or ArgumentException)
        {return "The name check could not finish. Please try again.";}
        finally{connectionAttempts.Complete(operation);}
    }
}
