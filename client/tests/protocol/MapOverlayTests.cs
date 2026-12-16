using Endless.Apple.World;

internal static class MapOverlayTests
{
    public static int Run(string root)
    {
        var art=new WorldArtwork(root);var checkedGraphics=new HashSet<int>();var checks=0;var oversized=0;var animated=0;
        foreach(var path in Directory.GetFiles(Path.Combine(root,"data/maps"),"*.emf"))
        {
            var map=WorldMap.Load(File.ReadAllBytes(path));
            foreach(var tile in map.Layers[2])
            {
                if(!checkedGraphics.Add(tile.Graphic))continue;
                var source=art.Archive(5).OptionalBitmap(tile.Graphic);if(source is null)continue;
                var frames=1;
                if(source.Width>=2 && source.Rgba[0]==8 && source.Rgba[1]==8 && source.Rgba[2] is 8 or 16)
                {
                    frames=source.Rgba[4] switch {8=>1,16=>2,24=>8,_=>4};
                    if(source.Width%frames!=0)frames=1;
                }
                var layers=Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray();
                layers[2]=[new(1,1,tile.Graphic)];
                var isolated=new WorldMap("Overlay",3,3,0,layers);
                var entry=art.Scenery(isolated).Single();
                var width=source.Width/frames;
                if(entry.Frames!=frames || entry.Width!=width || entry.Left!=-width/2 || entry.Top!=-source.Height/2)
                    throw new Exception($"Map-stamp crop or center differs from original helpers for graphic {tile.Graphic}");
                if(width>64 || source.Height>32)oversized++;
                if(frames>1)animated++;
                checks++;
            }
        }
        if(oversized==0 || animated==0)throw new Exception("Original overlay coverage missed large or animated graphics");
        Console.WriteLine($"Original overlay geometry: {checks} graphics, {oversized} larger than a tile, {animated} animated sheets.");
        return checks;
    }
}
