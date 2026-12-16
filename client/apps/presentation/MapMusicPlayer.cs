using AVFoundation;
using Foundation;
using Endless.Apple.World;
using Endless.Apple.Protocol;
namespace Endless.Apple.iOS;

/// <summary>Original map MIDI, foreground only; never owns a connection.</summary>
internal sealed class MapMusicPlayer:IDisposable
{
    private readonly string root;
    private AVMidiPlayer? player;
    private IDisposable? audioLease;
    private WorldMap? map;
    private int activeId,generation;
    private bool jukebox;
    private ServerMusicCue? previousCue;
    internal void UpdateServerCue(ServerMusicCue? cue)
    {
        if(ReferenceEquals(previousCue,cue))return;
        previousCue=cue;
        if(disposed || cue is null)return;
        Release();activeId=cue.Track;jukebox=cue.Jukebox;position=0;Start();
    }
    private bool suspended,disposed,repeat,interrupted;
    private readonly NSObject interruptionObserver;
    private double position;
    private bool enabled=AudioSettings.MusicEnabled;
    private float volume=AudioSettings.MusicVolume;
    internal int Started {get;private set;}
    internal bool Advancing=>player is {Playing:true,CurrentPosition:>.5};
    public MapMusicPlayer(string root)
    {
        this.root=root;AudioSettings.Changed+=PreferencesChanged;
        interruptionObserver=AVAudioSession.Notifications.ObserveInterruption((_,args)=>
        {
            var began=args.InterruptionType==AVAudioSessionInterruptionType.Began;
            var shouldResume=(args.Option&AVAudioSessionInterruptionOptions.ShouldResume)!=0;
            NSRunLoop.Main.BeginInvokeOnMainThread(()=>HandleInterruption(began,shouldResume));
        });
    }
    internal void HandleInterruption(bool began,bool shouldResume)
    {
        if(disposed)return;
        if(began)
        {
            interrupted=true;position=player?.CurrentPosition??position;Release();
            return;
        }
        // Keep a non-resumable interruption paused until an explicit music
        // preference change, rather than overriding iOS on foreground activation.
        if(!shouldResume)return;
        interrupted=false;
        if(!suspended && GameAudioSession.Reactivate())Start();
    }
    public void Update(WorldMap value)
    {
        if(disposed || ReferenceEquals(map,value))return;var mapBefore=map;map=value;
        if(mapBefore is not null && ReferenceEquals(mapBefore.Layers,value.Layers)
            && mapBefore.MusicId==value.MusicId && mapBefore.MusicControl==value.MusicControl)return;
        if(jukebox){Release();activeId=0;position=0;}
        jukebox=false;
        if(value.MusicControl>=6){Release();activeId=0;return;}
        if(value.MusicId<=0)return;
        repeat=value.MusicControl is 3 or 4 or 5;
        var interrupt=value.MusicControl is 1 or 4 || value.MusicControl is 0 or 3 && activeId!=value.MusicId;
        if(player is null || interrupt){Release();activeId=value.MusicId;position=0;Start();}
    }
    private void PreferencesChanged()
    {
        if(disposed || enabled==AudioSettings.MusicEnabled && volume==AudioSettings.MusicVolume)return;
        enabled=AudioSettings.MusicEnabled;volume=AudioSettings.MusicVolume;interrupted=false;
        position=player?.CurrentPosition??position;Release();
        if(!suspended && enabled && volume>0 && GameAudioSession.Reactivate())Start();
    }
    public void Suspend(){if(disposed || suspended)return;suspended=true;position=player?.CurrentPosition??position;Release();}
    public void Resume(){if(disposed || !suspended)return;suspended=false;if(!interrupted && GameAudioSession.Reactivate())Start();}
    private void Start()
    {
        if(disposed || suspended || interrupted || player is not null || activeId<=0 || !AudioSettings.MusicEnabled || AudioSettings.MusicVolume<=0)return;
        try
        {
            var path=Path.Combine(root,jukebox?$"mfx/jbox/jbox{activeId:000}.mid":$"mfx/client/mfx{activeId:000}.mid");
            if(!File.Exists(path) || new FileInfo(path).Length is <=0 or >2_000_000)return;
            using var data=NSData.FromArray(MidiVolume.Apply(File.ReadAllBytes(path),AudioSettings.MusicVolume));
            var bankPath=ClientBundle.File("Assets/Audio/GeneralUser-GS.sf2");
            if(!File.Exists(bankPath))return;
            using var bank=NSUrl.FromFilename(bankPath);
            var candidate=new AVMidiPlayer(data,bank,out var error);
            if(error is not null){error.Dispose();candidate.Dispose();return;}
            audioLease=GameAudioSession.Acquire();if(audioLease is null){candidate.Dispose();return;}
            player=candidate;candidate.PrepareToPlay();candidate.CurrentPosition=Math.Clamp(position,0,Math.Max(0,candidate.Duration-.01));
            var stamp=++generation;Started++;
            candidate.Play(()=>NSRunLoop.Main.BeginInvokeOnMainThread(()=>
            {
                if(disposed || stamp!=generation)return;
                Release();position=0;
                bool wasJukebox=jukebox;jukebox=false;
                if(map is {MusicId:>0,MusicControl:<6} next && (wasJukebox || next.MusicId!=activeId || repeat))
                {activeId=next.MusicId;repeat=next.MusicControl is 3 or 4 or 5;Start();}
            }));
        }
        catch(Exception error)when(error is IOException or UnauthorizedAccessException or ObjCRuntime.ObjCException){Release();}
    }
    private void Release(){generation++;player?.Stop();player?.Dispose();player=null;audioLease?.Dispose();audioLease=null;}
    public void Dispose(){if(disposed)return;disposed=true;AudioSettings.Changed-=PreferencesChanged;NSNotificationCenter.DefaultCenter.RemoveObserver(interruptionObserver);interruptionObserver.Dispose();Release();}
}
