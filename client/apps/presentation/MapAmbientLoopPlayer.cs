using AVFoundation;
using Foundation;
using Endless.Apple.Protocol;
using Endless.Apple.World;

namespace Endless.Apple.iOS;

/// <summary>Owns the native four loop buffers; file opens and mixer steps stay off the UI thread.</summary>
internal sealed class MapAmbientLoopPlayer:IDisposable
{
    private sealed class Slot
    {
        internal AVAudioPlayer? Player;
        internal int Id,Level,FailedId;
        internal void Release(){Player?.Stop();Player?.Dispose();Player=null;Id=Level=0;}
    }
    private readonly string root;
    private readonly object gate=new();
    private readonly Slot[] slots=Enumerable.Range(0,MapLoopMixer.SlotCount).Select(static _=>new Slot()).ToArray();
    private WorldMap? map;
    private (int X,int Y)? listener;
    private MapLoopMix wanted;
    private IDisposable? lease;
    private int epoch;
    private bool running,suspended,disposed;
    internal MapAmbientLoopPlayer(string root){this.root=root;AudioSettings.Changed+=PreferencesChanged;}
    internal void Move(WorldMap next,(int X,int Y)? position)
    {
        lock(gate)
        {
            if(disposed || suspended)return;
            if(listener==position && map is {} previous && previous.AmbientLoops==next.AmbientLoops && ReferenceEquals(previous.TileTypes,next.TileTypes))return;
            map=next;listener=position;SelectTargets();
        }
    }
    private void PreferencesChanged()
    {
        lock(gate)
        {
            if(disposed || suspended)return;
            if(!AudioSettings.EffectsEnabled || AudioSettings.EffectsVolume<=0){StopSlots();return;}
            SelectTargets();
        }
    }
    private void SelectTargets()
    {
        var next=AudioSettings.EffectsEnabled && map is {} world && listener is {} at
            ?MapLoopMixer.Resolve(world,at.X,at.Y,(int)Math.Round(AudioSettings.EffectsVolume*100)):default;
        if(wanted==next)return;
        for(var i=0;i<slots.Length;i++)if(wanted[i].SoundId!=next[i].SoundId)slots[i].FailedId=0;
        wanted=next;
        if(!running){running=true;_=Task.Run(MixAsync);}
    }
    private async Task MixAsync()
    {
        while(true)
        {
            for(var i=0;i<slots.Length;i++)
            {
                var request=0;var stamp=0;
                lock(gate)
                {
                    if(disposed || suspended)break;
                    var slot=slots[i];var target=wanted[i];
                    if(slot.Player is {} player)
                    {
                        var stopping=target.SoundId!=slot.Id;
                        var level=MapLoopMixer.AdvanceLevel(slot.Level,stopping?MapLoopMixer.StopLevel:target.HundredthsOfDecibel,stopping);
                        if(stopping && level<=MapLoopMixer.StopLevel)slot.Release();
                        else if(level!=slot.Level){slot.Level=level;player.Volume=MapLoopMixer.Gain(level);}
                    }
                    if(slot.Player is null && target.SoundId>0 && slot.FailedId!=target.SoundId){request=target.SoundId;stamp=epoch;}
                }
                if(request>0)Open(i,request,stamp);
            }
            lock(gate)
            {
                var pending=false;var playing=false;
                for(var i=0;i<slots.Length;i++)
                {
                    var slot=slots[i];var target=wanted[i];playing|=slot.Player is not null;
                    pending|=slot.Player is null?target.SoundId>0 && slot.FailedId!=target.SoundId:
                        slot.Id!=target.SoundId || slot.Level!=target.HundredthsOfDecibel;
                }
                if(!playing){lease?.Dispose();lease=null;}
                if(disposed || suspended || !pending){running=false;return;}
            }
            await Task.Delay(MapLoopMixer.MixTickMilliseconds).ConfigureAwait(false);
        }
    }
    private void Open(int index,int id,int stamp)
    {
        AVAudioPlayer? candidate=null;IDisposable? preparedLease=null;
        try
        {
            if(WorldSceneSound.RelativePath(id,WorldSoundBank.Loop) is {} relative)
            {
                var path=Path.Combine(root,relative);
                if(File.Exists(path) && new FileInfo(path).Length is >0 and <=8_000_000)
                {
                    using var url=NSUrl.FromFilename(path);candidate=AVAudioPlayer.FromUrl(url,out var error);error?.Dispose();
                }
            }
            // Session activation and decoding can block; neither holds the
            // lock used by movement/display callbacks.
            if(candidate is not null){preparedLease=GameAudioSession.Acquire();if(preparedLease is not null)candidate.PrepareToPlay();}
            lock(gate)
            {
                var target=wanted[index];var slot=slots[index];
                if(disposed || suspended || stamp!=epoch || target.SoundId!=id)return;
                if(candidate is null){slot.FailedId=id;return;}
                if(lease is null){lease=preparedLease;preparedLease=null;}
                if(lease is null){slot.FailedId=id;return;}
                candidate.NumberOfLoops=-1;candidate.Volume=MapLoopMixer.Gain(target.HundredthsOfDecibel);
                if(!candidate.Play()){slot.FailedId=id;return;}
                slot.Id=id;slot.Level=target.HundredthsOfDecibel;slot.Player=candidate;candidate=null;
            }
        }
        catch(Exception error) when(error is IOException or UnauthorizedAccessException or ObjCRuntime.ObjCException)
        {lock(gate)if(stamp==epoch && wanted[index].SoundId==id)slots[index].FailedId=id;}
        finally{candidate?.Dispose();preparedLease?.Dispose();}
    }
    private void StopSlots()
    {
        epoch++;wanted=default;
        foreach(var slot in slots){slot.Release();slot.FailedId=0;}
        lease?.Dispose();lease=null;
    }
    internal void Suspend(){lock(gate){suspended=true;map=null;listener=null;StopSlots();}}
    internal void Resume(){lock(gate)if(!disposed)suspended=false;}
    public void Dispose()
    {
        AudioSettings.Changed-=PreferencesChanged;
        lock(gate){if(disposed)return;disposed=true;map=null;listener=null;StopSlots();}
    }
}
