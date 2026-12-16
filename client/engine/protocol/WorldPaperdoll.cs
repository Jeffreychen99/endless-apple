using System.Text;
namespace Endless.Apple.Protocol;

public sealed record PaperdollCombatStats(int Hp,int MaxHp,int Tp,int MaxTp,int MinDamage,int MaxDamage,
    int Accuracy,int Evade,int Armor,int Critical);

public readonly record struct PaperdollBadge(int Column,int Row);

public sealed record WorldPaperdoll(int PlayerId,int ClassId,int Gender,int Level,
    string Name,string Home,string Partner,string Title,string Guild,string Rank,string Job,
    WorldEquipment Equipment)
{
    public IReadOnlyList<PaperdollBadge> Badges {get;init;}=[];
    public WorldGuildBanner? GuildBanner {get;init;}
    public PaperdollCombatStats? CombatStats {get;init;}
    public static WorldPaperdoll Parse(ReadOnlySpan<byte> packet)
    {
        // Official 0x59c2f8: eight FF-terminated segments, then a fixed record.
        if(packet.Length<2 || packet[0]!=2 || packet[1]!=227)
            throw new InvalidDataException("Invalid paperdoll reply.");
        var body=packet[2..];var segments=new byte[8][];
        for(var i=0;i<segments.Length;i++)
        {
            var end=body.IndexOf((byte)255);
            if(end<0 || end>128)throw new InvalidDataException("Invalid paperdoll text segment.");
            segments[i]=body[..end].ToArray();body=body[(end+1)..];
        }
        // 70 fixed bytes, 15 ordinary + 8 cosmetic descriptors, and one flag.
        if(body.Length!=301)throw new InvalidDataException("Unsupported paperdoll record.");
        var id=EoWire.Number(body[..2]);var gender=EoWire.Number(body.Slice(3,1));
        if(id==0 || gender>1)throw new InvalidDataException("Invalid paperdoll identity.");
        string Text(int index,int prefix=0)
        {
            var bytes=segments[index].AsSpan();
            if(prefix>bytes.Length)throw new InvalidDataException("Truncated paperdoll metadata.");
            bytes=bytes[prefix..];
            foreach(var b in bytes)if(b<32 || b==127)throw new InvalidDataException("Invalid paperdoll text.");
            return Encoding.Latin1.GetString(bytes);
        }
        // Guild segment carries three encoded emblem fields before its text.
        if(segments[4].Length is 1 or 2)throw new InvalidDataException("Truncated guild metadata.");
        if(segments[7].Length%2!=0)throw new InvalidDataException("Truncated profile attributes.");
        var badgeBytes=segments[7].AsSpan();
        var badges=new PaperdollBadge[badgeBytes.Length/2];
        for(var i=0;i<badges.Length;i++)
            badges[i]=new(EoWire.Number(badgeBytes.Slice(2*i,1)),EoWire.Number(badgeBytes.Slice(2*i+1,1)));
        var guildPrefix=segments[4].Length>=3?3:0;
        WorldGuildBanner? banner=null;
        if(guildPrefix>0)
        {
            var values=segments[4].AsSpan();
            var candidate=new WorldGuildBanner(EoWire.Number(values[..1]),EoWire.Number(values.Slice(1,1)),EoWire.Number(values.Slice(2,1)));
            if(candidate.Valid && values.Length>guildPrefix)banner=candidate;
        }
        var equipmentPacket=new byte[233];equipmentPacket[0]=241;equipmentPacket[1]=227;equipmentPacket[2]=1;
        body.Slice(70,230).CopyTo(equipmentPacket.AsSpan(3));
        return new(id,EoWire.Number(body.Slice(2,1)),gender,EoWire.Number(body.Slice(4,2)),
            Text(0),Text(1),Text(2),Text(3),Text(4,guildPrefix),Text(5),Text(6),WorldEquipment.Parse(equipmentPacket))
        {
            // 0.4.59: 5a370c..5a3a5a reads nine triples and a char.
            // 5a407b..5a422f populates the seven successive rows of gfx002/90.
            Badges=badges.Length==0?Array.Empty<PaperdollBadge>():Array.AsReadOnly(badges),
            GuildBanner=banner,
            CombatStats=new(EoWire.Number(body.Slice(40,3)),EoWire.Number(body.Slice(43,3)),
                EoWire.Number(body.Slice(46,3)),EoWire.Number(body.Slice(49,3)),
                EoWire.Number(body.Slice(52,3)),EoWire.Number(body.Slice(55,3)),
                EoWire.Number(body.Slice(58,3)),EoWire.Number(body.Slice(61,3)),
                EoWire.Number(body.Slice(64,3)),EoWire.Number(body.Slice(67,1)))
        };
    }
}
