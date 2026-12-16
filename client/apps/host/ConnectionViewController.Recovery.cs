using Endless.Apple.Protocol;
using UIKit;
namespace Endless.Apple.iOS;

public sealed partial class ConnectionViewController
{
    private readonly UIButton recoveryButton=new HudButton();
    private async void RecoverPassword(object? sender,EventArgs args)
    {
        if(cancellation is not null)return;
        using var operation=new CancellationTokenSource();
        cancellation=operation;
        recoveryButton.Enabled=signIn.Enabled=false;
        status.Hidden=detail.Hidden=false;
        status.Text="Password recovery";detail.Text="Checking recovery with the server…";
        try
        {
            detail.Text=await RechargedPasswordRecovery.RunAsync(ServerProfile.Official,InstallationIdentity.GetOrCreate(),(field,hint,ct)=>AskRecoveryField(field,hint,ct),operation.Token);
        }
        catch(OperationCanceledException){detail.Text=operation.IsCancellationRequested?"Password recovery canceled.":"The server response timed out. Check your account before trying again.";}
        catch(Exception e) when(e is IOException or System.Net.Sockets.SocketException or InvalidDataException or ArgumentException)
        {detail.Text="Recovery ended. "+e.Message;}
        finally{connectionAttempts.Complete(operation);recoveryButton.Enabled=signIn.Enabled=true;}
    }
    private async Task<string> AskRecoveryField(RecoveryField field,string? hint,CancellationToken token,bool registering=false)
    {
        token.ThrowIfCancellationRequested();
        var completion=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var text=field switch{
            RecoveryField.Account=>"Enter the account name. Continuing asks the server to email a recovery PIN.",
            RecoveryField.Pin=>"Enter the seven-digit PIN sent to "+(string.IsNullOrEmpty(hint)?"your account email.":hint+"."),
            _=>"Enter and confirm the new password for this account."};
        DesktopAccountField[] fields=field switch{
            RecoveryField.Account=>[new("Account name",ContentType:UITextContentType.Username,Error:v=>v[0].Length is >0 and <=16 && v[0].All(c=>c is >= ' ' and <= '~')?null:"Enter 1–16 printable ASCII characters.")],
            RecoveryField.Pin=>[new("Seven-digit PIN",Keyboard:UIKeyboardType.NumberPad,ContentType:UITextContentType.OneTimeCode,Error:v=>v[0].Length==7 && v[0].All(char.IsAsciiDigit)?null:"Enter the seven digits from your email.")],
            _=>[new("New password",true,ContentType:UITextContentType.NewPassword,Error:v=>v[0].Length is >0 and <=16 && v[0].All(c=>c is >= ' ' and <= '~')?null:"Enter 1–16 printable ASCII characters."),new("Confirm new password",true,ContentType:UITextContentType.NewPassword,Error:v=>v[0]==v[1]?null:"Passwords must match.")]};
        bool Valid(IReadOnlyList<string> values)
        {
            var value=values[0];
            return field switch{
                RecoveryField.Account=>value.Length is >0 and <=16 && value.All(c=>c is >= ' ' and <= '~'),
                RecoveryField.Pin=>value.Length==7 && value.All(char.IsAsciiDigit),
                _=>value.Length is >0 and <=16 && value.All(c=>c is >= ' ' and <= '~') && value==values[1]
            };
        }
        using var dialog=new DesktopAccountForm(registering?"Confirm registration":"Password recovery",text,fields,
            field==RecoveryField.Password?"Change password":"Continue",Valid,v=>completion.TrySetResult(v[0]),
            ()=>{cancellation?.Cancel();completion.TrySetCanceled();});
        using var registration=token.Register(()=>completion.TrySetCanceled(token));
        PresentViewController(dialog,true,null);
        try {return await completion.Task;}
        finally
        {
            dialog.ClearSecrets();
            if(PresentedViewController==dialog)DismissViewController(false,null);
        }
    }
}
