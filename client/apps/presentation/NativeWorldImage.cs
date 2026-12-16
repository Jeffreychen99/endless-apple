using CoreGraphics;
using System.Runtime.InteropServices;
using UIKit;
using Endless.Apple.World;
namespace Endless.Apple.iOS;

/// <summary>Present the opaque world buffer directly, without a PNG encode/decode per frame.</summary>
internal static partial class NativeWorldImage
{
    internal static CGColorSpace CreateColorSpace()=>CGColorSpace.CreateSrgb()??throw new InvalidOperationException("Unable to create the world color space.");
    public static UIImage Create(Raster raster)
        =>CreateRaster(raster,false);
    internal static UIImage CreateTransparent(Raster raster)
        =>CreateRaster(raster,true);
    private static UIImage CreateRaster(Raster raster,bool transparent)
    {
        if(raster.Width<1||raster.Height<1||raster.Rgba.Length!=checked(raster.Width*raster.Height*4))
            throw new ArgumentException("Invalid world raster.",nameof(raster));
        using var colorSpace=CreateColorSpace();
        var pixels=raster.Rgba;
        if(transparent)
        {
            pixels=(byte[])pixels.Clone();
            for(var i=0;i<pixels.Length;i+=4)
                for(var channel=0;channel<3;channel++)pixels[i+channel]=(byte)((pixels[i+channel]*pixels[i+3]+127)/255);
        }
        using var provider=new CGDataProvider(pixels);
        using var image=new CGImage(raster.Width,raster.Height,8,32,raster.Width*4,colorSpace,
            CGBitmapFlags.ByteOrder32Big|(transparent?CGBitmapFlags.PremultipliedLast:CGBitmapFlags.NoneSkipLast),provider,null,false,CGColorRenderingIntent.Default);
        // UIImage retains CGImage; CGImage retains the provider backing the immutable buffer.
        return UIImage.FromImage(image);
    }
    public static UIImage Create(FrameBufferLease frame)
    {
        var raster=frame.Raster;
        var release=frame.TransferOwnership();
        GCHandle pin=default;var providerOwnsPin=false;
        try
        {
            pin=GCHandle.Alloc(raster.Rgba,GCHandleType.Pinned);
            using var colorSpace=CreateColorSpace();
            using var provider=new CGDataProvider(pin.AddrOfPinnedObject(),raster.Rgba.Length,_=>{pin.Free();release();});
            providerOwnsPin=true;
            // Provider owns the pin/release from this point, even if image creation fails.
            using var image=new CGImage(raster.Width,raster.Height,8,32,raster.Width*4,colorSpace,
                CGBitmapFlags.ByteOrder32Big|CGBitmapFlags.NoneSkipLast,provider,null,false,CGColorRenderingIntent.Default);
            return UIImage.FromImage(image);
        }
        catch
        {
            // If provider construction failed, no native release callback owns the pin.
            // The release action is idempotent; pin ownership is tracked separately below.
            if(!providerOwnsPin){if(pin.IsAllocated)pin.Free();release();}throw;
        }
    }
}
