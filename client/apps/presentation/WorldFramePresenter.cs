using Endless.Apple.World;
using Endless.Apple.Protocol;
namespace Endless.Apple.iOS;

/// <summary>Owns the displayed frame's native image and picking identity; never reads the transport.</summary>
internal sealed class WorldFramePresenter(GameHudView hud,WorldPipelineTimings? timings=null):IDisposable
{
    private bool disposed;
    internal WorldCamera? Camera {get;private set;}
    internal double Scale {get;private set;}=1;
    internal WorldPicking? Picking {get;private set;}
    internal void Clear(){Camera=null;Picking=null;}
    internal void Present(WorldFrameInput input,WorldFrameOutput frame,FrameBufferLease buffer,WorldPicking picking,(int X,int Y)? destination)
    {
        if(disposed)return;
        var started=timings?.NativePresentationStarted()??0;
        var next=NativeWorldImage.Create(buffer);var previous=hud.World.Image;
        hud.World.Image=next;
        previous?.Dispose();
        hud.UpdateWorldSpeech(frame.Speech);
        hud.PresentCamera(frame.Camera,input.Map,input.Scale,input.Actors.Length,input.Npcs.Count(n=>n.DiedMilliseconds is null));
        Camera=frame.Camera;Scale=input.Scale;Picking=picking;
#if MACCATALYST
        hud.CountDesktopFrame();
        hud.RefreshDesktopPointer();
#endif
        hud.PresentWorldFeedback(frame,input,destination);
        timings?.NativePresentationFinished(started);
        timings?.FramePresented(input.PipelineTimingId);
    }
    public void Dispose()
    {
        if(disposed)return;disposed=true;
        var image=hud.World.Image;hud.World.Image=null;image?.Dispose();Clear();
    }
}
