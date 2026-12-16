using System.Threading.Channels;

/// <summary>Offline byte-stream peer with bounded fragmentation and explicit EOF/fault injection.</summary>
internal sealed class SyntheticPeerStream(int maxRead=1):Stream
{
    private readonly Channel<byte> incoming=Channel.CreateUnbounded<byte>();
    public Action<byte[]>? Written;
    private readonly object inputGate=new();
    private TaskCompletionSource inputIdle=new(TaskCreationOptions.RunContinuationsAsynchronously);
    // The next empty read begins only after the preceding full packet was applied.
    // Virtual fixtures can drain synthetic replies before advancing another tick.
    public Task WaitForInputIdleAsync(CancellationToken token)
    {lock(inputGate)return inputIdle.Task.WaitAsync(token);}
    public void Receive(byte[] bytes)
    {
        if(bytes.Length==0)return;
        lock(inputGate)
        {
            if(inputIdle.Task.IsCompleted)inputIdle=new(TaskCreationOptions.RunContinuationsAsynchronously);
            foreach(var value in bytes)if(!incoming.Writer.TryWrite(value))throw new InvalidOperationException("Synthetic peer already ended.");
        }
    }
    public void EndInput(Exception? error=null)=>incoming.Writer.TryComplete(error);
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken token=default)
    {
        if(buffer.IsEmpty)return 0;
        lock(inputGate)if(!incoming.Reader.TryPeek(out _))inputIdle.TrySetResult();
        if(!await incoming.Reader.WaitToReadAsync(token))return 0;
        var count=0;var limit=Math.Min(buffer.Length,Math.Max(1,maxRead));
        while(count<limit && incoming.Reader.TryRead(out var value))buffer.Span[count++]=value;
        return count;
    }
    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer,CancellationToken token=default)
    {token.ThrowIfCancellationRequested();Written?.Invoke(buffer.ToArray());return ValueTask.CompletedTask;}
    protected override void Dispose(bool disposing){if(disposing)incoming.Writer.TryComplete();base.Dispose(disposing);}
    public override bool CanRead=>true;public override bool CanWrite=>true;public override bool CanSeek=>false;
    public override long Length=>throw new NotSupportedException();public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
    public override void Flush(){}public override int Read(byte[] b,int o,int c)=>throw new NotSupportedException();public override void Write(byte[] b,int o,int c)=>throw new NotSupportedException();
    public override long Seek(long o,SeekOrigin s)=>throw new NotSupportedException();public override void SetLength(long v)=>throw new NotSupportedException();
}
