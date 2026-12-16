#if DEBUG
using Endless.Apple.Protocol;
namespace Endless.Apple.iOS;

public sealed partial class ConnectionViewController
{
    private async void CheckSoundLifetime()
    {
        var root=Path.Combine(Path.GetTempPath(),"eo-sound-lifetime-"+Guid.NewGuid());
        var result=0;
        try
        {
            if(!AudioSettings.EffectsEnabled || AudioSettings.EffectsVolume<=0)
                throw new InvalidOperationException("Effects disabled; diagnostic will not change preferences.");
            var folder=Path.Combine(root,"sfx/client");Directory.CreateDirectory(folder);
            using(var stream=File.Create(Path.Combine(folder,"sfx001.wav")))
            using(var writer=new BinaryWriter(stream))
            {
                const int count=2205; // 100ms silence: exercises native playback without noise.
                writer.Write("RIFF"u8);writer.Write(36+count*2);writer.Write("WAVEfmt "u8);
                writer.Write(16);writer.Write((ushort)1);writer.Write((ushort)1);
                writer.Write(22050);writer.Write(44100);writer.Write((ushort)2);writer.Write((ushort)16);
                writer.Write("data"u8);writer.Write(count*2);writer.Write(new byte[count*2]);
            }
            using var sounds=new SceneSoundPlayer(root);
            async Task Wait(Func<bool> predicate,string failure)
            {
                for(var i=0;i<100;i++){if(predicate())return;await Task.Delay(50);}
                throw new InvalidOperationException(failure);
            }
            for(var pass=0;pass<8;pass++)
            {
                var before=sounds.Started;sounds.Play([1],WorldSoundBank.Client);
                await Wait(()=>sounds.Started>before,"Sound did not start.");
                await Wait(()=>sounds.Completed==pass+1 && sounds.ActivePlayers==0&&!sounds.HoldsAudioSession,"Completed sound retained native resources.");
            }
            sounds.Play([1],WorldSoundBank.Client);
            await Wait(()=>sounds.Started==9,"Stop fixture did not start.");
            sounds.Stop();
            if(sounds.ActivePlayers!=0 || sounds.HoldsAudioSession)throw new InvalidOperationException("Stop retained audio resources.");
            // Back-to-back cues exercise pruning/eviction racing completion; Stop
            // must also release on the callback queue, never inside a callback.
            var started=sounds.Started;
            for(var i=0;i<12;i++)sounds.Play([1],WorldSoundBank.Client);
            await Wait(()=>sounds.Started>=started+12,"Overlapping sounds did not start.");
            sounds.Stop();
            if(sounds.ActivePlayers!=0 || sounds.HoldsAudioSession)throw new InvalidOperationException("Overlapping Stop retained audio resources.");
            sounds.Dispose();sounds.Dispose();
            // Allow deferred native teardown and session release to execute.
            await Task.Delay(250);
            Console.WriteLine("SOUND_LIFETIME_PASS: eight native completions, overlap/eviction, Stop and repeated Dispose");

        }
        catch(Exception error){Console.Error.WriteLine("SOUND_LIFETIME_FAIL: "+error);result=1;}
        finally{if(Directory.Exists(root))Directory.Delete(root,true);}
        Environment.Exit(result);
    }
}
#endif
