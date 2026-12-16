using System.Buffers;
using System.Security.Cryptography;
using System.Threading.Channels;
namespace Endless.Apple.Protocol;

/// <summary>One background socket reader with bounded, ordered read-ahead. No world state or UI on its worker.</summary>
public sealed class WorldReceivePumpStream:Stream
{
    private const int ChunkSize=8192;
    private readonly Stream inner;
    private readonly record struct Chunk(byte[] Buffer,int Count);
    private readonly ArrayPool<byte> pool;
    private readonly Channel<Chunk> chunks=Channel.CreateBounded<Chunk>(new BoundedChannelOptions(8){SingleReader=true,SingleWriter=true,FullMode=BoundedChannelFullMode.Wait});
    private readonly CancellationTokenSource stop;
    private readonly Task producer;
    private Chunk? current;private int offset;private bool disposed;
    public WorldReceivePumpStream(Stream inner,CancellationToken token)
    :this(inner,token,ArrayPool<byte>.Shared){}
    internal WorldReceivePumpStream(Stream inner,CancellationToken token,ArrayPool<byte> pool)
    {this.inner=inner;this.pool=pool;stop=CancellationTokenSource.CreateLinkedTokenSource(token);producer=Task.Run(PumpAsync);}
    private async Task PumpAsync()
    {
        Exception? failure=null;byte[]? buffer=null;
        try
        {
            while(true)
            {
                buffer=pool.Rent(ChunkSize);
                var count=await inner.ReadAsync(buffer.AsMemory(0,ChunkSize),stop.Token).ConfigureAwait(false);
                if(count==0)break;
                await chunks.Writer.WriteAsync(new(buffer,count),stop.Token).ConfigureAwait(false);buffer=null;
            }
        }
        catch(OperationCanceledException)when(stop.IsCancellationRequested){}
        catch(Exception error){failure=error;}
        finally{if(buffer is not null)Release(buffer);chunks.Writer.TryComplete(failure);}
    }
    private void Release(byte[] buffer)
    {
        CryptographicOperations.ZeroMemory(buffer);pool.Return(buffer);
    }
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken token=default)
    {
        if(buffer.IsEmpty)return 0;
        token.ThrowIfCancellationRequested();
        ObjectDisposedException.ThrowIf(disposed,this);
        if(current is null)
        {
            if(!await chunks.Reader.WaitToReadAsync(token).ConfigureAwait(false))return 0;
            if(!chunks.Reader.TryRead(out var next))throw new IOException("The receive queue ended unexpectedly.");
            current=next;offset=0;
        }
        var chunk=current.Value;
        var count=Math.Min(buffer.Length,chunk.Count-offset);chunk.Buffer.AsMemory(offset,count).CopyTo(buffer);offset+=count;
        if(offset==chunk.Count){Release(chunk.Buffer);current=null;offset=0;}
        return count;
    }
    public override ValueTask WriteAsync(ReadOnlyMemory<byte> data,CancellationToken token=default)=>inner.WriteAsync(data,token);
    public override async ValueTask DisposeAsync()
    {
        if(disposed)return;disposed=true;stop.Cancel();inner.Dispose();
        await producer.ConfigureAwait(false);
        if(current is not null){Release(current.Value.Buffer);current=null;}
        while(chunks.Reader.TryRead(out var buffer))Release(buffer.Buffer);
        stop.Dispose();GC.SuppressFinalize(this);
    }
    // A synchronous abort (e.g. uncertain write timeout) must terminate the actual socket.
    protected override void Dispose(bool disposing){if(disposing && !disposed){stop.Cancel();inner.Dispose();}base.Dispose(disposing);}
    public override bool CanRead=>!disposed;public override bool CanWrite=>!disposed && inner.CanWrite;public override bool CanSeek=>false;
    public override long Length=>throw new NotSupportedException();public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
    public override int Read(byte[] buffer,int offset,int count)=>throw new NotSupportedException("Use asynchronous session reads.");
    public override void Write(byte[] buffer,int offset,int count)=>throw new NotSupportedException("Use asynchronous session writes.");
    public override void Flush()=>inner.Flush();public override long Seek(long offset,SeekOrigin origin)=>throw new NotSupportedException();public override void SetLength(long value)=>throw new NotSupportedException();
}
