using System.Security.Cryptography;
using System.Text.Json;
using Endless.Apple.World;

if(args.Length==4 && args[0]=="--npcs")
{
    var npcs=NpcCatalog.Load(args[1]);var gfx=new EgfArchive(Path.Combine(args[1],"gfx","gfx024.egf"));
    Directory.CreateDirectory(args[2]);var total=0;
    foreach(var id in args[3].Split(',').Select(int.Parse).Distinct())
    {
        var graphic=npcs.Graphic(id);
        if(graphic<=0 || gfx.OptionalBitmap((graphic-1)*40+1) is not {} source)throw new InvalidDataException($"Missing primary NPC artwork: {id}");
        // Use the same original standing frame as the native quest portrait.
        // Trim transparent padding only; never redraw or distort the monster.
        var left=source.Width;var top=source.Height;var right=-1;var bottom=-1;
        for(var y=0;y<source.Height;y++)for(var x=0;x<source.Width;x++)
        {var i=(y*source.Width+x)*4;if((source.Rgba[i]|source.Rgba[i+1]|source.Rgba[i+2])==0 || source.Rgba[i+3]==0)continue;
         left=Math.Min(left,x);right=Math.Max(right,x);top=Math.Min(top,y);bottom=Math.Max(bottom,y);}
        if(right<left)throw new InvalidDataException($"Empty NPC artwork: {id}");
        var width=right-left+1;var height=bottom-top+1;var pixels=new byte[width*height*4];
        for(var y=0;y<height;y++)for(var x=0;x<width;x++)
        {var from=((y+top)*source.Width+x+left)*4;var to=(y*width+x)*4;
         source.Rgba.AsSpan(from,4).CopyTo(pixels.AsSpan(to,4));if((pixels[to]|pixels[to+1]|pixels[to+2])==0)pixels[to+3]=0;}
        File.WriteAllBytes(Path.Combine(args[2],id+".png"),WorldRenderer.Png(new Raster(width,height,pixels)));total++;
    }
    Console.WriteLine(JsonSerializer.Serialize(new {npcIcons=total}));return;
}
if(args.Length!=2)throw new ArgumentException("Supply the local game asset root and output directory.");
var catalog=ItemCatalog.Load(args[0]);
var archive=new EgfArchive(Path.Combine(args[0],"gfx","gfx026.egf"));
Directory.CreateDirectory(args[1]);
var count=0;long bytes=0;
for(var id=2;id<=catalog.Count;id++)
{
    if(catalog.Find(id) is not {InventoryGraphic:>0} item || archive.OptionalBitmap(item.InventoryGraphic*2) is not {} raster)continue;
    // Same original resource and black color key as InventoryItemArt in the
    // Apple client. Preserve original dimensions, colors and aspect ratio.
    var pixels=(byte[])raster.Rgba.Clone();
    for(var i=0;i<pixels.Length;i+=4)if((pixels[i]|pixels[i+1]|pixels[i+2])==0)pixels[i+3]=0;
    var png=WorldRenderer.Png(new Raster(raster.Width,raster.Height,pixels));
    File.WriteAllBytes(Path.Combine(args[1],id+".png"),png);bytes+=png.Length;count++;
}
Console.WriteLine(JsonSerializer.Serialize(new {icons=count,bytes}));
