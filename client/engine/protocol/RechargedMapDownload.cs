using System.Security.Cryptography;

namespace Endless.Apple.Protocol;

/// <summary>One bounded map-file request on the session's sole reader, before entry or warp acceptance.</summary>
public static class RechargedMapDownload
{
    public const int MaximumFileSize=64003;
    public static byte[] Parse(byte[] frame, int expectedSize, bool transition,
        RechargedWireVersion version=RechargedWireVersion.Current0458)
    {
        // Official 0.4.58 0x4f493c..0x4f49fb: raw FF FF 06, embedded
        // action/family, then unencrypted file bytes. Never session-decrypt this envelope.
        var identifiers=version switch
        {
            RechargedWireVersion.Current0458 => ((byte)(transition?18:61),(byte)(transition?40:7)),
            RechargedWireVersion.Current0459 => RechargedIdentifiers0459.Outgoing(
                (byte)(transition?21:241),(byte)(transition?216:30)),
            _ => throw new InvalidDataException("Unsupported map download protocol.")
        };
        if(expectedSize is <135 or >MaximumFileSize || frame.Length!=expectedSize+5
            || frame[0]!=255 || frame[1]!=255 || frame[2]!=6
            || frame[3]!=identifiers.Item1 || frame[4]!=identifiers.Item2)
            throw new InvalidDataException("Unexpected map download envelope.");
        return frame[5..];
    }

    public static async Task<byte[]> ReadAsync(Stream stream,RechargedSession session,byte[] request,
        int expectedSize,bool transition,CancellationToken token,Action<byte[]>? onUpdate=null)
    {
        if(expectedSize is <135 or >MaximumFileSize)throw new InvalidDataException("Unsupported map download size.");
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(WorldRequestTimeouts.Area);
        await stream.WriteAsync(request,deadline.Token);
        for(var packets=0;packets<2048;packets++)
        {
            var frame=await EoWire.ReadFrameAsync(stream,deadline.Token);
            byte[]? body=null;
            try
            {
                if(frame[0]==255 && frame[1]==255)return Parse(frame,expectedSize,transition,session.WireVersion);
                body=session.Decode(frame);
                if(RechargedSession.IsSynchronizationRequest(body))await stream.WriteAsync(session.Synchronize(),deadline.Token);
                else if(body[0]==21 && body[1]==1)await stream.WriteAsync(session.AnswerKeepalive(body),deadline.Token);
                else onUpdate?.Invoke(body);
            }
            finally {CryptographicOperations.ZeroMemory(frame);if(body is not null)CryptographicOperations.ZeroMemory(body);}
        }
        throw new IOException("Map download exceeded its packet budget.");
    }
}
