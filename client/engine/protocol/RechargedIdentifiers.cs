namespace Endless.Apple.Protocol;

public enum RechargedWireVersion { Legacy0457, Current0458, Current0459 }

/// <summary>Verified 0.4.58 wire identifiers; shared domain handlers retain 0.4.57 IDs.
/// Only identifiers change here. Payloads remain subject to each handler's validation.
/// See client/docs/protocol/PROTOCOL-0458.md.</summary>
internal static class RechargedIdentifiers
{
    private static readonly Dictionary<byte,byte> Actions = new()
    {
        [1] = 1,
        [2] = 2,
        [3] = 3,
        [5] = 5,
        [7] = 7,
        [8] = 8,
        [9] = 9,
        [10] = 10,
        [12] = 11,
        [13] = 12,
        [14] = 13,
        [15] = 14,
        [16] = 15,
        [17] = 16,
        [20] = 17,
        [21] = 18,
        [22] = 19,
        [24] = 20,
        [25] = 22,
        [26] = 23,
        [27] = 24,
        [30] = 25,
        [31] = 26,
        [32] = 27,
        [33] = 28,
        [34] = 29,
        [35] = 30,
        [36] = 31,
        [37] = 32,
        [38] = 33,
        [40] = 34,
        [41] = 35,
        [42] = 36,
        [44] = 37,
        [45] = 38,
        [46] = 39,
        [50] = 42,
        [51] = 43,
        [53] = 45,
        [55] = 46,
        [56] = 47,
        [70] = 49,
        [80] = 50,
        [90] = 51,
        [100] = 53,
        [150] = 56,
        [160] = 57,
        [170] = 58,
        [180] = 59,
        [240] = 60,
        [241] = 61,
        [242] = 62,
        [243] = 63,
        [244] = 64,
        [245] = 65,
        [246] = 66,
        [247] = 67,
        [248] = 68,
        [249] = 69,
        [250] = 250
    };
    private static readonly Dictionary<byte,byte> Families = new()
    {
        [1] = 1,
        [2] = 2,
        [3] = 3,
        [4] = 4,
        [20] = 6,
        [30] = 7,
        [40] = 8,
        [50] = 9,
        [51] = 70,
        [52] = 73,
        [53] = 74,
        [54] = 75,
        [55] = 76,
        [56] = 77,
        [57] = 78,
        [58] = 79,
        [59] = 80,
        [60] = 10,
        [70] = 11,
        [80] = 12,
        [99] = 81,
        [100] = 13,
        [101] = 14,
        [102] = 15,
        [103] = 16,
        [104] = 17,
        [106] = 18,
        [110] = 19,
        [111] = 20,
        [112] = 21,
        [113] = 22,
        [140] = 23,
        [180] = 25,
        [200] = 26,
        [201] = 27,
        [202] = 28,
        [203] = 29,
        [204] = 30,
        [206] = 31,
        [210] = 32,
        [211] = 33,
        [213] = 35,
        [214] = 37,
        [215] = 38,
        [216] = 40,
        [217] = 41,
        [218] = 42,
        [219] = 43,
        [220] = 45,
        [221] = 46,
        [222] = 47,
        [223] = 48,
        [224] = 49,
        [225] = 50,
        [226] = 51,
        [227] = 52,
        [230] = 53,
        [231] = 54,
        [232] = 55,
        [233] = 56,
        [234] = 57,
        [235] = 58,
        [236] = 59,
        [237] = 60,
        [238] = 61,
        [239] = 62,
        [240] = 63,
        [241] = 64,
        [242] = 65,
        [243] = 66,
        [244] = 67,
        [245] = 68,
        [246] = 69
    };
    private static readonly Dictionary<byte,byte> IncomingActions = Actions.ToDictionary(p=>p.Value,p=>p.Key);
    private static readonly Dictionary<byte,byte> IncomingFamilies = Families.ToDictionary(p=>p.Value,p=>p.Key);
    public static (byte Action,byte Family) Outgoing(byte action,byte family)
    {
        // Current4fd330: raw55/80 has no older global action alias.
        if(action==251 && family==59)return(55,80);
        if(!Actions.TryGetValue(action,out var mappedAction) || !Families.TryGetValue(family,out var mappedFamily))
            throw new InvalidDataException("Unsupported outgoing protocol identifier.");
        return (mappedAction,mappedFamily);
    }
    public static void NormalizeIncoming(Span<byte> body)
    {
        if(body.Length<2)throw new InvalidDataException("Truncated packet identifiers.");
        // Life notices share a wire family with other services. Only these
        // two actions belong to the life handler. 0.4.59 first maps 16/57
        // and 23/57 to these 0.4.58 identifiers.
        if(body[1]==56 && body[0] is 18 or 26){body[0]=body[0]==18?(byte)21:(byte)31;body[1]=150;return;}
        // Verified incoming-only raw48/45 and raw41/45 have no older global action ID.
        if(body[0]==48 && body[1]==45){body[0]=WorldNpcEffectNotice.DomainAction;body[1]=220;return;}
        if(body[0]==41 && body[1]==45){body[0]=WorldNpcAttackMotion.DomainAction;body[1]=220;return;}
        // Unknown current messages must not collide with an older domain handler.
        if(!IncomingActions.TryGetValue(body[0],out var action) || !IncomingFamilies.TryGetValue(body[1],out var family))
        {body[0]=255;body[1]=255;return;}
        body[0]=action;body[1]=family;
    }
}
