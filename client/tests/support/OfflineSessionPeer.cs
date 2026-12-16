using Endless.Apple.Protocol;
using System.Threading.Channels;

namespace Endless.Apple.Testing;

/// <summary>In-memory diagnostic transport. Never opens a socket or accesses accounts.</summary>
internal sealed class OfflineSessionPeer:Stream
{
    private readonly Channel<byte> bytes=Channel.CreateUnbounded<byte>();
    public int Replies {get;private set;}
    public Action<byte[]>? PacketWritten {get;set;}
    public void Send(byte[] body,int key=6){foreach(var value in EoWire.Frame(RechargedSession.Transform(body,key,true)))bytes.Writer.TryWrite(value);}
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken token=default)
    {
        if(buffer.IsEmpty)return 0;
        var value=await bytes.Reader.ReadAsync(token);
        buffer.Span[0]=value;var count=1;
        while(count<buffer.Length && bytes.Reader.TryRead(out value))buffer.Span[count++]=value;
        return count;
    }
    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer,CancellationToken token=default)
    {
        token.ThrowIfCancellationRequested();
        var body=RechargedSession.Transform(buffer.Span[2..],9,false);
        if(body[0]==241 && body[1]==1)Replies++;
        PacketWritten?.Invoke(body);
        return ValueTask.CompletedTask;
    }
    public override bool CanRead=>true;
    public override bool CanWrite=>true;
    public override bool CanSeek=>false;
    public override long Length=>throw new NotSupportedException();
    public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
    public override void Flush(){}
    public override int Read(byte[] buffer,int offset,int count)=>throw new NotSupportedException();
    public override void Write(byte[] buffer,int offset,int count)=>throw new NotSupportedException();
    public override long Seek(long offset,SeekOrigin origin)=>throw new NotSupportedException();
    public override void SetLength(long value)=>throw new NotSupportedException();
}
