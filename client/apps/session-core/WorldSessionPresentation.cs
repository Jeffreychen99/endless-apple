using Endless.Apple.World;
namespace Endless.Apple.iOS;

/// <summary>Session-scoped frame capture, animation wakeups and renderer ownership; no login/game commands.</summary>
internal sealed class WorldSessionPresentation : IAsyncDisposable
{
    public WorldSceneSnapshots Snapshots {get;}=new();
    public WorldRenderCoordinator Rendering {get;}
    private readonly WorldFrameCadence cadence;
    private readonly SemaphoreSlim wake=new(0,1);
    private bool disposed;
    private readonly Func<long> now;
    private readonly IWorldFramePulse? display;
    private WorldFrameInput? latest;
    private bool forceLatest;
    private TaskCompletionSource? awaitingDisplay;
    internal bool AwaitingDisplay=>awaitingDisplay is not null;
    private System.Runtime.ExceptionServices.ExceptionDispatchInfo? displayFailure;
    public WorldSessionPresentation(WorldFrameRenderer renderer,Func<int,int> idleStyle,Func<WorldFrameInput,bool> eligible,
        Action<WorldFrameInput,WorldFrameOutput,FrameBufferLease,WorldPicking> present,CancellationToken token,bool measureStages=false,Func<long>? milliseconds=null,Func<int,long?>? effectDuration=null,int localFrameMilliseconds=33,IWorldFramePulse? display=null)
    {
        this.display=display;
        if(display is not null)display.Tick+=DisplayTick;
        now=milliseconds??(()=>Environment.TickCount64);cadence=new(idleStyle,effectDuration,localFrameMilliseconds,renderer.DesktopLifeEffects,renderer.DesktopLifeEffects?renderer.CastAnimating:null);
        Rendering=new(renderer,eligible,(input,output,buffer,picking)=>{
            cadence.SetMapInterval(input.Map,output.AnimationIntervalMilliseconds);present(input,output,buffer,picking);
        },token,measureStages,display is null?null:WaitForDisplay);
    }
    public void Queue(WorldFrameInput input,bool force=false,bool wakeLoop=true)
    {
        if(disposed)return;
        displayFailure?.Throw();Rendering.ThrowIfFaulted();
        if(display is not null)
        {
            latest=input;Rendering.Observe(input);forceLatest|=force;display.Active=true;
            if(wakeLoop)Pulse();return;
        }
        if(!cadence.ShouldRender(input,now(),force))return;
        Rendering.Queue(input);if(wakeLoop)Pulse();
    }
    private Task WaitForDisplay(CancellationToken token)
    {
        // Both this wait and DisplayTick belong to the UI thread. Complete the
        // ready frame inside the display callback instead of posting it behind
        // unrelated UI work and potentially missing this display opportunity.
        awaitingDisplay??=new();
        display!.Active=true;
        return awaitingDisplay.Task.WaitAsync(token);
    }
    private void DisplayTick()
    {
        var ready=awaitingDisplay;awaitingDisplay=null;ready?.TrySetResult();
        if(disposed || latest is not {} input)return;
        try
        {
            Rendering.ThrowIfFaulted();
            // A display pulse owns active raster timing. A relative33ms timer must
            // not skip a refresh or insert off-phase local/network burst frames.
            if(cadence.ShouldRender(input,now(),forceLatest || cadence.Animating))Rendering.Queue(input);
            forceLatest=false;
            display!.Active=cadence.Animating;
        }
        catch(Exception failure)
        {
            // Return faults to the owning async session, not through UIKit's
            // native callback boundary. Never leave a failed clock spinning.
            displayFailure=System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure);
            display!.Active=false;Pulse();
        }
    }
    private void Pulse(){if(wake.CurrentCount==0)try{wake.Release();}catch(SemaphoreFullException){}}
    public void ClearPending(){if(disposed)return;latest=null;forceLatest=false;Rendering.ClearPending();awaitingDisplay?.TrySetResult();awaitingDisplay=null;if(display is not null)display.Active=false;cadence.Invalidate();Pulse();}
    public void Invalidate(){if(disposed)return;cadence.Invalidate();forceLatest=true;if(display is not null && latest is not null)display.Active=true;Pulse();}
    public async Task WaitAsync(bool active,bool hasNavigation,CancellationToken token)
    {
        var delay=!active?1000:hasNavigation?Math.Min(33,cadence.DelayMilliseconds(now())):cadence.DelayMilliseconds(now());
        await wake.WaitAsync(delay,token);displayFailure?.Throw();
    }
    public async ValueTask DisposeAsync()
    {if(disposed)return;disposed=true;latest=null;awaitingDisplay?.TrySetResult();awaitingDisplay=null;if(display is not null){display.Tick-=DisplayTick;display.Active=false;}try{await Rendering.DisposeAsync();}finally{wake.Dispose();}}
}
