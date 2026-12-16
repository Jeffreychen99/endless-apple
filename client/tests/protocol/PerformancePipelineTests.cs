using Endless.Apple.Protocol;
using Endless.Apple.World;
using Endless.Apple.Playtest;

internal static class PerformancePipelineTests
{
    public static int Run(string? root=null)
    {
        var checks=0;
        void Check(bool value,string why){if(!value)throw new Exception("Performance pipeline: "+why);checks++;}
        var pool=new FrameBufferPool(2);
        var lease=pool.Rent(4,3);var pixels=lease.Raster.Rgba;
        var release=lease.TransferOwnership();lease.Dispose();
        using(var other=pool.Rent(4,3))Check(!ReferenceEquals(other.Raster.Rgba,pixels),"native-retained buffer cannot be overwritten");
        release();release();
        using(var first=pool.Rent(4,3))using(var second=pool.Rent(4,3))
        {Check(ReferenceEquals(first.Raster.Rgba,pixels) || ReferenceEquals(second.Raster.Rgba,pixels),"provider release enables reuse");Check(!ReferenceEquals(first.Raster.Rgba,second.Raster.Rgba),"duplicate release cannot lease one buffer twice");Check(pool.TryRent(4,3) is null,"native retention cannot grow past the pool limit");}
        using(var resized=pool.Rent(3,4))Check(resized.Raster.Width==3 && resized.Raster.Height==4,"equal byte length does not confuse dimensions");
        try{lease.TransferOwnership();throw new Exception("double ownership transfer");}catch(InvalidOperationException){checks++;}
        var gate=new PresentationValue<(int,string?)>();
        Check(gate.Changed(default) && !gate.Changed(default),"first/default state publishes once");
        Check(gate.Changed((1,"new")) && !gate.Changed((1,"new")) && gate.Changed((1,null)),"changes publish, including status clearing");
        var actor=new WorldActor(1,"Offline",38,38,0,0,0,1,0,100,100,new int[9]);
        var snapshots=new SceneSnapshotCache<WorldActor>();var snapshot=snapshots.Capture([actor]);
        Check(ReferenceEquals(snapshot,snapshots.Capture([actor])),"unchanged immutable records reuse snapshot");
        var changed=snapshots.Capture([actor with {X=39}]);
        Check(!ReferenceEquals(changed,snapshot) && snapshot[0].X==38,"updated snapshot leaves in-flight frame unchanged");
        Check(snapshots.Capture([]).Length==0,"removal clears cached scene");
        var viewer=new RecentViewer(5000);
        Check(!viewer.Active(1),"no viewer initially");viewer.Touch(100);
        Check(viewer.Active(5099) && !viewer.Active(5100),"viewer expires at monotonic boundary");viewer.Touch(6000);
        Check(viewer.Active(6001),"returning viewer resumes");
        var sizes=new RecentViewer();
        sizes.RequestViewport(100,420,320);
        Check(sizes.Viewport==(420,320),"first phone viewer renders its own viewport");
        sizes.RequestViewport(500,1100,650);
        sizes.RequestViewport(1600,420,320);
        Check(sizes.Viewport==(1100,650),"concurrent larger viewport is retained");
        sizes.RequestViewport(3100,420,320);
        Check(sizes.Viewport==(420,320),"expired desktop viewport no longer inflates phone frames");
        if(root is null)return checks;
        var store=new WorldAssetStore(root);var items=store.Items;
        Check(ReferenceEquals(items,store.Items) && ReferenceEquals(store.Classes,store.Classes),"catalogs shared within explicit owner");
        foreach(var append in new Action[]{()=>store.Items.Append([]),()=>store.Npcs.Append([]),()=>store.Classes.Append([]),()=>store.Quests.Append([]),()=>store.Skills.Append([])})
        {try{append();throw new Exception("mutable shared catalog");}catch(InvalidOperationException){checks++;}}
        var archive=store.CreateArchive("gfx/gfx004.egf");var bytes=store.LoadedArchiveBytes;
        var secondArchive=store.CreateArchive("gfx/gfx004.egf");
        Check(bytes>0 && bytes==store.LoadedArchiveBytes,"archive bytes read/retained once across owners");
        Check(!ReferenceEquals(archive,secondArchive),"decoded caches remain worker-local");
        var map=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data/maps/00015.emf")));
        var artwork=new WorldArtwork(root,assets:store);var renderer=new WorldFrameRenderer(root,artwork);
        using var buffer=pool.Rent(320,396);var camera=new WorldCamera(actor.X,actor.Y,320,396);
        foreach(var scale in new[]{.25,1,2})foreach(var phase in new[]{0,1,2,3})
        {
            var picking=new WorldPicking();var directPicking=new WorldPicking();
            var input=new WorldFrameInput(map,1,0,320,396,scale,[actor],[],[],new HashSet<(int,int)>(),null,[],[],[],1,false,null,null,null,true,phase){PresentationMilliseconds=100000};
            var result=renderer.Render(input,buffer.Raster,picking,1);
            var direct=WorldRenderer.Render(map,root,[actor],camera,artwork,animationFrame:phase,picking:directPicking,scale:scale,presentationMilliseconds:100000);
            Check(direct.Rgba.AsSpan().SequenceEqual(buffer.Raster.Rgba),"pooled pipeline matches existing exact RGBA");
            for(var y=0;y<396;y+=19)for(var x=0;x<320;x+=19)
                Check(picking.ActorAt(x,y)==directPicking.ActorAt(x,y) && picking.ObjectAt(x,y)==directPicking.ObjectAt(x,y),"pooled picking unchanged");
            Check(result.RenderMilliseconds>=0 && result.AllocatedBytes>=0,"per-frame stage/allocation measurement");
        }
        Console.WriteLine($"Shared archive files: {store.LoadedArchiveBytes:N0} retained bytes; repeated owner does not duplicate raw data.");
        return checks;
    }
}
