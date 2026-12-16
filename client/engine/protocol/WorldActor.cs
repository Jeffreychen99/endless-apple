using System.Text;

namespace Endless.Apple.Protocol;

public sealed record WorldActor(int Id, string Name, int X, int Y, int Direction,
    int Gender, int Skin, int HairStyle, int HairColor, int Hp, int MaxHp,
    IReadOnlyList<int> Equipment)
{
    public string? GuildTag {get;init;}
    public string? GuildName {get;init;}
    [System.Text.Json.Serialization.JsonIgnore]
    public string DisplayName=>string.IsNullOrEmpty(GuildTag)?Name:$"{Name} [{GuildTag}]";
    public bool Sitting {get;init;}
    public bool ChairSitting {get;init;}
    public WorldFishing? Fishing {get;init;}
    public bool Mounted {get;init;}
    [System.Text.Json.Serialization.JsonIgnore]
    internal int FootprintSteps {get;init;}
    public bool Downed {get;init;}
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Invisible {get;init;}
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Faded {get;init;}
    [System.Text.Json.Serialization.JsonIgnore]
    public bool VisibilityChanging {get;init;}
    [System.Text.Json.Serialization.JsonIgnore]
    public long PositionRevision {get;init;}
    public bool VisibleTo(int? viewerId,int viewerRank)=>!Invisible || Id==viewerId || viewerRank>3;
    public bool Dead=>Downed || MaxHp>0 && Hp<=0 || HealthPercent==0;
    public long? DeathStartedMilliseconds {get;init;}
    [System.Text.Json.Serialization.JsonIgnore]
    public long? RecoveryStartedMilliseconds {get;init;}
    public WorldEmote? Emote {get;init;}
    [System.Text.Json.Serialization.JsonIgnore]
    public WorldSpeech? Speech {get;init;}
    public long? AttackStartedMilliseconds { get; init; }
    public int BeamStyle {get;init;}
    public long? CastStartedMilliseconds { get; init; }
    public WorldDashPresentation? DashPresentation {get;init;}
    public IReadOnlyList<CombatHit> Hits { get; init; } = [];
    public int? HealthPercent { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public long? HealthBarUntilMilliseconds {get;init;}
    public int? Stamina { get; init; }
    public int? MaxStamina { get; init; }
    public int? Tp { get; init; }
    public int? MaxTp { get; init; }
    public static IReadOnlyList<WorldActor> ParseAppearance(ReadOnlySpan<byte> packet)
    {
        if (packet.Length < 2 || packet[0] != 13 || packet[1] != 224)
            throw new InvalidDataException("Unexpected character appearance packet.");
        var result = new List<WorldActor>();
        var rest = packet[2..];
        while (!rest.IsEmpty)
        {
            var end = rest.IndexOf((byte)255);
            if (end is < 1 or > 32) throw new InvalidDataException("Invalid world character name field.");
            var name = Encoding.Latin1.GetString(rest[..end]);
            foreach(var character in name)
                if(char.IsControl(character))throw new InvalidDataException("Invalid world character name.");
            rest = rest[(end+1)..];
            end = rest.IndexOf((byte)255);
            if (end != 52) throw new InvalidDataException("Unsupported world character appearance layout.");
            var data=rest[..end];
            var equipment=new int[9];
            for(var i=0;i<equipment.Length;i++)equipment[i]=Number(data,34+i*2,2);
            // Current508fbc..50907b/5b1dce: floor bit8, chair bit16.
            // Current50ad60..50af1f: bit32 is the independent Fishing flag.
            // The second flag byte's high nibble is downed mode (50ae48/5b64b4).
            var posture=Number(data,10);
            var beamAndLife=Number(data,11);
            var genderAndSkin=Number(data,15);
            result.Add(new(Number(data,0,2),name,Number(data,2),Number(data,3),posture&7,
                genderAndSkin/124,genderAndSkin%124,Number(data,16),Number(data,17),Number(data,18,3),Number(data,21,3),equipment)
            {
                BeamStyle=beamAndLife&15,Downed=beamAndLife/16==1,Invisible=(posture&64)!=0,
                Fishing=(posture&32)!=0?new WorldFishing(0,0):null,Mounted=Number(data,33)>0,
                Tp=Number(data,24,3),MaxTp=Number(data,27,3),Sitting=(posture&24)!=0,ChairSitting=(posture&16)!=0
            });
            rest = rest[(end+1)..];
            if (result.Count > 1024) throw new InvalidDataException("Too many world characters.");
        }
        return result;

        static int Number(ReadOnlySpan<byte> data,int offset,int count=1)=>EoWire.Number(data.Slice(offset,count));
    }
}

