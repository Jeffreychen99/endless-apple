using Endless.Apple.Protocol;

internal static class WorldChannelTests
{
    internal static async Task<int> RunAsync()
    {
        int checks = 0;
        void Check(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
            checks++;
        }

        byte[] body = [2, 2, 1, 254, 255,
            2, 254, 2, 3, 254, 2, 255,
            4, 254, 3, 255,
            8, 254, 2, 255];
        var cooldown = (byte[])body.Clone();
        cooldown[2] = 6;
        var decoded = WorldChannelDirectory.Read(cooldown, 1000);
        Check(decoded is { CurrentId: 1, SwitchAfter: 6000, OffersPrivateChannel: true, PrivateChannel: WorldChannel(7,WorldChannelKind.Private,1) },
            "channel header and additional entry");
        Check(decoded.Rows is [WorldChannel(1, WorldChannelKind.Public, 1),
            WorldChannel(2, WorldChannelKind.Public, 1), WorldChannel(3, WorldChannelKind.Private, 2)],
            "public and private lists maintain server order");
        bool rejected = false;
        try { WorldChannelDirectory.Read(body[..^2], 1000); }
        catch (InvalidDataException) { rejected = true; }
        Check(rejected, "truncated channel row is rejected");

        var world = new RechargedWorldState(42);
        using var peer = new SyntheticPeerStream();
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var session = new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],
            123, RechargedWireVersion.Current0459);
        void Send(byte[] message) => peer.Receive(EoWire.Frame(RechargedSession.Transform(message, world.Entered ? 20 : 6, true)));
        void Seed(byte action, byte family, byte[] data)
        {
            var raw = RechargedIdentifiers0459.Outgoing(action, family);
            Send([raw.Action, raw.Family, ..data]);
        }
        var actor = Enumerable.Repeat((byte)1, 52).ToArray();
        EoWire.Number(42, 2).CopyTo(actor, 0);
        EoWire.Number(100, 3).CopyTo(actor, 18);
        EoWire.Number(100, 3).CopyTo(actor, 21);
        Seed(13, 224, [.."Preview"u8.ToArray(), 255, ..actor, 255]);
        Seed(241, 226, [..EoWire.Number(20,2), ..EoWire.Number(70,2), ..EoWire.Number(1,2),
            1,1,1,1,1,1,1,1, ..EoWire.Number(100,4)]);
        Send([16,43,3]); // encoded channel mode 2, public
        Send([17, 7, .."Welcome to Recharged."u8.ToArray(), 255, .."Arena tonight."u8.ToArray()]);
        Seed(5, 30, [3,4,1,254,254,1,254,254,1,255]);

        int stage = 0, reads = 0, switches = 0, creates = 0, locations = 0;
        bool requestedLocation = false;
        peer.Written = frame =>
        {
            var packet = RechargedSession.Transform(frame.AsSpan(2), 9, false);
            if (packet[1] != 43) return;
            if (packet[0] == 31)
            {
                Check(packet.AsSpan(3).SequenceEqual(new byte[]{255}), "location request contains only FF");
                locations++;
                Send([31,43, 16,254, 2,254, 9,254, 10,254, 255, .."Preview"u8.ToArray(), 255]);
            }
            else if (packet[0] == 1)
            {
                Check(packet.AsSpan(3).SequenceEqual(EoWire.Number(1,1)), "directory request contains encoded one");
                reads++;
                Send([30, 43, ..(reads == 1 ? body : body[..^4])]);
            }
            else if (packet[0] == 16)
            {
                Check(packet.AsSpan(3).SequenceEqual(EoWire.Number(2,1)),
                    "switch request contains only the reviewed channel");
                switches++;
                Check(world.ChannelPending && world.Channels?.CurrentId == 1, "write does not predict the new channel");
                Send([2, 43, 2]); // encoded refusal 1, channel full
            }
            else
            {
                Check(packet[0] == 13 && packet.AsSpan(3).SequenceEqual(EoWire.Number(1,1)),
                    "only explicit private creation sends raw 13/43");
                creates++;
                Seed(3, 216, [1]);
            }
        };
        void Tick(RechargedWorldState state)
        {
            if (!state.Entered || stop.IsCancellationRequested) return;
            if (stage == 0 && !requestedLocation)
            {
                requestedLocation = true;
                Check(state.ChannelMode == WorldChannelMode.Public,"server channel type survives world entry");
                Check(WorldChat.DesktopLocalCommand("#CHAN") == "#chan" &&
                    state.RequestCharacterInquiry(CharacterInquiry.MapLocation), "original location alias is a local inquiry");
            }
            else if (stage == 0 && state.LastInquiry == CharacterInquiry.MapLocation)
            {
                Check(state.CharacterInquiryResult == "Channel 1\nCoordinates: 8, 9\n1. Preview",
                    "location result contains the server channel, coordinates and player list");
                Check(state.EntryNews?.Entries is ["Welcome to Recharged.", "Arena tonight."],
                    "entry news survives the world-entry key change");
                var news = state.EntryNews!;
                state.DismissEntryNews(news with {});
                Check(ReferenceEquals(state.EntryNews,news),"stale bulletin dismissal is ignored");
                state.DismissEntryNews(news);
                Check(state.EntryNews is null,"current bulletin dismisses locally");
                Check(state.OpenChannels() && !state.OpenChannels(), "one directory request per visit");
                stage = 1;
            }
            else if (stage == 1 && state.Channels is {} directory)
            {
                Check(reads == 1 && switches == 0, "directory does not switch channels");
                Check(!state.SwitchChannel(directory, directory.Rows[0]) &&
                    !state.SwitchChannel(directory, directory.Rows[2]) &&
                    !state.SwitchChannel(directory, directory.Rows[1] with {}), "reject current, locked and stale rows");
                Check(!state.CreatePrivateChannel(directory), "an existing private channel prevents duplicate creation");
                Check(state.SwitchChannel(directory, directory.Rows[1]) &&
                    !state.SwitchChannel(directory, directory.Rows[1]), "queue exactly one approved switch");
                stage = 2;
            }
            else if (stage == 2 && state.ChannelStatus == "The channel is full.")
            {
                Check(!state.ChannelPending && state.Channels is null && state.OpenChannels(),
                    "terminal refusal requires a new directory before retry");
                stage = 3;
            }
            else if (stage == 3 && state.Channels is {} privateOffer)
            {
                Check(privateOffer.PrivateChannel is null && state.CreatePrivateChannel(privateOffer) &&
                    !state.CreatePrivateChannel(privateOffer), "one explicitly reviewed private creation");
                stage = 4;
            }
            else if (stage == 4 && state.TransitionPending)
            {
                Check(!state.ChannelPending && state.Channels is null && !state.OpenChannels(),
                    "ordinary transition invalidates the channel visit");
                stage = 5;
                stop.Cancel();
            }
        }
        try
        {
            await world.RunAsync(peer, session, new RechargedWelcome(1,15,0,0,164) { SessionId = 42 },
                Tick, stop.Token, tick: Tick);
        }
        catch (OperationCanceledException) when (stage == 5) {}
        Check(stage == 5 && reads == 2 && switches == 1 && creates == 1 && locations == 1, "bounded directory and switch fixture completed");
        return checks;
    }
}
