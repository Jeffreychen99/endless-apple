using System.Security.Cryptography;

namespace Endless.Apple.Protocol;

public sealed partial class RechargedSession
{

    // Caller owns and clears the character buffers. No credentials enter diagnostics.
    public byte[] Login(ReadOnlySpan<char> username, ReadOnlySpan<char> password)
    {
        var account = RechargedCredentials.Encode(username, 123);
        byte[]? secret = null;
        byte[]? payload = null;
        try
        {
            secret = RechargedCredentials.Encode(password, credentialParameter);
            payload = [.. account, 255, .. secret, 255];
            return Packet(35, 2, payload);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(account);
            if (secret != null) CryptographicOperations.ZeroMemory(secret);
            if (payload != null) CryptographicOperations.ZeroMemory(payload);
        }
    }

    // Official 0x4fb8fc: character ID (int), modifier (char), action 35/family 30.
    // The request uses the old key; all subsequent sends use the incremented key.
    public byte[] SelectCharacter(int characterId, int modifier)
    {
        if (characterId <= 0) throw new ArgumentOutOfRangeException(nameof(characterId));
        if (modifier is < 2 or > 199) throw new ArgumentOutOfRangeException(nameof(modifier));
        var packet = Packet(35, 30, [.. EoWire.Number(characterId, 4), .. EoWire.Number(modifier, 1)]);
        outgoing += modifier;
        return packet;
    }

    // Official0458 0x505680..0x50575d: domain action12/family30 (raw11/7), welcome session (three), character (int).
    public byte[] EnterWorld(RechargedWelcome welcome)
    {
        if (welcome.SessionId <= 0 || welcome.CharacterId <= 0) throw new InvalidDataException("Invalid world entry session.");
        return Packet(12,30,[..EoWire.Number(welcome.SessionId,3),..EoWire.Number(welcome.CharacterId,4)]);
    }

    // Official 0.4.58 0x504c50: map type, welcome session, map ID.
    public byte[] RequestLoginMap(RechargedWelcome welcome) =>
        Packet(22,30,[..EoWire.Number(1,1),..EoWire.Number(welcome.SessionId,2),..EoWire.Number(welcome.MapId,2)]);

    // Official 0.4.58 0x41909b..0x419156.
    public byte[] RequestTransitionMap(RechargedMapTransition transition) =>
        Packet(20,216,[..EoWire.Number(transition.MapId,2),..EoWire.Number(transition.SessionId,2)]);

    // Official 0x591c1d..0x591eaf and 0x4f59d0. Apply only after decoding the completion packet.
    public void CompleteWorldEntry(ReadOnlySpan<byte> body)
    {
        if (body.Length != 12 || body[0] != 5 || body[1] != 30 || body[11] != 255)
            throw new InvalidDataException("Unexpected world-entry completion.");
        var first = EoWire.Number(body.Slice(2,1));
        var second = EoWire.Number(body.Slice(3,1));
        _ = EoWire.Number(body.Slice(4,3));
        _ = EoWire.Number(body.Slice(7,3));
        _ = EoWire.Number(body.Slice(10,1));
        incoming += ((first+second)&255) + outgoing%13;
    }

    // Official normal-floor walk builder 0x4fc180, called by 0x4e5b27.
    // Official0458 0x505788..0x505919: raw60/7 after world completion.
    public byte[] ConfirmWorld()
    {
        var version = ServerProfile.Official with {Patch=wireVersion==RechargedWireVersion.Legacy0457?57:58};
        return Packet(240,30,[..EoWire.Number(version.Major,1),..EoWire.Number(version.Minor,1),
            ..EoWire.Number(version.Patch,1),1,1]);
    }

    public byte[] AcceptMapTransition(RechargedMapTransition transition)
    {
        if (transition.Kind == 0) return Packet(5,216,EoWire.Number(0,1));
        if (transition.Kind != 2 || transition.MapId <= 0)
            throw new ArgumentException("Unsupported transition.", nameof(transition));
        // Official 0x470739..0x47082b; only send after validating the map cache.
        return Packet(3,216,[..EoWire.Number(transition.MapId,2),..EoWire.Number(transition.SessionId,2)]);
    }

    // Official 0x50ce20..0x50d146: mode char 1, missing player shorts,
    // FF separator, missing NPC shorts. There is no trailing separator.
    public byte[] RequestAppearances(IReadOnlyList<int> players, IReadOnlyList<int> npcs)
    {
        if (players.Count > 1024 || npcs.Count > 1024 || players.Count + npcs.Count == 0)
            throw new ArgumentException("Invalid appearance request size.");
        var payload = new List<byte> { 2 };
        foreach (var id in players) payload.AddRange(EoWire.Number(id,2));
        payload.Add(255);
        foreach (var id in npcs) payload.AddRange(EoWire.Number(id,2));
        return Packet(1,218,payload.ToArray());
    }

}
