namespace Endless.Apple.World;

/// <summary>Official current spell atlas; creature icons and classic gfx025 are unrelated.</summary>
public static class SkillIconArt
{
    public const int ArchiveId=2;
    public static Raster? Read(EgfArchive archive,int icon)
    {
        if(icon is <1 or >160)return null;
        // Current447918:30px cells,31px columns,62px row pairs
        // (normal/selected), origin20,10. gfx002/6, not creature atlas gfx003/19.
        var sheet=archive.Bitmap(6);var x=20+(icon-1)%20*31;var y=10+(icon-1)/20*62;
        if(x+30>sheet.Width || y+30>sheet.Height)throw new InvalidDataException("Unsupported skill icon atlas.");
        var rgba=new byte[30*30*4];
        for(var row=0;row<30;row++)Array.Copy(sheet.Rgba,((y+row)*sheet.Width+x)*4,rgba,row*30*4,30*4);
        for(var p=0;p<rgba.Length;p+=4)if(rgba[p]==0 && rgba[p+1]==0 && rgba[p+2]==0)rgba[p+3]=0;
        return new(30,30,rgba);
    }
}
