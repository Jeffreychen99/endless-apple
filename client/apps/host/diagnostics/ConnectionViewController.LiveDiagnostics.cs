#if DEBUG
using Foundation;

namespace Endless.Apple.iOS;

public sealed partial class ConnectionViewController
{
    // Explicit simulator-only live testing. The caller supplies a private file in
    // this app's cache; consume/delete it before login and never remember it.
    private bool liveDiagnostic=false;
    private bool TryStartLiveDiagnosticLogin()
    {
        if(launchCheckStarted || !NSProcessInfo.ProcessInfo.Arguments.Contains("--live-login-once"))return false;
        launchCheckStarted=true;
#if MACCATALYST
        return true;
#else
        if(ObjCRuntime.Runtime.Arch!=ObjCRuntime.Arch.SIMULATOR)return true;
        var path=Path.Combine(NSSearchPath.GetDirectories(NSSearchPathDirectory.CachesDirectory,NSSearchPathDomain.User,true)[0],"live-login-once.txt");
        string? account=null,secret=null;
        try
        {
            using var reader=new StreamReader(path);
            account=reader.ReadLine();secret=reader.ReadLine();
        }
        catch(IOException){return true;}
        finally {if(File.Exists(path))File.Delete(path);}
        if(string.IsNullOrWhiteSpace(account) || string.IsNullOrEmpty(secret))return true;
        liveDiagnostic=true;rememberEnabled=false;
        username.Text=account;password.Text=secret;
        TestSignIn(this,EventArgs.Empty);
        return true;
#endif
    }
    private void UpdateLiveDiagnosticState(Endless.Apple.Protocol.RechargedWorldState state)
    {
        if(!liveDiagnostic || hud is null)return;
        hud.World.AccessibilityValue=state.Player is {} p
            ? $"Map {state.CurrentMapId} · position {p.X},{p.Y} · sitting {p.Sitting} · move pending {state.MovePending} · scene locked {state.CutsceneInputLocked} · HP {p.Hp} · NPCs {state.Npcs.Count} · appearances {state.SceneNpcAppearanceRecords} · recoveries {state.SceneNpcRecoveryRequests} · missing {state.LastMissingNpcId}"
            : "Waiting for player";
    }
}
#endif
