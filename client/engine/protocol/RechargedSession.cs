using System.Net.Sockets;
using System.Security.Cryptography;

namespace Endless.Apple.Protocol;

/// <summary>0.4.57c pre-login session framing; see client/docs/protocol/INIT-0457.md.</summary>
public sealed partial class RechargedSession
{
    private readonly byte credentialParameter;
    private readonly RechargedWireVersion wireVersion;
    internal RechargedWireVersion WireVersion => wireVersion;
    private int incoming;
    private int outgoing;
    private int sequenceStart;
    private readonly int player;
    public int PlayerId => player;
    private int counter;
    public event Action<byte,byte>? PacketPrepared;
    // Optional wire metadata only; never exposes payloads or authentication text.
    public event Action<byte,byte,int>? PacketReceived;
    public event Action? FrameReceived;

    public RechargedSession(byte[] initialization, int challenge, RechargedWireVersion wireVersion)
    {
        if (Handshake.Parse(initialization, challenge, ProtocolDialect.Recharged).Status != "init-received")
            throw new InvalidDataException("A current initialization response is required.");
        this.wireVersion = wireVersion;
        credentialParameter = unchecked((byte)(challenge % 250 + 2 + initialization[14] + 130));
        incoming = EoWire.Number(initialization.AsSpan(5, 2));
        outgoing = EoWire.Number(initialization.AsSpan(7, 2)) + challenge % 11;
        sequenceStart = initialization[3] + initialization[4] - 11;
        player = EoWire.Number(initialization.AsSpan(9, 2));
        if (sequenceStart < 0 || incoming == 0 || outgoing == 0)
            throw new InvalidDataException("Invalid session parameters.");
    }

    public static byte[] Transform(ReadOnlySpan<byte> body, int parameter, bool encode)
    {
        var output = body.ToArray();
        for (var i = 0; i < output.Length; i++)
            output[i] = unchecked((byte)(output[i] + (encode ? 1 : -1) * (parameter + i + 4)));
        return output;
    }

    public byte[] Accept()
    {
        // Official encoder emits the low two base-253 digits for these values.
        var payload=new byte[6];var writer=new EoSpanWriter(payload);
        writer.WriteNumber(outgoing%64009,2);writer.WriteNumber(incoming,2);writer.WriteNumber(player,2);writer.EnsureEnd();
        return Packet(3, 1, payload);
    }

    public static bool IsSynchronizationRequest(ReadOnlySpan<byte> body) =>
        body.Length == 3 && body[0] == 244 && body[1] == 3;

    public byte[] Synchronize() => Packet(244, 3, [(byte)'k']);

    internal byte[] AnswerHumanVerification(int context,ReadOnlySpan<byte> answer)
    {
        if(wireVersion is not (RechargedWireVersion.Current0458 or RechargedWireVersion.Current0459) || context<0 || answer.Length!=5)
            throw new WorldVerificationException();
        // Official507a80: context + initialized player ID, short, then five
        // entered bytes. The original short writer retains the low two digits.
        Span<byte> payload=stackalloc byte[7];
        EoWire.WriteNumber((int)(((long)context+player)%64009),payload[..2]);answer.CopyTo(payload[2..]);
        try{return Packet(3,99,payload);}
        finally{CryptographicOperations.ZeroMemory(payload);}
    }

    // Official 0.4.58: 0x4fc48c local18/26, 0x4fc22c guild1/26,
    // 0x4fbffc whisper43/26 (name FF message). No delivery acknowledgement is implied.
    public byte[] SendChat(WorldChatSubmission value)
    {
        if(wireVersion is not (RechargedWireVersion.Current0458 or RechargedWireVersion.Current0459))throw new InvalidOperationException("Chat requires the current protocol.");
        return Packet(WorldChat.Action(value.Channel),200,WorldChat.Payload(value));
    }

    // Current 0x4fb6a4 / 0x4fb640: wire31/25 "y", wire32/25 "n".
    public byte[] SetGlobalChat(bool open)
    {
        if(wireVersion is not (RechargedWireVersion.Current0458 or RechargedWireVersion.Current0459))throw new InvalidOperationException("Global chat requires the current protocol.");
        return Packet(open?(byte)36:(byte)37,180,[(byte)(open?'y':'n')]);
    }

    internal byte[] RefuseWhisper(string sender)
    {
        if(wireVersion!=RechargedWireVersion.Current0459 || !RechargedSocialDirectory.ValidName(sender))
            throw new InvalidDataException("Invalid whisper refusal.");
        // 4fd0b0: raw23/27, sender name as the whole payload.
        return Packet(31,180,System.Text.Encoding.ASCII.GetBytes(sender));
    }

    public byte[] AnswerKeepalive(ReadOnlySpan<byte> body)
    {
        // Connection/Ping: divisor char, dividend int, trailing char (unused).
        if (body.Length != 8 || body[0] != 21 || body[1] != 1)
            throw new InvalidDataException("Unexpected keepalive layout.");
        var divisor = EoWire.Number(body.Slice(2, 1));
        var dividend = EoWire.Number(body.Slice(3, 4));
        _ = EoWire.Number(body.Slice(7, 1));
        if (divisor == 0 || dividend < 12)
            throw new InvalidDataException("Invalid keepalive parameters.");
        var nextSequence = (dividend - 12) / divisor - divisor;
        if (nextSequence < 0) throw new InvalidDataException("Invalid keepalive sequence.");
        sequenceStart = nextSequence;
        return Packet(241, 1, [(byte)'k']);
    }

    private byte[] Packet(byte action, byte family, ReadOnlySpan<byte> payload)
    {
        PacketPrepared?.Invoke(action,family);
        if(wireVersion==RechargedWireVersion.Current0459)(action,family)=RechargedIdentifiers0459.Outgoing(action,family);
        else if(wireVersion==RechargedWireVersion.Current0458)(action,family)=RechargedIdentifiers.Outgoing(action,family);
        counter = (counter + 1) % 10;
        var frame=new byte[checked(5+payload.Length)];
        try
        {
            EoWire.WriteNumber(frame.Length-2,frame.AsSpan(0,2));
            var body=frame.AsSpan(2);body[0]=action;body[1]=family;
            EoWire.WriteNumber((sequenceStart+counter)%253,body.Slice(2,1));payload.CopyTo(body[3..]);
            // Encrypt in the final frame; no plaintext body or transformed copy escapes.
            for(var i=0;i<body.Length;i++)body[i]=unchecked((byte)(body[i]+outgoing+i+4));
            return frame;
        }
        catch {CryptographicOperations.ZeroMemory(frame);throw;}
    }

    private byte[] PacketChar(byte action,byte family,int value)
    {
        Span<byte> payload=stackalloc byte[1];EoWire.WriteNumber(value,payload);
        return Packet(action,family,payload);
    }

    private byte[] PacketCoordinates(byte action,byte family,int direction,int x,int y)
    {
        Span<byte> payload=stackalloc byte[3];var writer=new EoSpanWriter(payload);
        writer.WriteNumber(direction,1);writer.WriteNumber(x,1);writer.WriteNumber(y,1);writer.EnsureEnd();
        return Packet(action,family,payload);
    }
    internal bool SupportsPlayerGhosting=>wireVersion is RechargedWireVersion.Current0458 or RechargedWireVersion.Current0459;

    public byte[] Decode(byte[] body)
    {
        FrameReceived?.Invoke();
        var decoded=Transform(body,incoming,false);
        if(decoded.Length>=2)PacketReceived?.Invoke(decoded[0],decoded[1],decoded.Length);
        if(wireVersion==RechargedWireVersion.Current0459)RechargedIdentifiers0459.NormalizeIncoming(decoded);
        else if(wireVersion==RechargedWireVersion.Current0458)RechargedIdentifiers.NormalizeIncoming(decoded);
        if(wireVersion==RechargedWireVersion.Current0459 && decoded.Length>=2 && decoded[1]==222)SocialDirectory.Receive(decoded);
        return decoded;
    }

    public static async Task<SessionCheckResult> CheckAsync(ServerProfile profile, string identity, CancellationToken token, bool watch = false, IProgress<SessionCheckResult>? progress = null)
    {
        if (profile.Dialect != ProtocolDialect.Recharged) throw new ArgumentException("Requires Recharged profile.");
        // EO sends small latency-sensitive commands; do not hold a swing behind
        // an outstanding TCP acknowledgement while waiting to batch more bytes.
        using var socket = new TcpClient { NoDelay = true };
        await socket.ConnectAsync(profile.Host, profile.Port, token);
        var stream = socket.GetStream();
        return await CheckStreamAsync(stream, profile, identity, token, watch, progress);
    }

    internal static async Task<SessionCheckResult> CheckStreamAsync(Stream stream, ServerProfile profile,
        string identity, CancellationToken token, bool watch = false, IProgress<SessionCheckResult>? progress = null)
    {
        var challenge = RandomNumberGenerator.GetInt32(1, 1_000_000);
        await stream.WriteAsync(Handshake.Request(profile, challenge, identity), token);
        var initial = await EoWire.ReadFrameAsync(stream, token);
        var result = Handshake.Parse(initial, challenge, profile.Dialect);
        if (result.Status != "init-received") return new(result.Status, result.Message, false, null, null, 0);
        var session = new RechargedSession(initial, challenge, profile.WireVersion);
        await stream.WriteAsync(session.Accept(), token);
        // Bounded pre-login observation. No account query or gameplay command.
        using var observation = CancellationTokenSource.CreateLinkedTokenSource(token);
        observation.CancelAfter(TimeSpan.FromSeconds(watch ? 45 : 20));
        var synchronizationReplies = 0;
        var keepaliveReplies = 0;
        try
        {
            for (var packets = 0; packets < 64; packets++)
            {
                var frame = await EoWire.ReadFrameAsync(stream, observation.Token);
                if (frame[0] == 255 && frame[1] == 255)
                    return new("session-not-verified", "Server returned another initialization packet after acknowledgement.", true, 255, 255, frame.Length);
                var decoded = session.Decode(frame);
                if (IsSynchronizationRequest(decoded))
                {
                    await stream.WriteAsync(session.Synchronize(), observation.Token);
                    synchronizationReplies++;
                    if (watch)
                    {
                        if (synchronizationReplies == 1)
                            progress?.Report(new("observing-session", "Server synchronization received. Checking that the connection stays open for 45 seconds…", true, 244, 3, decoded.Length));
                        continue;
                    }
                    return new("synchronization-replied", "Received the server's pre-login synchronization request and sent its reply.",
                        true, decoded[0], decoded[1], decoded.Length);
                }
                if (decoded[0] == 21 && decoded[1] == 1)
                {
                    await stream.WriteAsync(session.AnswerKeepalive(decoded), observation.Token);
                    keepaliveReplies++;
                    if (watch)
                    {
                        progress?.Report(new("observing-session", "Server keepalive received and answered. Continuing the connection check…", true, 21, 1, decoded.Length));
                        continue;
                    }
                    return new("keepalive-replied", "Received and answered the server keepalive.", true, 21, 1, decoded.Length);
                }
                return new("session-response", "Received a packet after connection acknowledgement.",
                    true, decoded[0], decoded[1], decoded.Length);
            }
            return new("packet-limit", "Stopped after 64 packets.", true, null, null, 0);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            if (watch && synchronizationReplies > 0)
                return new("session-observed", $"Connection stayed open for 45 seconds; answered {synchronizationReplies} synchronization requests and {keepaliveReplies} keepalives. Authentication is not implemented.", true, null, null, 0);
            return new("session-unconfirmed", $"Acknowledgement sent; no recognized synchronization arrived within {(watch ? 45 : 20)} seconds.", true, null, null, 0);
        }
        catch (EndOfStreamException)
        {
            return new("session-closed", "Server closed the connection after acknowledgement.", true, null, null, 0);
        }
    }
}

public enum SessionFailureCause
{
    SignInResponseLimit,
    SignInTimeout,
    SignInConnectionClosed,
    MovementConfirmationTimeout,
    WorldLoadingTimeout,
    CombatConfirmationTimeout,
}

public sealed class SessionRecoveryException(SessionFailureCause cause, string message) : IOException(message)
{
    public SessionFailureCause Cause { get; } = cause;
}

public sealed record SessionCheckResult(string Status, string Message, bool AcknowledgementSent, int? Action, int? Family, int ResponseBytes)
{
    public SessionFailureCause? FailureCause {get;init;}
    public bool StartupRetryable {get;init;}
    public int? InitializationReplyCode {get;init;}
    public IReadOnlyList<RechargedCharacter>? Characters { get; init; }
    public CharacterCreationLimits? CreationLimits {get;init;}
    public bool CanReviseCharacterName {get;init;}
    public CharacterDeletionOffer? Deletion { get; init; }
    public RechargedWelcome? Welcome { get; init; }
}
