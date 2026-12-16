using AVFoundation;
namespace Endless.Apple.iOS;

/// <summary>Effects and music share a foreground session controlled by the game audio preferences.</summary>
internal static class GameAudioSession
{
    private static readonly object gate=new();
    private static int users;
    internal static IDisposable? Acquire()
    {
        lock(gate)
        {
            if(users==0)
            {
                var session=AVAudioSession.SharedInstance();
                using var categoryError=session.SetCategory(AVAudioSessionCategory.Playback,AVAudioSessionCategoryOptions.MixWithOthers);
                if(categoryError is not null)return null;
                var ok=session.SetActive(true,out var error);error?.Dispose();if(!ok)return null;
            }
            users++;return new Lease();
        }
    }
    // Interruption invalidates system activation even while effects retain leases.
    internal static bool Reactivate()
    {
        lock(gate)
        {
            if(users==0)return true; // The next Acquire activates the session.
            var ok=AVAudioSession.SharedInstance().SetActive(true,out var error);
            error?.Dispose();return ok;
        }
    }
    private sealed class Lease:IDisposable
    {
        private bool disposed;
        public void Dispose()
        {
            lock(gate)
            {
                if(disposed)return;disposed=true;
                if(--users==0){AVAudioSession.SharedInstance().SetActive(false,out var error);error?.Dispose();}
            }
        }
    }
}
