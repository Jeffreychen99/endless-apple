using Foundation;
using UIKit;
using Endless.Apple.World;
namespace Endless.Apple.iOS;

/// <summary>View-owned cache of original inventory icons, keyed by graphic and disposed with its owner.</summary>
internal sealed class InventoryItemArt(string root,ItemCatalog catalog):IDisposable
{
    private readonly EgfArchive archive=ClientAssets.For(root).Archive("gfx/gfx026.egf");
    private readonly Dictionary<int,UIImage?> images=[];
    public UIImage? Get(int id)
    {
        var graphic=catalog.Find(id)?.InventoryGraphic??0;
        if(graphic<=0)return null;
        if(images.TryGetValue(graphic,out var image))return image;
        return images[graphic]=LoadGraphic(archive,graphic);
    }
    internal static UIImage? LoadGraphic(EgfArchive archive,int graphic)
    {
        var raster=archive.OptionalBitmap(graphic*2);if(raster is null)return null;
        var pixels=(byte[])raster.Rgba.Clone();
        for(var i=0;i<pixels.Length;i+=4)if((pixels[i]|pixels[i+1]|pixels[i+2])==0)pixels[i+3]=0;
        using var data=NSData.FromArray(WorldRenderer.Png(new Raster(raster.Width,raster.Height,pixels)));
        return UIImage.LoadFromData(data);
    }
    public void Dispose(){foreach(var image in images.Values)image?.Dispose();images.Clear();}
}
