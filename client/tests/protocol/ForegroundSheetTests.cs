using Endless.Apple.World;

internal static class ForegroundSheetTests
{
    public static int Run(string root,string? previews)
    {
        var art=new WorldArtwork(root);var seen=new HashSet<(int Layer,int Graphic)>();var checks=0;var animated=0;var blended=0;var captured=new HashSet<string>();
        foreach(var path in Directory.GetFiles(Path.Combine(root,"data/maps"),"*.emf"))
        {
            var map=WorldMap.Load(File.ReadAllBytes(path));
            foreach(var layer in new[]{7,13})
            foreach(var tile in map.Layers[layer])
            {
                if(!seen.Add((layer,tile.Graphic)))continue;
                var raw=art.Archive(7).OptionalBitmap(tile.Graphic);if(raw is null)continue;
                // Object loader618fc0 is shared by the layer7/13 viewport
                // branches40ed66/412f77, including crop and blend operands.
                var sheet=WallArtwork.Read(raw,objectSheet:true);
                var width=raw.Width/sheet.Frames;
                var layers=Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray();
                layers[layer]=[new(3,3,tile.Graphic)];
                var fixture=new WorldMap("Foreground sheet",7,7,0,layers);
                var empty=fixture with {Layers=Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray()};
                var camera=new WorldCamera(3,3,640,480);var origin=camera.Project(3,3);
                var expectedInterval=sheet.StyleOperand/8%6 is >=2 and <=5?50:sheet.Frames>1?250:int.MaxValue;
                if(art.AnimationInterval(fixture)!=expectedInterval)throw new Exception($"Foreground animation wake interval mismatch {tile.Graphic}");
                checks++;
                var category=$"layer{layer}-"+(sheet.StyleOperand>0?"blended":sheet.Frames>1?"animated":"plain");
                foreach(var phase in new[]{0,1,3})
                {
                    var expected=WorldRenderer.Render(empty,root,camera:camera,artwork:art);
                    var blend=WallPresentation.Blend(sheet.StyleOperand/8,sheet.StrengthOperand,0,100000);
                    RasterBlitter.Blit(expected.Rgba,expected.Width,expected.Height,sheet.Sprite,origin.X-width/2,origin.Y+16-raw.Height,
                        width,raw.Height,sourceX:Math.Min(phase,sheet.Frames-1)*width,opacity:blend.Strength,effectBlend:blend.Mode);
                    var actual=WorldRenderer.Render(fixture,root,camera:camera,artwork:art,animationFrame:phase,presentationMilliseconds:100000);
                    if(!expected.Rgba.AsSpan().SequenceEqual(actual.Rgba))throw new Exception($"Foreground sheet crop/blend mismatch layer {layer}, graphic {tile.Graphic}, phase {phase}");
                    checks++;
                    if(!captured.Contains(category) && previews is not null && !category.EndsWith("plain"))
                    {
                        Directory.CreateDirectory(previews);
                        File.WriteAllBytes(Path.Combine(previews,$"foreground-{category}-sheet-{phase}.png"),WorldRenderer.Png(actual));
                        File.WriteAllBytes(Path.Combine(previews,$"foreground-{category}-context-{phase}.png"),WorldRenderer.Png(WorldRenderer.Render(map,root,
                            camera:new(tile.X,tile.Y,620,300),artwork:art,animationFrame:phase,presentationMilliseconds:100000)));
                        if(phase==3){captured.Add(category);Console.WriteLine($"Foreground preview: {Path.GetFileName(path)}, graphic {tile.Graphic}, ({tile.X},{tile.Y})");}
                    }
                }
                if(sheet.Frames>1)animated++;
                if(sheet.StyleOperand>0)blended++;
            }
        }
        if(checks==0 || animated+blended==0)throw new Exception("No original foreground sheet coverage");
        Console.WriteLine($"Foreground sheets: {seen.Count} graphics, {animated} animated, {blended} blended.");
        return checks;
    }
}
