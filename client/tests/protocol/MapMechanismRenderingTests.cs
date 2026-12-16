using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class MapMechanismRenderingTests
{
    public static int Run(string root,string? previews)
    {
        var art=new WorldArtwork(root);var checks=0;var captured=new HashSet<int>();
        foreach(var path in Directory.GetFiles(Path.Combine(root,"data/maps"),"*.emf"))
        {
            var map=WorldMap.Load(File.ReadAllBytes(path));
            foreach(var entry in art.Scenery(map).Where(e=>e.Mechanism is not null && e.Frames>1 && e.Sprite is not null))
            {
                var mechanism=entry.Mechanism!.Value;
                var layers=Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray();
                layers[entry.Layer]=[entry.Tile];
                var isolated=new WorldMap("Offline mechanism",map.Width,map.Height,0,layers){Mechanisms=[mechanism]};
                var ordinary=isolated with {Mechanisms=[],Layers=Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray()};
                var camera=new WorldCamera(mechanism.X,mechanism.Y,240,240);
                foreach(var active in new[]{false,true})foreach(var dial in new[]{0,1,2,9})
                {
                    var state=new MapMechanismState(active,dial,0);
                    var expectedFrame=Math.Clamp(entry.Layer is 2 or 10?(active!=mechanism.InvertActivation?1:0):mechanism.Kind==2?dial:active?1:0,0,entry.Frames-1);
                    // Independent crop also covers eight-frame dials, beyond the
                    // four-frame ordinary scenery animation cycle.
                    var expected=WorldRenderer.Render(ordinary,root,camera:camera,artwork:art,presentationMilliseconds:100000);
                    var origin=camera.Project(mechanism.X,mechanism.Y);
                    var blend=entry.Layer is 2 or 4?WallPresentation.Blend(entry.WallStyle,entry.WallStrength,0,100000):(0,255);
                    RasterBlitter.Blit(expected.Rgba,expected.Width,expected.Height,entry.Sprite!,origin.X+entry.Left,origin.Y+entry.Top,
                        entry.Width,entry.Sprite!.Height,sourceX:expectedFrame*entry.Width,opacity:blend.Item2,effectBlend:blend.Item1);
                    var actual=WorldRenderer.Render(isolated with {MechanismStates=new Dictionary<int,MapMechanismState>{{mechanism.Id,state}}},root,
                        camera:camera,artwork:art,animationFrame:3,presentationMilliseconds:100000);
                    if(!expected.Rgba.AsSpan().SequenceEqual(actual.Rgba))throw new Exception($"Mechanism frame mismatch {path} at {mechanism.X},{mechanism.Y}");
                    checks++;
                    if(!captured.Contains(entry.Layer) && previews is not null && dial==0)
                    {
                        Directory.CreateDirectory(previews);
                        File.WriteAllBytes(Path.Combine(previews,$"mechanism-layer{entry.Layer}-{(active?"on":"off")}.png"),WorldRenderer.Png(actual));
                        var context=map with {MechanismStates=new Dictionary<int,MapMechanismState>{{mechanism.Id,state}}};
                        File.WriteAllBytes(Path.Combine(previews,$"mechanism-context-layer{entry.Layer}-{(active?"on":"off")}.png"),WorldRenderer.Png(
                            WorldRenderer.Render(context,root,camera:new(mechanism.X,mechanism.Y,620,300),artwork:art,animationFrame:0,presentationMilliseconds:100000)));
                        if(active){captured.Add(entry.Layer);Console.WriteLine($"Mechanism preview: {Path.GetFileName(path)} ({mechanism.X},{mechanism.Y}), graphic {entry.Tile.Graphic}");}
                    }
                }
                if(art.AnimationInterval(isolated)!=int.MaxValue)throw new Exception("Settled mechanism unnecessarily keeps scenery animation awake");
                checks++;
            }
        }
        if(checks==0)throw new Exception("No original animated mechanisms tested");
        return checks;
    }
}
