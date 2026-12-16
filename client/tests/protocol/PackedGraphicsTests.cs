using System.IO.Compression;
using Endless.Apple.World;

internal static class PackedGraphicsTests
{
    public static int Run(string? root)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception("Packed graphics: "+why);checks++;}
        var folder=Path.Combine(Path.GetTempPath(),"eo-packed-"+Guid.NewGuid());Directory.CreateDirectory(folder);
        try
        {
            if(root is not null)foreach(var id in new[]{4,24})
            {
                var original=File.ReadAllBytes(Path.Combine(root,"gfx",$"gfx{id:D3}.egf"));
                var path=Path.Combine(folder,$"gfx{id:D3}.egf");
                using(var output=File.Create(path))using(var gzip=new GZipStream(output,CompressionLevel.Fastest))gzip.Write(original);
                var raw=new EgfArchive(Path.Combine(root,"gfx",$"gfx{id:D3}.egf"));var packed=new EgfArchive(path);
                var expected=raw.Bitmap(1);var actual=packed.Bitmap(1);
                Check(expected.Width==actual.Width && expected.Height==actual.Height && expected.Rgba.SequenceEqual(actual.Rgba),"terrain/NPC bitmap pixels are identical");
                var store=new WorldAssetStore(folder);
                Directory.CreateDirectory(Path.Combine(folder,"gfx"));File.Copy(path,Path.Combine(folder,"gfx",Path.GetFileName(path)),true);
                Check(store.CreateArchive($"gfx/gfx{id:D3}.egf").Bitmap(1).Rgba.SequenceEqual(expected.Rgba),"shared archive store loads packed art");
            }
            foreach(var broken in new byte[][]{[0x1f,0x8b],[0x1f,0x8b,..new byte[20]],[0x1f,0x8b,..new byte[16],255,255,255,127]})
            {
                var path=Path.Combine(folder,"broken.egf");File.WriteAllBytes(path,broken);var refused=false;
                try{_ = new EgfArchive(path);}catch(Exception e)when(e is InvalidDataException or EndOfStreamException){refused=true;}
                Check(refused,"truncated or oversized compressed archives fail before unbounded allocation");
            }
        }
        finally{Directory.Delete(folder,true);}
        return checks;
    }
}
