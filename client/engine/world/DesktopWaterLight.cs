namespace Endless.Apple.World;

/// <summary>Official kind-five map lighting, sampled from the six interleaved EL2 frames.</summary>
internal sealed class DesktopWaterLight(byte[] texture)
{
    internal const int WeatherKind=5;
    private const int Width=900,Height=450,Frames=6,TickMilliseconds=100;
    private int[] upperOffsets=[],lowerOffsets=[];

    internal static DesktopWaterLight? Load(string root)
    {
        try
        {
            var data=File.ReadAllBytes(Path.Combine(root,"data","data","dat007.eds"));
            if(data.Length!=3+Frames*(Height/2)*Height || !data.AsSpan(0,3).SequenceEqual("EL2"u8))return null;
            // The final interleaved pair reaches two bytes past the asset.
            // Mirror the first payload bytes there so the hot path stays bounded.
            var length=data.Length;
            Array.Resize(ref data,length+2);
            data[length]=data[3];data[length+1]=data[4];
            return new(data);
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){return null;}
    }

    internal byte Sample(int frame,int x,int y)
    {
        int column=Wrap(x,Width),row=Wrap(y,Width);
        return texture[RowStart(frame,row)+ColumnOffset(column,row>=Height)];
    }

    // The Windows loader stores two adjacent byte pairs in each source column.
    // The painter reads x-first, making each odd x start halfway into a stored row.
    private static int ColumnOffset(int x,bool lowerHalf)
    {
        int row=x/2;
        if((x&1)==0)return row+(lowerHalf?2:0);
        if(!lowerHalf)return row+2;
        return row+1==Height?0:row+1;
    }

    private static int RowStart(int frame,int row)
    {
        int column=row%Height;
        return 2+(frame*(Height/2)+column/2)*Height+(column&1);
    }

    internal void Apply(Raster image,WorldCamera camera,double scale,long now)
    {
        long tick=Math.Max(0,now)/TickMilliseconds;
        int frame=(int)(tick/10%Frames);
        int fade=(int)(tick%310);
        int amplitude=Math.Max(0,fade<110?100-fade:fade-210);
        double gain=.4+amplitude/150.0;
        int shiftX=310+(int)Math.Round(10*Math.Sin(tick%316*.1)+camera.X*31-camera.Y*32);
        int shiftY=150+(int)Math.Round(10*Math.Sin(tick%526*.06)+camera.X*16+camera.Y*15);
        Span<int> factors=stackalloc int[256];
        for(int i=0;i<factors.Length;i++)
            factors[i]=Math.Min(255,220+(int)Math.Round(i*gain));
        if(upperOffsets.Length<image.Width)
        {
            upperOffsets=new int[image.Width];lowerOffsets=new int[image.Width];
        }
        for(int x=0;x<image.Width;x++)
        {
            int column=Wrap((int)Math.Floor((x-image.Width/2.0)/scale)+shiftX,Width);
            upperOffsets[x]=ColumnOffset(column,false);
            lowerOffsets[x]=ColumnOffset(column,true);
        }
        var pixels=image.Rgba.AsSpan();
        for(int y=0;y<image.Height;y++)
        {
            int row=Wrap((int)Math.Floor((y-image.Height/2.0)/scale)+shiftY,Width);
            int source=RowStart(frame,row);
            var offsets=row<Height?upperOffsets:lowerOffsets;
            int i=y*image.Width*4;
            for(int x=0;x<image.Width;x++,i+=4)
            {
                int factor=factors[texture[source+offsets[x]]];
                pixels[i]=(byte)(pixels[i]*factor>>8);
                pixels[i+1]=(byte)(pixels[i+1]*factor>>8);
                pixels[i+2]=(byte)(pixels[i+2]*factor>>8);
            }
        }
    }

    private static int Wrap(int value,int period)
    {
        int remainder=value%period;
        return remainder<0?remainder+period:remainder;
    }
}
