using System.Threading;

namespace Endless.Apple.World;

/// <summary>Session-owned exact-size buffers; presentation must release before reuse.</summary>
public sealed class FrameBufferPool(int capacity=3)
{
    private readonly List<Raster> available=[];
    private readonly int limit=capacity>0?capacity:throw new ArgumentOutOfRangeException(nameof(capacity));
    private int leased;
    public FrameBufferLease Rent(int width,int height)=>TryRent(width,height)
        ??throw new InvalidOperationException("All frame buffers are retained by rendering/presentation.");
    public FrameBufferLease? TryRent(int width,int height)
    {
        if(width<1 || height<1)throw new ArgumentOutOfRangeException(nameof(width));
        lock(available)
        {
            if(leased==limit)return null;
            var index=available.FindIndex(r=>r.Width==width && r.Height==height);
            Raster raster;
            if(index>=0){raster=available[index];available.RemoveAt(index);}
            else
            {
                if(available.Count+leased==limit)available.RemoveAt(available.Count-1);
                raster=new(width,height,new byte[checked(width*height*4)]);
            }
            leased++;return new(this,raster);
        }
    }
    internal void Return(Raster raster)
    {lock(available){leased--;available.Add(raster);}}

}

public sealed class FrameBufferLease : IDisposable
{
    private readonly FrameBufferPool pool;
    private int ownership;
    public Raster Raster {get;}
    internal FrameBufferLease(FrameBufferPool pool,Raster raster){this.pool=pool;Raster=raster;}
    /// <summary>Transfer release to the native data provider, including its retained copies.</summary>
    public Action TransferOwnership()
    {
        if(Interlocked.CompareExchange(ref ownership,1,0)!=0)throw new InvalidOperationException("Frame ownership already released or transferred.");
        return ()=>{if(Interlocked.CompareExchange(ref ownership,2,1)==1)pool.Return(Raster);};
    }
    public void Dispose(){if(Interlocked.CompareExchange(ref ownership,2,0)==0)pool.Return(Raster);}
}
