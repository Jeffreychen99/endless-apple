#if DEBUG
using Endless.Apple.Protocol;
using UIKit;
namespace Endless.Apple.iOS;
public sealed partial class ConnectionViewController
{
#if MACCATALYST
    private async void ShowServiceFormsPreview()
    {
        try
        {
            var world=new RechargedWorldState(1);var catalog=Endless.Apple.World.DialogCatalog.Load(ClientBundle.WorldAssets);
            using var inn=new DesktopInn(world,new WorldInn(7,1,21,
                ["What is the first answer?","What is the second answer?","What is the final answer to this longer registration question?"]),catalog);
            using(var wedding=new DesktopWeddingChecklist(ClientBundle.WorldAssets,catalog,new WeddingPrompt(WeddingStep.Options,120,"Example"),
                _=>true,_=>throw new InvalidOperationException("Wedding preview cannot submit."),()=>{})
                {ModalPresentationStyle=UIModalPresentationStyle.OverFullScreen})
            {
                PresentViewController(wedding,false,null);await Task.Delay(200);await wedding.VerifyPreview();
                wedding.DismissViewController(false,null);await Task.Delay(100);
            }
            using var priest=new DesktopWedding(world,new WeddingPrompt(WeddingStep.Priest,120,"Example"),catalog);
            using var marriage=new DesktopMarriageOffice(world,new MarriageOffice(7),catalog);
            using var guide=new DesktopNpcDesk(world,new NpcDesk(NpcDeskKind.ShadowMaster,7),catalog);
            foreach(var (name,form) in new (string,DesktopServiceForm)[]{("inn",inn),("priest",priest),("marriage",marriage),("guide",guide)})
            {
                form.ModalPresentationStyle=UIModalPresentationStyle.FormSheet;
                PresentViewController(form,false,null);await Task.Delay(200);
                if(form==inn)inn.PreviewRegistration();if(form==marriage)marriage.PreviewApproval();
                form.VerifyServicePreview(name);form.DismissViewController(false,null);await Task.Delay(100);
            }
            Console.WriteLine("PASS: offline NPC service form layouts: registration, wedding options and Shadow Master; compact scrolling and fixed dismissal. No game connection.");
        }
        catch(Exception error){Console.WriteLine("FAIL: offline service forms: "+error);}
    }
#endif
    private async void ShowAccountFormsPreview()
    {
        try
        {
            async Task Check(string name,Func<Action<IReadOnlyList<string>>,DesktopAccountForm> create,string[] values)
            {
                var result=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);var submissions=0;
                using var form=create(v=>{submissions++;if(v.Count!=values.Length || !v.SequenceEqual(values))
                    result.TrySetException(new InvalidOperationException("Account form altered submitted fields."));else result.TrySetResult();});
                PresentViewController(form,false,null);await Task.Delay(250);
                form.VerifyPreview(name,values);await result.Task.WaitAsync(TimeSpan.FromSeconds(3));
                if(submissions!=1)throw new InvalidOperationException("Account form submitted more than once.");
            }
            await Check("registration",submit=>RegistrationForm(data=>submit(new[]{data.Name,data.Password,data.Password,data.RealName,data.Location,data.Email,data.DeviceName}),changed:RememberRegistration),
                ["example","Example9","Example9","Test","Local","test@example.invalid","ExampleMac"]);
            if(registrationDraft[0]!="example" || registrationDraft[1]!="" || registrationDraft[2]!="" ||
                registrationDraft[5]!="test@example.invalid")
                throw new InvalidOperationException("Registration retry lost details or retained passwords.");
            await Check("password",submit=>new("Change password","Example · Use uppercase, lowercase and a number or symbol.",
                [new("Current password",true),new("New password",true),new("Confirm new password",true)],"Change password",
                v=>new RosterPasswordChange("example",v[0],v[1]).Valid && v[1]==v[2],submit),["OldPass9","Example9","Example9"]);
            await Check("email",submit=>new("Change recovery email","Example",
                [new("Current recovery email"),new("New recovery email"),new("Confirm new email")],"Change recovery email",
                v=>new RosterEmailChange("example",v[0],v[1]).Valid && v[1]==v[2],submit),
                ["old@example.invalid","new@example.invalid","new@example.invalid"]);
            await Check("pin",submit=>new("Confirm registration","Enter the seven-digit PIN sent to test@example.invalid.",
                [new("Seven-digit PIN",Keyboard:UIKeyboardType.NumberPad)],"Continue",
                v=>v[0].Length==7 && v[0].All(char.IsAsciiDigit),submit),["1234567"]);
            var canceled=0;var submitted=0;
            using(var form=new DesktopAccountForm("Cancel check","This form never contacts the server.",
                [new("Account name")],"Continue",v=>v[0].Length>0,_=>submitted++,()=>canceled++))
            {
                PresentViewController(form,false,null);await Task.Delay(150);
                form.VerifyCancelPreview();form.VerifyCancelPreview();await Task.Delay(150);
                if(canceled!=1 || submitted!=0)throw new InvalidOperationException("Cancel submitted or repeated an account action.");
            }
            Console.WriteLine("PASS: offline desktop account forms: registration, password, recovery email, PIN, validation, scrolling, secret cleanup and single submission/cancel. No game connection.");
        }
        catch(Exception error){Console.WriteLine("FAIL: offline account forms: "+error);}
    }
}
#endif
