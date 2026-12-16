namespace Endless.Apple.Protocol;

/// <summary>Explicit 0.4.58-wire to 0.4.59-wire adapter, verified against official builders and dispatch.</summary>
internal static class RechargedIdentifiers0459
{
    private static readonly Dictionary<byte,byte> actions=new()
    {
        [1]=1,
        [2]=2,
        [3]=3,
        [5]=4,
        [7]=5,
        [8]=6,
        [9]=7,
        [10]=8,
        [11]=9,
        [12]=10,
        [13]=11,
        [14]=12,
        [15]=13,
        [16]=14,
        [17]=15,
        [18]=16,
        [19]=17,
        [20]=18,
        [22]=19,
        [23]=20,
        [24]=21,
        [25]=22,
        [26]=23,
        [27]=24,
        [28]=25,
        [29]=26,
        [30]=27,
        [31]=28,
        [32]=29,
        [33]=30,
        [34]=31,
        [35]=32,
        [36]=33,
        [37]=34,
        [38]=35,
        [39]=36,
        [41]=37,
        [42]=39,
        [43]=40,
        [45]=42,
        [46]=43,
        [47]=44,
        [48]=45,
        [49]=46,
        [50]=47,
        [51]=48,
        [53]=49,
        [55]=50,
        [56]=51,
        [57]=54,
        [58]=52,
        [59]=53,
        [60]=55,
        [61]=231,
        [62]=232,
        [63]=233,
        [64]=234,
        [65]=235,
        [66]=236,
        [67]=237,
        [68]=238,
        [69]=239,
        [250]=250,
    };
    private static readonly Dictionary<byte,byte> families=new()
    {
        [42]=44, // Appearance refresh:old50ce56→new50ebb3; identical normalized instruction window.
        [1]=1,
        [2]=2,
        [3]=3,
        [4]=4,
        [6]=6,
        [7]=7,
        [8]=8,
        [9]=9,
        [10]=11,
        [11]=12,
        [12]=13,
        [13]=14,
        [14]=15,
        [15]=16,
        [16]=17,
        [17]=18,
        [18]=19,
        [19]=20,
        [20]=22,
        [21]=23,
        [22]=24,
        [23]=25,
        [25]=27,
        [26]=28,
        [27]=30,
        [28]=31,
        [29]=32,
        [30]=33,
        [31]=34,
        [32]=35,
        [33]=36,
        [35]=38,
        [36]=39,
        [37]=40,
        [38]=41,
        [40]=42,
        [41]=43,
        [43]=45,
        [45]=46,
        [46]=47,
        [47]=48,
        [48]=49,
        [49]=50,
        [50]=51,
        [51]=52,
        [52]=53,
        [53]=54,
        [54]=55,
        [55]=56,
        [56]=57,
        [57]=58,
        [58]=59,
        [59]=60,
        [60]=61,
        [61]=62,
        [62]=63,
        [63]=64,
        [64]=65,
        [65]=66,
        [66]=67,
        [67]=68,
        [68]=69,
        [69]=70,
        [70]=71,
        [73]=72,
        [74]=73,
        [75]=74,
        [76]=75,
        [77]=76,
        [78]=77,
        [79]=78,
        [80]=80,
        [81]=81,
    };
    private static readonly Dictionary<byte,byte> incomingActions=actions.ToDictionary(x=>x.Value,x=>x.Key);
    private static readonly Dictionary<byte,byte> incomingFamilies=families.ToDictionary(x=>x.Value,x=>x.Key);
    public static (byte Action,byte Family) Outgoing(byte action,byte family)
    {
        if(action==RechargedWorldState.LockerUpgradeAction && family==239)return(18,65);
        if(action==46 && family==206)return(46,34); // 4fd4f0, ghost walk
        var old=RechargedIdentifiers.Outgoing(action,family);
        if(!actions.TryGetValue(old.Action,out var a) || !families.TryGetValue(old.Family,out var f))
            throw new InvalidDataException("Unverified 0.4.59 outgoing identifier.");
        return(a,f);
    }
    public static void NormalizeIncoming(Span<byte> body)
    {
        if(body.Length<2)throw new InvalidDataException("Truncated packet identifiers.");
        if(body[1]==24 && body[0] is 21 or 17)
        {body[0]=body[0]==21?RechargedWorldState.PlayerHideAction:RechargedWorldState.PlayerRevealAction;body[1]=113;return;}
        if(body[0]==18 && body[1]==65){body[0]=RechargedWorldState.LockerUpgradeAction;body[1]=239;return;}
        if(body[0]==RechargedWorldState.ChatFilterPolicyAction && body[1]==RechargedWorldState.ChatFilterPolicyFamily)return;
        if(body[0]==20 && body[1]==34)
        {body[0]=RechargedWorldState.PlayerGhostModeAction;body[1]=RechargedWorldState.PlayerGhostModeFamily;return;}
        if(body[1]==39 && body[0] is 10 or 14 or 22)
        {
            body[0]=body[0] switch {10=>13,14=>17,_=>(byte)30};
            body[1]=RechargedWorldState.MapPortalFamily;return;
        }
        if(body[0]==231 && body[1]==77){body[0]=244;body[1]=57;return;} // quest directory and offer groups
        // Official5162b6..516651: raw7/46 and17/46 carry one seven-byte
        // NPC appearance without the batch terminator. They are not movement.
        if(body[1]==46 && body[0] is 7 or 17){body[0]=WorldNpc.SingleAppearanceAction;body[1]=220;return;}
        if(body[0]==8 && body[1]==46){body[0]=WorldNpc.HealthFeedbackAction;body[1]=220;return;}
        if(body[0]==52 && body[1]==46){body[0]=WorldNpcAlert.DomainAction;body[1]=220;return;}
        // Raw 52/78 has no shared global action alias.
        if(body[0]==52 && body[1]==78){body[0]=RechargedWorldState.MinigameActivityAction;body[1]=58;return;}
        if(body[0]==36 && body[1]==23){body[0]=30;body[1]=112;return;} // trigger also removes the trap
        if(!incomingActions.TryGetValue(body[0],out var a) || !incomingFamilies.TryGetValue(body[1],out var f))
        {body[0]=255;body[1]=255;return;}
        body[0]=a;body[1]=f;RechargedIdentifiers.NormalizeIncoming(body);
    }
}
