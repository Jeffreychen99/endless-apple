#if DEBUG
using Endless.Apple.Protocol;
using Foundation;

namespace Endless.Apple.iOS;
public sealed partial class ConnectionViewController
{
    private void ConfigureSceneSoundPreview(GameHudView preview,string root)
    {
        sceneSounds=new(root);var sounds=sceneSounds;var busy=false;
        sounds.PlaybackStarted=()=>BeginInvokeOnMainThread(()=>preview.World.AccessibilityValue=$"Scene sounds started {sounds.Started}");
        preview.AttackRequested+=async()=>
        {
            if(busy)return;busy=true;
            var sequence=new WorldCutscene(new(1,[new(21,7),new(1,1),new(21,6)]),_=>null,false,0);
            sequence.Advance(0,[],null);sounds.Play(sequence.TakeSounds());
            await Task.Delay(450);sequence.Advance(450,[],null);if(sceneActive)sounds.Play(sequence.TakeSounds());
            await Task.Delay(600);preview.World.AccessibilityValue=$"Scene sounds started {sounds.Started}";busy=false;
        };
        resumeWorldPresentation=()=>preview.World.AccessibilityValue=$"Scene sounds started {sounds.Started}";
        preview.World.AccessibilityValue="Scene sounds started 0";
    }
}
#endif
