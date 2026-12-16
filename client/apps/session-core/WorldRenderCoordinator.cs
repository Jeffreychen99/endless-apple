using Endless.Apple.World;

namespace Endless.Apple.iOS;

/// <summary>Main-thread queue/presentation with a serial worker and a single replaceable pending frame.</summary>
internal sealed class WorldRenderCoordinator(WorldFrameRenderer renderer,Func<WorldFrameInput,bool> eligible,
    Action<WorldFrameInput,WorldFrameOutput,FrameBufferLease,WorldPicking> present,CancellationToken token,bool measureStages=false,Func<CancellationToken,Task>? presentationBoundary=null):IAsyncDisposable
{
    private readonly FrameBufferPool buffers=new();
    private readonly System.Diagnostics.Stopwatch clock=System.Diagnostics.Stopwatch.StartNew();
    public long Requests {get;private set;}
    public long ReplacedRequests {get;private set;}
    public long PoolDrops {get;private set;}
    public long DiscardedFrames {get;private set;}
    public long PresentedFrames {get;private set;}
    // Optional diagnostic observer; timestamps never affect scheduling.
    internal Action<long,long>? WorkerReady {get;set;}
    private long workerReadyAt;
    private WorldFrameInput? pending,newest;
    internal void Observe(WorldFrameInput input)=>newest=input;
    private Task running=Task.CompletedTask;
    private bool rendering,disposed;
    private int generation;
    private WorldPicking scratch=new();
    public void Queue(WorldFrameInput input)
    {
        if(disposed)return;
        if(running.IsFaulted)running.GetAwaiter().GetResult();
        Requests++;if(pending is not null)ReplacedRequests++;
        pending=input;newest=input;
        if(!rendering)running=RenderPending();
    }
    internal void ThrowIfFaulted(){if(running.IsFaulted)running.GetAwaiter().GetResult();}
    public void ClearPending(){pending=null;newest=null;generation++;}
    private async Task RenderPending()
    {
        rendering=true;
        try
        {
            while(!disposed && pending is {} input)
            {
                pending=null;var capturedGeneration=generation;
                // A queued view may have become hidden/stale while the preceding frame rendered.
                if(capturedGeneration!=generation || !eligible(input)){DiscardedFrames++;continue;}
                using var buffer=buffers.TryRent(input.Width,input.Height);
                // Native presentation may retain old images across a transaction.
                // Drop this obsolete frame rather than allocate beyond the pool bound.
                if(buffer is null){PoolDrops++;continue;}
                var picking=scratch;
                var frame=await Task.Run(()=>
                {
                    var result=renderer.Render(input,buffer.Raster,picking,clock.Elapsed.TotalSeconds,measureStages);
                    if(WorkerReady is not null)workerReadyAt=System.Diagnostics.Stopwatch.GetTimestamp();
                    return result;
                },token);
                var continuedAt=WorkerReady is null?0:System.Diagnostics.Stopwatch.GetTimestamp();
                if(disposed || token.IsCancellationRequested)return;
                if(capturedGeneration!=generation || !eligible(input)){DiscardedFrames++;continue;}
                if(newest is {} newer && LocalMotionFrameGate.Supersedes(input,newer))
                {
                    // Finish the replacement now. Waiting a whole additional
                    // display period after discarding would itself create a hitch.
                    pending??=newer;DiscardedFrames++;continue;
                }
                if(presentationBoundary is not null)
                {
                    await presentationBoundary(token);
                    if(disposed || token.IsCancellationRequested)return;
                    // Ordinary walking has a constant one-frame presentation
                    // offset. Scene/correction invalidation must still win.
                    if(capturedGeneration!=generation || !eligible(input) || newest is {} current &&
                        (current.SceneRevision!=input.SceneRevision || current.MovementCorrectionRevision!=input.MovementCorrectionRevision))
                    {DiscardedFrames++;continue;}
                }
                // Two picking buffers: the visible frame's identities stay immutable
                // until its replacement has finished rendering and is presented.
                WorkerReady?.Invoke(workerReadyAt,continuedAt);
                present(input,frame,buffer,picking);PresentedFrames++;
                scratch=spare??new();spare=picking;
            }
        }
        finally{rendering=false;}
    }
    private WorldPicking? spare;
    public async ValueTask DisposeAsync()
    {
        disposed=true;pending=null;newest=null;
        try{await running;}catch(OperationCanceledException)when(token.IsCancellationRequested){}
    }
}
