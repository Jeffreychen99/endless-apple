namespace Endless.Apple.Protocol;

/// <summary>Bounds session writes without introducing another reader or retrying a packet.</summary>
internal sealed class WorldWriteDeadlineStream(Stream inner,TimeProvider clock,WorldTrafficMeter? traffic=null):Stream
{
    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> data,CancellationToken token=default)
    {
        using var abort=CancellationTokenSource.CreateLinkedTokenSource(token);
        var operation=inner.WriteAsync(data,abort.Token);
        if(operation.IsCompletedSuccessfully){operation.GetAwaiter().GetResult();traffic?.Send(data.Length);return;}
        var pending=operation.AsTask();
        _=pending.ContinueWith(static task=>{_=task.Exception;},CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted|TaskContinuationOptions.ExecuteSynchronously,TaskScheduler.Default);
        try{await pending.WaitAsync(WorldRequestTimeouts.Write,clock,token);traffic?.Send(data.Length);}
        catch(TimeoutException error)
        {
            // A late write cannot become a second request on a reused socket.
            // Close before reporting failure; never replay an uncertain mutation.
            abort.Cancel();
            try{inner.Dispose();}catch(IOException){}
            throw new IOException("The connection could not send an action. Reconnect to continue.",error);
        }
    }
    public override ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken token=default)=>inner.ReadAsync(buffer,token);
    public override bool CanRead=>inner.CanRead;
    public override bool CanWrite=>inner.CanWrite;
    public override bool CanSeek=>inner.CanSeek;
    public override long Length=>inner.Length;
    public override long Position{get=>inner.Position;set=>inner.Position=value;}
    public override int Read(byte[] buffer,int offset,int count)=>inner.Read(buffer,offset,count);
    public override void Write(byte[] buffer,int offset,int count)=>throw new NotSupportedException("Session writes must be asynchronous.");
    public override void Flush()=>inner.Flush();
    public override long Seek(long offset,SeekOrigin origin)=>inner.Seek(offset,origin);
    public override void SetLength(long value)=>inner.SetLength(value);
    // Normal disposal leaves ownership with the connection. Only an uncertain
    // timed-out write aborts it above.
}
