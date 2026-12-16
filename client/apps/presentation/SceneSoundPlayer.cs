using AVFoundation;
using Foundation;
using System.Threading.Channels;
using Endless.Apple.Protocol;
using Endless.Apple.World;

namespace Endless.Apple.iOS;

/// <summary>One-shot original scene sounds. Owns no game connection or background audio.</summary>
internal sealed class SceneSoundPlayer:IDisposable
{
    private readonly record struct Cue(int Generation,int Id,WorldSoundBank Bank,float Gain,int Frequency=0,int Variant=1);
    private readonly string root;
    private readonly object gate=new();
    private readonly Channel<Cue> queue=Channel.CreateBounded<Cue>(new BoundedChannelOptions(32){SingleReader=true,FullMode=BoundedChannelFullMode.DropOldest});
    private readonly List<(AVAudioPlayer Player,float Gain,WorldSoundBank Bank)> players=[];
    private readonly CancellationTokenSource stop=new();
    private readonly Task worker;
    private int generation,started,completed,variant;
    private bool disposed;
    private IDisposable? audioLease;
    internal int ActivePlayers {get{lock(gate)return players.Count;}}
    internal bool HoldsAudioSession {get{lock(gate)return audioLease is not null;}}
    internal int Started=>Volatile.Read(ref started);
    internal int Completed=>Volatile.Read(ref completed);
    internal Action? PlaybackStarted {get;set;}
    public SceneSoundPlayer(string root){this.root=root;AudioSettings.Changed+=PreferencesChanged;worker=Task.Run(ProcessAsync);}
    internal static bool BankEnabled(WorldSoundBank bank)=>bank switch
    {
        WorldSoundBank.Walk or WorldSoundBank.Died or WorldSoundBank.Npc=>AudioSettings.NpcSoundsEnabled,
#if MACCATALYST
        WorldSoundBank.Instrument=>AudioSettings.InstrumentsEnabled,
        WorldSoundBank.PersonalAlert=>AudioSettings.PersonalAlertEnabled,
        WorldSoundBank.GuildAlert=>AudioSettings.GuildAlertEnabled,
#endif
        _=>true
    };
    public void Play(IEnumerable<int> sounds,WorldSoundBank bank=WorldSoundBank.Custom)
    {lock(gate){if(disposed || !AudioSettings.EffectsEnabled || AudioSettings.EffectsVolume<=0 || !BankEnabled(bank))return;foreach(var id in sounds)queue.Writer.TryWrite(new(generation,id,bank,1));}}
    public void Play(WorldSoundCue cue)
    {
        lock(gate)
        {
            if(disposed || !AudioSettings.EffectsEnabled || AudioSettings.EffectsVolume<=0)return;
            Enqueue(cue,cue.Bank);
        }
    }
    private void Enqueue(WorldSoundCue cue,WorldSoundBank bank)
    {
        if(BankEnabled(bank) && float.IsFinite(cue.Gain) && cue.Gain>0)
            queue.Writer.TryWrite(new(generation,cue.Id,bank,Math.Clamp(cue.Gain,0,1),cue.Frequency,cue.Variant));
    }
    public void Play(IEnumerable<WorldSoundCue> sounds,WorldSoundBank? bank=null)
    {lock(gate){if(disposed || !AudioSettings.EffectsEnabled || AudioSettings.EffectsVolume<=0)return;foreach(var cue in sounds)Enqueue(cue,bank??cue.Bank);}}
    private void PreferencesChanged()
    {
        if(!AudioSettings.EffectsEnabled || AudioSettings.EffectsVolume<=0){Stop();return;}
        lock(gate)
        {
            for(int i=players.Count-1;i>=0;i--)
            {
                var player=players[i];
                if(BankEnabled(player.Bank)){player.Player.Volume=AudioSettings.EffectsVolume*player.Gain;continue;}
                ReleasePlayerAt(i);
            }
            ReleaseIdleSession();
        }
    }
    private void ReleaseIdleSession()
    {
        if(players.Count!=0)return;
        var lease=audioLease;audioLease=null;
        if(lease is not null)CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(lease.Dispose);
    }
    // AVFoundation still inspects the player after FinishedPlaying returns. Every
    // teardown path (including worker pruning/Stop) queues native release on the
    // callback's main queue, so none can dispose a player during that callback.
    private void ReleasePlayerAt(int index)
    {
        var player=players[index].Player;players.RemoveAt(index);
        CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(()=>
        {
            player.FinishedPlaying-=PlaybackFinished;player.Stop();player.Dispose();
        });
    }
    private void PlaybackFinished(object? sender,AVStatusEventArgs args)
    {
        Interlocked.Increment(ref completed);
        lock(gate)
        {
            var index=players.FindIndex(entry=>ReferenceEquals(entry.Player,sender));
            if(index<0)return;
            ReleasePlayerAt(index);ReleaseIdleSession();
        }
    }
    public void Stop()
    {
        lock(gate)
        {
            generation++;for(var i=players.Count-1;i>=0;i--)ReleasePlayerAt(i);
            ReleaseIdleSession();
        }
    }
    private async Task ProcessAsync()
    {
        try
        {
            await foreach(var cue in queue.Reader.ReadAllAsync(stop.Token))
            {
                try
                {
                lock(gate){if(disposed || cue.Generation!=generation || !BankEnabled(cue.Bank) || !AudioSettings.EffectsEnabled || AudioSettings.EffectsVolume<=0)continue;}
                var relative=WorldSceneSound.RelativePath(cue.Id,cue.Bank,cue.Bank==WorldSoundBank.Control?1+(variant++%4):cue.Variant);
                if(relative is null)continue;
                var path=Path.Combine(root,relative);
                // Shipped assets only, with a bounded file size. Missing sound never ends gameplay.
                if(!File.Exists(path) || new FileInfo(path).Length is <=0 or >8_000_000)continue;
                using var url=NSUrl.FromFilename(path);
                using var pitched=cue.Frequency==0?null:PitchedWave(path,cue.Frequency);
                if(cue.Frequency!=0 && pitched is null)continue;
                Foundation.NSError? loadError;
                var player=pitched is null?AVAudioPlayer.FromUrl(url,out loadError):AVAudioPlayer.FromData(pitched,out loadError);
                loadError?.Dispose();
                if(player is null)continue;
                Action? notify=null;
                lock(gate)
                {
                    if(disposed || cue.Generation!=generation || !BankEnabled(cue.Bank) || !AudioSettings.EffectsEnabled || AudioSettings.EffectsVolume<=0){player.Dispose();continue;}
                    for(var i=players.Count-1;i>=0;i--)
                    {
                        var ended=players[i].Player;
                        if(ended.Playing)continue;
                        ReleasePlayerAt(i);
                    }
                    if(players.Count>=8)ReleasePlayerAt(0);
                    audioLease??=GameAudioSession.Acquire();
                    if(audioLease is null){player.Dispose();continue;}
                    player.NumberOfLoops=0;player.Volume=AudioSettings.EffectsVolume*cue.Gain;
                    player.FinishedPlaying+=PlaybackFinished;
                    players.Add((player,cue.Gain,cue.Bank));
                    if(player.Play()){Interlocked.Increment(ref started);notify=PlaybackStarted;}
                    else {ReleasePlayerAt(players.Count-1);ReleaseIdleSession();}
                }
                notify?.Invoke();
                }
                catch(Exception error)when(error is IOException or UnauthorizedAccessException or ObjCRuntime.ObjCException)
                { /* A missing or unsupported clip must not disable later cues. */ }
            }
        }
        catch(OperationCanceledException)when(stop.IsCancellationRequested){}
    }
    private static NSData? PitchedWave(string path,int frequency)
    {
        // DirectSound changes the PCM playback frequency. Adjust the WAV header so
        // AVAudioPlayer plays the same samples at that pitch without time stretching.
        var bytes=File.ReadAllBytes(path);
        return PcmWavePitch.TrySetSampleRate(bytes,frequency)?NSData.FromArray(bytes):null;
    }

    public void Dispose()
    {
        lock(gate){if(disposed)return;disposed=true;PlaybackStarted=null;}
        AudioSettings.Changed-=PreferencesChanged;stop.Cancel();queue.Writer.TryComplete();Stop();
        _=worker.ContinueWith(_=>stop.Dispose(),TaskScheduler.Default);
    }
}
