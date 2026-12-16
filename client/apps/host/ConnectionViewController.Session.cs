using Endless.Apple.Protocol;
using Endless.Apple.World;
using Foundation;
using UIKit;
using CoreGraphics;

#if MACCATALYST
using CharacterDesigner=Endless.Apple.iOS.DesktopCharacterDesigner;
#else
using CharacterDesigner=Endless.Apple.iOS.PhoneCharacterDesigner;
#endif
namespace Endless.Apple.iOS;

public sealed partial class ConnectionViewController
{
#if MACCATALYST
    private const string OutdatedClientMessage="This Mac client uses an older game version. Install an updated Recharged-compatible Mac build and sign in again.";
#else
    private const string OutdatedClientMessage="Your version of Endless is out of date. Download the latest update from the App Store, then sign in again.";
#endif

    private async void CheckConnection(object? sender, EventArgs args)
    {
        if (cancellation != null) return;
        status.Hidden=detail.Hidden=false;

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        cancellation = timeout;
        signIn.Enabled = false;
        status.Text = "Connecting…";
        response.Text = "Waiting for server reply…";
        detail.Text = "Checking initialization and pre-login synchronization. No credentials are sent.";
        try
        {
            var identity=InstallationIdentity.GetOrCreate();
            var started = System.Diagnostics.Stopwatch.StartNew();
            var progress = new Progress<SessionCheckResult>(update =>
            {
                if (timeout.IsCancellationRequested) return;
                status.Text = "Checking sustained connection…";
                detail.Text = update.Message;
                response.Text = $"Packet {update.Family}/{update.Action} · {update.ResponseBytes} bytes";
            });
            var result = await RechargedSession.CheckAsync(ServerProfile.Official, identity, timeout.Token, watch: true, progress: progress);
            status.Text = result.Status switch
            {
                "session-observed" => "Connection check passed",
                "synchronization-replied" => "Server synchronization received",
                "session-response" => "Server session response received",
                "session-unconfirmed" => "Initialization received · session unconfirmed",
                "session-closed" => "Server closed the session",
                "init-received" => "Server responded · initialization received",
                "rejected" => "Server responded · connection rejected",
                "out-of-date" => "Update required",
                _ => "Server responded · protocol mismatch"
            };
            response.Text = $"{started.Elapsed.TotalSeconds:F1} seconds · checked {DateTimeOffset.Now:t}\nClient {ServerProfile.Official.Version}";
            detail.Text = result.Status=="out-of-date" ? OutdatedClientMessage : result.Message;
        }
        catch (OperationCanceledException) { status.Text = "Connection stopped"; response.Text = "Connection check interrupted."; detail.Text = "The check timed out or was canceled."; }
        catch (Exception ex) when (ex is InvalidDataException or IOException or System.Net.Sockets.SocketException or ArgumentException)
        { status.Text = "Connection check failed"; response.Text = "Connection check did not complete."; detail.Text = ex.Message; }
        finally { EndBackgroundSessionAllowance();connectionAttempts.Complete(timeout); signIn.Enabled = true; }
    }

    private bool returnToCharacterSelection;

    private void ReturnToCharacterSelection()
    {
        CancelConnection();
#if !MACCATALYST
        returnToCharacterSelection=true;
#endif
    }

    private async void TestSignIn(object? sender, EventArgs args)
    {
        if(cancellation is not null)return;
        var nameValid=ValidateLoginField(username,loginNameError);
        var passwordValid=ValidateLoginField(password,loginPasswordError);
        if(!nameValid || !passwordValid)return;
        var account=(username.Text??string.Empty).ToCharArray();
        var secret=(password.Text??string.Empty).ToCharArray();
        try
        {
            while(await RunSignInAsync((char[])account.Clone(),(char[])secret.Clone())){}
        }
        finally
        {
            Array.Clear(account);
            Array.Clear(secret);
        }
    }

    private async Task<bool> RunSignInAsync(char[] account,char[] secret)
    {
        returnToCharacterSelection=false;
        status.Hidden=detail.Hidden=false;
        var saveAccount = rememberEnabled ? (char[])account.Clone() : [];
        var saveSecret = rememberEnabled ? (char[])secret.Clone() : [];
        password.Text = string.Empty;
        View?.EndEditing(true);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        cancellation = timeout;
        signIn.Enabled = remember.Enabled = username.Enabled = password.Enabled = false;
#if MACCATALYST
        desktopArt!.Button(disconnect,15,1,91,29);
        disconnect.Hidden=false;
#else
        // Login has one primary action; account logout remains on selection.
        disconnect.Hidden=true;
#endif
        var savedThisAttempt = false;
        var worldWasOpened=false;
        ClearCharacterChoices();
        var creation=new CharacterCreationRequests();
#if MACCATALYST
        var rosterAccount=new string(account);string? replacementToSave=null;
#endif
        var selection = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        characters.Text = string.Empty;
        worldPreview.Hidden = true;
        var previousImage = worldPreview.Image; worldPreview.Image = null; previousImage?.Dispose();
        status.Text = "Connecting…";
        detail.Text = "Checking the connection and signing in…";
        response.Text = "Waiting for server reply…";
        try
        {
            var identity=InstallationIdentity.GetOrCreate();

            var progress = new Progress<SessionCheckResult>(update =>
            {
                if (cancellation != timeout || timeout.IsCancellationRequested) return;
#if MACCATALYST
                if(update.Status is "password-changed" or "password-refused" or "email-changed" or "email-refused")
                {
                    characterChoices.UserInteractionEnabled=true;
                    var message=update.Message;
                    if(update.Status=="password-changed" && replacementToSave is {} replacement && !RememberedAccount.Save(rosterAccount,replacement))
                        message+=" The new password could not be saved on this Mac.";
                    replacementToSave=null;ShowRosterAccountResult(update.Status.StartsWith("email-",StringComparison.Ordinal)?"Change recovery email":"Change password",message);return;
                }
                if(update.Status=="character-deletion-refused")
                {
                    characterChoices.UserInteractionEnabled=true;status.Text="Character deletion";detail.Text=update.Message;return;
                }
                if(update.Status=="character-deletion-offered" && update.Deletion is {} offer)
                {
                    if(PresentedViewController is not null){characterChoices.UserInteractionEnabled=true;return;}
                    detail.Text="Waiting for your decision.";
                    ConfirmRosterDeletion(offer,creation);
                    return;
                }
#endif
                if(update.Status is "character-creation-offered" or "character-creation-refused")
                {
                    characterChoices.UserInteractionEnabled=true;
                    status.Text="New character";detail.Text=update.Message;
                    if(PresentedViewController is CharacterDesigner designer)
                    {
                        if(update.Status=="character-creation-offered")designer.ResumeNaming();
                        else if(update.CanReviseCharacterName)designer.ReviewRejectedName(update.Message,creation.RequestOpen);
                        else DismissViewController(true,null);
                    }
                    else if(update.Status=="character-creation-offered" && update.CreationLimits is {} limits && PresentedViewController is null)
                        PresentViewController(new CharacterDesigner(selectionArtwork!,limits,creation.Submit),true,null);
                    return;
                }
                if(update.Status!="login-accepted")
                {
                    ShowPendingSignIn(update.Message);
                    return;
                }
#if MACCATALYST
                DismissRosterDeletion();
#endif
                if(PresentedViewController is CharacterDesigner)DismissViewController(true,null);
                var savedSuccessfully = true;
                if (!savedThisAttempt && rememberEnabled)
                {
                    savedThisAttempt = true;
                    savedSuccessfully = RememberedAccount.Save(new string(saveAccount), new string(saveSecret));
                }
                Array.Clear(saveAccount); Array.Clear(saveSecret);
                desktopArt!.Button(disconnect,15,5,91,29);
                timeout.CancelAfter(Timeout.InfiniteTimeSpan);
                status.Text = "Sign-in accepted";
                detail.Text = savedSuccessfully ? update.Message : "Signed in, but this device could not save the account.";
                characters.Text = update.Characters?.Count > 0
                    ? string.Join("\n", update.Characters.Select(c => c.Name))
                    : "No characters on this account.";
                ClearCharacterChoices();
                loginFields!.Hidden=true;credits.Hidden=true;
                rosterRegion!.Hidden=false;loginBackdrop!.SelectionMode=true;loginBackdrop.SetNeedsLayout();
                selectionArtwork ??= new WorldArtwork(ClientBundle.WorldAssets);
                AddRoster(update.Characters ?? [],id=>
                {
                    if(!selection.TrySetResult(id))return;
                    characterChoices.UserInteractionEnabled=false;
                    status.Text="Selecting character…";detail.Text="Waiting for world information from the server.";
                },creation is null?null:()=>
                {
                    if(!creation.RequestOpen())return;
                    characterChoices.UserInteractionEnabled=false;
                    detail.Text="Requesting a new character slot…";
                },creation is null?null:id=>
                {
                    if(!creation.RequestDelete(id))return;
                    characterChoices.UserInteractionEnabled=false;
                    detail.Text="Checking deletion with the server…";
                }
#if MACCATALYST
                ,creation is null?null:()=>OpenRosterPassword(rosterAccount,(current,replacement)=>
                {
                    if(!creation.RequestPasswordChange(new(rosterAccount,current,replacement)))return false;
                    replacementToSave=rememberEnabled?replacement:null;
                    characterChoices.UserInteractionEnabled=false;return true;
                },(current,replacement)=>
                {
                    if(!creation.RequestEmailChange(new(rosterAccount,current,replacement)))return false;
                    characterChoices.UserInteractionEnabled=false;return true;
                })
#endif
                );

                response.Text = "Connected · choose your character";
                disconnect.Hidden = false;
            });
            var result = await RechargedLogin.TestAsync(ServerProfile.Official, identity, account, secret, timeout.Token, progress,
                characterSelection: selection.Task, creation:creation, worldSession: async (stream,session,welcome,token) =>
                {
                    worldWasOpened=true;
                    return await RunWorldSessionAsync(stream,session,welcome,token);
                });
            // Some servers acknowledge creation without including a new roster.
            // Reconnect once with this sign-in's in-memory credentials; never resubmit creation.
            if(result.Status=="character-created")returnToCharacterSelection=true;
            status.Text = result.Status=="out-of-date" ? "Update required" : "Connection ended";
            detail.Text = result.Status=="out-of-date" ? OutdatedClientMessage : result.Message;
        }
        catch (OperationCanceledException)
        { status.Text = "Disconnected"; detail.Text = "Disconnected. The session ended or was canceled."; response.Text = "No automatic retry."; }
        catch (Exception ex) when (ex is InvalidDataException or IOException or System.Net.Sockets.SocketException or ArgumentException)
        {
            status.Text = worldWasOpened?"Connection lost":"Sign-in failed";
            detail.Text = worldWasOpened?"The game connection ended. Sign in again to continue."
                :ex is ArgumentException ? "Enter 1–16 printable ASCII characters in each field." : "The connection or response could not be processed. Login is not confirmed.";
            response.Text = "No automatic retry.";
        }
        finally
        {
#if MACCATALYST
            replacementToSave=null;DismissRosterPassword();DismissRosterDeletion();
#endif
            if(PresentedViewController is CharacterDesigner || hud is not null && PresentedViewController is not null)
                DismissViewController(false,null);
            stopWorldIntent=null;resumeWorldPresentation=null;
            hud?.RemoveFromSuperview(); hud?.Dispose(); hud = null;
            ClientAssets.Release(ClientBundle.WorldAssets);
            ClearCharacterChoices();
            disconnect.Hidden = true;
            worldPreview.Hidden=true;
            rosterRegion!.Hidden=true;
            loginBackdrop!.SelectionMode=false;loginBackdrop.SetNeedsLayout();
            loginBackdrop.RefreshSplash();
            loginFields!.Hidden=returnToCharacterSelection;
#if MACCATALYST
            credits.Hidden=desktopStart is not null || returnToCharacterSelection;
#else
            credits.Hidden=returnToCharacterSelection;
#endif
            Array.Clear(account); Array.Clear(secret);
            Array.Clear(saveAccount); Array.Clear(saveSecret);
            EndBackgroundSessionAllowance();connectionAttempts.Complete(timeout);
            signIn.Enabled = remember.Enabled = username.Enabled = password.Enabled = true;
        }
        return returnToCharacterSelection;
    }

}
