using Endless.Apple.iOS;
using Endless.Apple.World;
internal static class RenderVisibilityTests
{
    public static async Task<int> RunAsync()
    {
        var map=new WorldMap("Synthetic hidden view",2,2,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray());
        var input=new WorldFrameInput(map,1,0,320,396,1,[],[],[],new HashSet<(int,int)>(),null,[],[],[],null,false,null,null,null,true,0);
        // Null renderer is deliberate: any attempt to render a hidden view must fail.
        var coordinator=new WorldRenderCoordinator(null!,_=>false,(_,_,_,_)=>throw new Exception("Hidden presentation"),CancellationToken.None);
        for(var i=0;i<1000;i++)coordinator.Queue(input);
        await coordinator.DisposeAsync();
        if(coordinator.Requests!=1000 || coordinator.DiscardedFrames!=1000 || coordinator.PresentedFrames!=0 || coordinator.PoolDrops!=0)throw new Exception("Hidden frames reached render/buffer pipeline");
        coordinator.Queue(input);if(coordinator.Requests!=1000)throw new Exception("Disposed renderer accepted work");
        return 1002;
    }
}
