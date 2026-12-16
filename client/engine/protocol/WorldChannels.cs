namespace Endless.Apple.Protocol;

public enum WorldChannelKind { Public, Private }
public enum WorldChannelMode { Unknown, Shadow, Public, Private, Dungeon, Housing }
internal enum ChannelOperation { Browse, Switch, CreatePrivate }

public sealed record WorldChannel(int Id, WorldChannelKind Kind, int Status);

public sealed record WorldChannelDirectory(int CurrentId, long SwitchAfter,
    IReadOnlyList<WorldChannel> Rows, WorldChannel? PrivateChannel, bool OffersPrivateChannel)
{
    internal static WorldChannelDirectory Read(ReadOnlySpan<byte> body, long now)
    {
        var header = new EoSpanReader(TakeField(ref body));
        bool offersPrivateChannel = header.ReadNumber(1) == 1;
        int current = header.ReadNumber(1);
        long switchAfter = now + header.ReadNumber(2) * 1000L;
        header.EnsureEnd();

        var rows = new List<WorldChannel>();
        var ids = new HashSet<int>();
        ReadRows(TakeField(ref body), WorldChannelKind.Public, rows, ids);
        ReadRows(TakeField(ref body), WorldChannelKind.Private, rows, ids);
        var additional = new EoSpanReader(TakeField(ref body));
        WorldChannel? privateChannel = additional.Remaining == 0 ? null :
            new(additional.ReadNumber(2), WorldChannelKind.Private, additional.ReadNumber(1));
        additional.EnsureEnd();
        if (!body.IsEmpty) throw new InvalidDataException("Unexpected channel directory suffix.");
        return new(current, switchAfter, rows.AsReadOnly(), privateChannel, offersPrivateChannel);
    }

    private static ReadOnlySpan<byte> TakeField(ref ReadOnlySpan<byte> body)
    {
        int end = body.IndexOf((byte)255);
        if (end < 0)
        {
            var last = body;
            body = [];
            return last;
        }
        var field = body[..end];
        body = body[(end + 1)..];
        return field;
    }

    private static void ReadRows(ReadOnlySpan<byte> bytes, WorldChannelKind kind,
        List<WorldChannel> rows, HashSet<int> ids)
    {
        if (bytes.Length % 3 != 0 || bytes.Length / 3 + rows.Count > 252)
            throw new InvalidDataException("Invalid channel directory rows.");
        var reader = new EoSpanReader(bytes);
        while (reader.Remaining > 0)
        {
            int id = reader.ReadNumber(2);
            int status = reader.ReadNumber(1);
            if (!ids.Add(id)) throw new InvalidDataException("Duplicate channel identifier.");
            rows.Add(new(id, kind, status));
        }
    }
}

public sealed partial class RechargedSession
{
    internal byte[] ChannelPacket(ChannelOperation operation, int id) => operation switch
    {
        ChannelOperation.Browse => Packet(1,217,EoWire.Number(1,1)),         // 500390, raw 1/43
        ChannelOperation.CreatePrivate => Packet(16,217,EoWire.Number(1,1)), // 5007b8, raw 13/43
        ChannelOperation.Switch => Packet(21,217,EoWire.Number(id,1)),       // 500744, raw 16/43
        _ => throw new ArgumentOutOfRangeException(nameof(operation)),
    };
}

public sealed partial class RechargedWorldState
{
    public WorldChannelDirectory? Channels { get; private set; }
    public string? ChannelStatus { get; private set; }
    public WorldChannelMode ChannelMode { get; private set; }

    private bool ReceiveChannelMode(ReadOnlySpan<byte> body)
    {
        if (body.Length != 1) return false;
        try
        {
            int mode = EoWire.Number(body);
            var current = mode <= (int)WorldChannelMode.Housing ? (WorldChannelMode)mode : WorldChannelMode.Unknown;
            if (current == ChannelMode) return false;
            ChannelMode = current;
            return true;
        }
        catch (InvalidDataException) { return false; }
    }
    public bool ChannelPending => channelAction.Command is not null;

    private readonly PendingWorldAction<WorldCommand> channelAction = new();
    private WorldChannel? selectedChannel;
    private ChannelOperation channelOperation;
    private bool channelDirectoryDismissed;

    private bool ChannelBrowseReady => worldWireVersion == RechargedWireVersion.Current0459 &&
        Entered && !TransitionPending && !CutsceneInputLocked && !HumanVerificationRequired;

    public bool OpenChannels() => QueueChannel(ChannelOperation.Browse);

    private bool CanChangeChannel(WorldChannelDirectory directory) =>
        ChannelBrowseReady && TransferReady && !InventoryTransferBusy &&
        ReferenceEquals(Channels, directory) && NowMilliseconds >= directory.SwitchAfter;

    public bool CanSwitchChannel(WorldChannelDirectory directory, WorldChannel row) =>
        !ChannelPending && ChannelSwitchReady(directory, row);

    private bool ChannelSwitchReady(WorldChannelDirectory directory, WorldChannel row) =>
        CanChangeChannel(directory) &&
        (directory.Rows.Any(candidate => ReferenceEquals(candidate, row)) ||
            directory.OffersPrivateChannel && ReferenceEquals(directory.PrivateChannel, row)) &&
        row.Id is > 0 and < 253 && row.Id != directory.CurrentId && row.Status != 2;

    public bool SwitchChannel(WorldChannelDirectory directory, WorldChannel row) =>
        CanSwitchChannel(directory, row) && QueueChannel(ChannelOperation.Switch, row);

    public bool CanCreatePrivateChannel(WorldChannelDirectory directory) =>
        !ChannelPending && PrivateChannelCreationReady(directory);

    private bool PrivateChannelCreationReady(WorldChannelDirectory directory) =>
        CanChangeChannel(directory) && directory.OffersPrivateChannel && directory.PrivateChannel is null;

    public bool CreatePrivateChannel(WorldChannelDirectory directory) =>
        CanCreatePrivateChannel(directory) && QueueChannel(ChannelOperation.CreatePrivate);

    private bool QueueChannel(ChannelOperation operation, WorldChannel? row = null)
    {
        if (!ChannelBrowseReady || ChannelPending) return false;
        var command = new WorldCommand(CommandKind.Channel, row?.Id ?? -1, Generation: SceneRevision);
        if (!moves.Writer.TryWrite(command)) return false;
        channelAction.Begin(command, NowMilliseconds);
        channelOperation = operation;
        selectedChannel = row;
        channelDirectoryDismissed = false;
        ChannelStatus = operation switch
        {
            ChannelOperation.CreatePrivate => "Waiting for a private channel…",
            ChannelOperation.Switch => "Waiting for the server to switch channels…",
            _ => "Loading channels…",
        };
        if (operation != ChannelOperation.Browse) CancelMovementIntent();
        return true;
    }

    private byte[]? DispatchChannel(WorldCommand command, RechargedSession session)
    {
        if (command != channelAction.Command || channelAction.Sent) return null;
        bool allowed = channelOperation switch
        {
            ChannelOperation.Browse => true,
            ChannelOperation.Switch => Channels is {} directory && selectedChannel is {} row && ChannelSwitchReady(directory,row),
            ChannelOperation.CreatePrivate => Channels is {} directory && PrivateChannelCreationReady(directory),
            _ => false,
        };
        if (!ChannelBrowseReady || command.Generation != SceneRevision || !allowed)
        {
            EndChannelAction("Channel selection is no longer available.");
            return null;
        }
        channelAction.MarkSent(NowMilliseconds);
        return session.ChannelPacket(channelOperation,command.Value);
    }

    public void CloseChannels()
    {
        Channels = null;
        channelDirectoryDismissed = true;
        if (!channelAction.Sent) EndChannelAction(null);
    }

    private void ResetChannels()
    {
        Channels = null;
        channelDirectoryDismissed = false;
        EndChannelAction(null);
    }

    private void EndChannelAction(string? status)
    {
        channelAction.Clear();
        selectedChannel = null;
        channelOperation = ChannelOperation.Browse;
        ChannelStatus = status;
    }

    private bool ExpireChannels()
    {
        if (!channelAction.IsDue(NowMilliseconds)) return false;
        if (channelOperation != ChannelOperation.Browse)
        {
            Channels = null;
            EndChannelAction("The channel change was not confirmed. Open Channels again to check your current channel.");
        }
        else EndChannelAction(channelDirectoryDismissed ? null : "The server did not return the channel list.");
        return true;
    }

    private bool ReceiveChannels(ReadOnlySpan<byte> body)
    {
        if (!channelAction.Sent || channelAction.Command?.Generation != SceneRevision)
            return false;
        try
        {
            var directory = WorldChannelDirectory.Read(body, NowMilliseconds);
            if (!channelDirectoryDismissed) Channels = directory;
            EndChannelAction(null);
            return true;
        }
        catch (InvalidDataException)
        {
            if (channelOperation == ChannelOperation.Browse)
                EndChannelAction(channelDirectoryDismissed ? null : "Could not read the channel list.");
            return false;
        }
    }

    private bool ReceiveChannelRefusal(ReadOnlySpan<byte> body)
    {
        if (body.Length != 1 || !channelAction.Sent || channelAction.Command?.Generation != SceneRevision)
            return false;
        int reason;
        try { reason = EoWire.Number(body); }
        catch (InvalidDataException) { return false; }
        string message = reason switch
        {
            1 => "The channel is full.",
            2 => "You are already on this channel.",
            3 => "The channel is closing.",
            4 => "Channel swap too soon. Wait a minute and try again.",
            5 => "Channel switching is disabled on this map.",
            _ => "The server declined the channel change.",
        };
        Channels = null;
        EndChannelAction(message);
        return true;
    }

}
