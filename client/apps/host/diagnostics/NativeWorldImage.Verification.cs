#if DEBUG
using CoreGraphics;
using Foundation;
using System.Runtime.InteropServices;
using UIKit;
using Endless.Apple.World;
namespace Endless.Apple.iOS;

internal static partial class NativeWorldImage
{
    public static void Verify()
    {
        byte[] expected=[255,0,0,255,0,255,0,255,0,0,255,255,255,255,255,255];
        var raster=new Raster(2,2,expected);
        using var native=Create(raster);
        using var png=NSData.FromArray(WorldRenderer.Png(raster));
        using var decoded=UIImage.LoadFromData(png)!;
        byte[] Pixels(UIImage image)
        {
            using var color=CreateColorSpace();
            using var context=new CGBitmapContext(IntPtr.Zero,2,2,8,8,color,CGBitmapFlags.ByteOrder32Big|CGBitmapFlags.PremultipliedLast);
            context.DrawImage(new CGRect(0,0,2,2),image.CGImage!);
            var bytes=new byte[16];Marshal.Copy(context.Data,bytes,0,bytes.Length);return bytes;
        }
        if(!Pixels(native).SequenceEqual(Pixels(decoded)))throw new Exception("Native world image changed pixel colors or orientation.");
        var pool=new FrameBufferPool();
        using(var lease=pool.Rent(2,2))
        {
            expected.CopyTo(lease.Raster.Rgba,0);
            using var first=Create(lease);
            using var retained=UIImage.FromImage(first.CGImage!);
            first.Dispose();lease.Dispose();
            using var next=pool.Rent(2,2);
            if(ReferenceEquals(next.Raster.Rgba,lease.Raster.Rgba))throw new Exception("Native-retained frame was recycled early.");
            Array.Fill(next.Raster.Rgba,(byte)0);
            if(!Pixels(retained).SequenceEqual(Pixels(decoded)))throw new Exception("Retained native frame changed after another render.");
        }
        var pixels=new byte[320*480*4];
        for(var i=0;i<pixels.Length;i+=4){pixels[i]=(byte)(i%251);pixels[i+1]=(byte)(i%127);pixels[i+2]=(byte)(i%67);pixels[i+3]=255;}
        var frame=new Raster(320,480,pixels);
        var clock=System.Diagnostics.Stopwatch.StartNew();
        for(var i=0;i<10;i++){using var data=NSData.FromArray(WorldRenderer.Png(frame));using var image=UIImage.LoadFromData(data);}
        var pngMs=clock.Elapsed.TotalMilliseconds;clock.Restart();
        for(var i=0;i<10;i++){using var image=Create(frame);}
        Console.WriteLine($"Native world image checks passed: equal RGB/orientation. Ten frame presentations: PNG {pngMs:F1} ms; native {clock.Elapsed.TotalMilliseconds:F1} ms.");
    }
}
#endif
