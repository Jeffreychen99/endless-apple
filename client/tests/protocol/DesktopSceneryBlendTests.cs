using Endless.Apple.World;
internal static class DesktopSceneryBlendTests
{
    internal static int Run(string root,string? previews)
    {
        var clock=new DesktopSceneryBlendClock();var checks=0;
        int[] fast=[8,16,24,32,40,48,56,64,72,80,88,96,104,96,88,80,72,64,56,48,40,32,24,16,24];
        for(var i=0;i<fast.Length;i++)
        {
            clock.Advance(n=>n-1);
            if(clock.Percent(4)!=fast[i] || clock.Percent(10)!=fast[i])throw new Exception($"Desktop fast pulse differs at draw {i}");
            if(clock.Percent(2)!=100 || clock.Percent(3)!=100)throw new Exception("Desktop random upper endpoints differ");
            if(clock.Percent(0)!=100 || clock.Percent(1)!=100)throw new Exception("Static blend changed");
            checks+=4;
        }
        var slow=new DesktopSceneryBlendClock();
        for(var i=0;i<40;i++)
        {
            slow.Advance(_=>0);
            var expected=i<20?(i+1)*3:(39-i)*3;
            if(slow.Percent(5)!=expected || slow.Percent(2)!=80 || slow.Percent(3)!=0)throw new Exception("Desktop slow pulse or random lower endpoint differs");
            checks+=3;
        }
        var selected=new DesktopSceneryBlendClock();selected.Advance(_=>0);
        if(WallPresentation.Blend(4,200,0,999999,selected)!=(4,16))throw new Exception("Native wall ignores the shared desktop pulse");
        if(WallPresentation.Blend(4,37,0,999999,selected)!=(4,2))throw new Exception("Desktop blend rounds instead of truncating the stored float");
        checks+=2;
        for(var i=0;i<10;i++)selected.Advance(); // Initialize the thread-local random source.
        var start=GC.GetAllocatedBytesForCurrentThread();
        for(var i=0;i<10000;i++)selected.Advance();
        if(GC.GetAllocatedBytesForCurrentThread()!=start)throw new Exception("Desktop blend advance allocates after initialization");
        checks++;
        slow.Advance(_=>1);
        if(slow.Percent(5)!=3 || slow.Percent(3)!=51)throw new Exception("Desktop pulse restart or flicker enabled state differs");
        var pacedArt=new WorldArtwork(root){DesktopEnvironmentEffects=true,DesktopLifeEffects=true};var paced=pacedArt.SceneryBlendClock;pacedArt.AdvanceDesktopViewport(1000);
        foreach(var time in new[]{1001L,1016,1033,1050,1083,1099})pacedArt.AdvanceDesktopViewport(time);
        if(paced.Percent(4)!=8)throw new Exception("Movement display callbacks speed up scenery pulses");
        pacedArt.AdvanceDesktopViewport(1100);if(paced.Percent(4)!=16)throw new Exception("Scenery misses its nominal redraw gate");
        pacedArt.AdvanceDesktopViewport(100000);if(paced.Percent(4)!=24)throw new Exception("Hidden viewport replays a pulse backlog");
        if(pacedArt.DownedBodyOpacity!=149)throw new Exception("Downed pulse does not share the three eligible viewport steps");
        checks+=4;
        var offBoundary=new WorldArtwork(root){DesktopLifeEffects=true};
        offBoundary.AdvanceDesktopViewport(1050);offBoundary.AdvanceDesktopViewport(1099);offBoundary.AdvanceDesktopViewport(1100);
        if(offBoundary.DownedBodyOpacity!=146)throw new Exception("Viewport ticks drift when the first frame is between timer boundaries");
        checks++;
        var art=new WorldArtwork(root){DesktopEnvironmentEffects=true};
        var found=false;
        foreach(var path in Directory.GetFiles(Path.Combine(root,"data/maps"),"*.emf"))
        {
            var map=WorldMap.Load(File.ReadAllBytes(path)) with {LightMode=0};
            var entries=art.Scenery(map).Where(e=>e.Layer is 2 or 4 or 7 or 8 or 9 or 13 && e.WallStyle%6==4 && e.WallStrength>0).ToArray();
            if(entries.Length==0)continue;
            var tile=entries[0].Tile;var camera=new WorldCamera(tile.X,tile.Y,620,300);
            art.SceneryBlendClock.Advance(_=>0);
            var first=SceneCompositor.Render(map,root,camera:camera,artwork:art,renderFeedback:false,presentationMilliseconds:100000);
            for(var i=0;i<12;i++)art.SceneryBlendClock.Advance(_=>0);
            var peak=SceneCompositor.Render(map,root,camera:camera,artwork:art,renderFeedback:false,presentationMilliseconds:100000);
            if(first.Rgba.AsSpan().SequenceEqual(peak.Rgba))throw new Exception("Native scenery did not use the desktop pulse at a fixed timestamp");
            if(previews is not null)
            {
                Directory.CreateDirectory(previews);
                File.WriteAllBytes(Path.Combine(previews,"desktop-scenery-low.png"),WorldRenderer.Png(first));
                File.WriteAllBytes(Path.Combine(previews,"desktop-scenery-peak.png"),WorldRenderer.Png(peak));
            }
            Console.WriteLine($"Desktop blend preview: {Path.GetFileName(path)}, layer {entries[0].Layer}, graphic {tile.Graphic}.");
            found=true;checks++;break;
        }
        if(!found)throw new Exception("No original pulsing scenery fixture found");
        if(previews is not null)
        {
            var bank=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data/maps/00021.emf"))) with {LightMode=0};
            var actor=new Endless.Apple.Protocol.WorldActor(42,"Offline",9,8,0,0,0,1,0,0,100,new int[9]){Downed=true};
            var bodyArt=new WorldArtwork(root){DesktopLifeEffects=true};var camera=new WorldCamera(9,8,390,500);
            var first=WorldRenderer.Render(bank,root,[actor],camera,bodyArt,presentationMilliseconds:1000);
            var rapid=WorldRenderer.Render(bank,root,[actor],camera,bodyArt,presentationMilliseconds:1016);
            if(!first.Rgba.AsSpan().SequenceEqual(rapid.Rgba))throw new Exception("Higher-frequency display draw changes the downed pulse");
            for(var i=1;i<20;i++)bodyArt.AdvanceDesktopViewport(1000+i*100);
            var peak=WorldRenderer.Render(bank,root,[actor],camera,bodyArt,presentationMilliseconds:2900);
            File.WriteAllBytes(Path.Combine(previews,"downed-pulse-low.png"),WorldRenderer.Png(first));
            File.WriteAllBytes(Path.Combine(previews,"downed-pulse-peak.png"),WorldRenderer.Png(peak));
            checks++;
        }
        return checks+2;
    }
}
