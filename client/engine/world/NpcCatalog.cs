using Endless.Apple.Protocol;

namespace Endless.Apple.World;

public sealed class NpcCatalog
{
    private bool frozen;
    internal NpcCatalog Freeze(){frozen=true;return this;}
    private sealed record Definition(int Graphic,int Portrait,string Name,int Type,int SceneReference,int IdleStyle,bool SleepingPose,bool? Weakness,int BossType,int WalkSound,int DeathSound,int AttackSound,int RemovalSound,int AlertSound,int IdleSound,int VisibilityMode,int CollisionMode,NpcReferenceStats? Stats,int TrackStyle);
    public int TrackStyle(int id)=>id>0 && id<=Count?definitions[id-1].TrackStyle:0;
    private readonly List<Definition> definitions=[];
    public NpcReferenceStats? ReferenceStats(int id)=>id>0 && id<=Count?definitions[id-1].Stats:null;
    public int? SceneDefinition(int reference) { var index=definitions.FindIndex(d=>d.Type==15 && d.SceneReference==reference);return index<0?null:index+1; }
    public int WalkSound(int id)=>id>0 && id<=Count?definitions[id-1].WalkSound:0;
    public int DeathSound(int id)=>id>0 && id<=Count?definitions[id-1].DeathSound:0;
    public int AttackSound(int id)=>id>0 && id<=Count?definitions[id-1].AttackSound:0;
    public int RemovalSound(int id)=>id>0 && id<=Count?definitions[id-1].RemovalSound:0;
    public int AlertSound(int id)=>id>0 && id<=Count?definitions[id-1].AlertSound:0;
    public int IdleSound(int id)=>id>0 && id<=Count?definitions[id-1].IdleSound:0;
    public int VisibilityMode(int id)=>id>0 && id<=Count?definitions[id-1].VisibilityMode:0;
    public int BossType(int id)=>id>0 && id<=Count?definitions[id-1].BossType:0;
    public int? CollisionMode(int id)=>Type(id) is >=0?definitions[id-1].CollisionMode:null;
    public int Count => definitions.Count;
    public int Graphic(int id) => id > 0 && id <= Count ? definitions[id-1].Graphic : 0;
    public int Portrait(int id)=>id>0 && id<=Count?definitions[id-1].Portrait:0;
    public string? Name(int id) => id > 0 && id <= Count ? definitions[id-1].Name : null;
    public int? Type(int id) => id>0 && id<=Count ? definitions[id-1].Type : null;
    // Current67e390 stores numeric35 at+36;67e4ac..67e4f2 splits
    // numeric49, whose low remainder supplies the optional sleeping pose.
    public int IdleStyle(int id)=>id>0 && id<=Count?definitions[id-1].IdleStyle:0;
    public bool HasSleepingPose(int id)=>id>0 && id<=Count && definitions[id-1].SleepingPose;
    // Current67e5ed/67e5f7 reads numeric78 into+72; Discover tests only >0.
    public bool? HasDiscoveredWeakness(int id)=>id>0 && id<=Count?definitions[id-1].Weakness:null;
    // Only current type15 sends the quest-talk packet.
    public bool CanTalk(int id) => Type(id)==15;
    // Current ENF service reference; use only as a linked quest identity for
    // type15. This is not evidence that the quest is available to the player.
    public int? LinkedQuest(int id)=>Type(id)==15 && definitions[id-1].SceneReference>0?definitions[id-1].SceneReference:null;
    public bool CanTeachSkill(int id)=>Type(id)==14;
    public bool IsCollectibleNpc(int id)=>Type(id) is 16 or 22;
    public NpcDeskKind? DeskKind(int id)=>Type(id) switch {23=>NpcDeskKind.ShadowMaster,18=>NpcDeskKind.Charger,_=>null};
    public bool IsWeddingPriest(int id)=>Type(id)==12;
    public bool IsMarriageLawyer(int id)=>Type(id)==13;
    public bool IsInnkeeper(int id)=>Type(id)==7;
    public bool CanCutHair(int id)=>Type(id)==10;
    public bool CanVisitGuildMaster(int id)=>Type(id)==11;
    public bool CanBank(int id)=>Type(id)==9;
    public bool CanTransport(int id) => Type(id)==20;
    public bool CanShop(int id) => Type(id) is 5 or 6;
    public bool IsCreature(int id) => Type(id) is 1 or 2;
    public static NpcCatalog Load(string root)
    {
        var result = new NpcCatalog();
        foreach (var path in Directory.GetFiles(Path.Combine(root,"data","pub"),"dat_npcs*.epf").Order(StringComparer.Ordinal))
            result.Append(File.ReadAllBytes(path));
        if (result.Count == 0) throw new InvalidDataException("NPC tables are missing.");
        return result;
    }
    public void Append(ReadOnlySpan<byte> data)
    {
        if(frozen)throw new InvalidOperationException("Shared asset catalogs are immutable.");
        var records=CurrentPubFormat.Records(data,"ENF"u8,CurrentPubFormat.GameplayRevision(data));
        // 0.4.58 expands ordinary records by four bytes without changing the EPF
        // format marker. Require a complete valid parse; never append a partial table.
        List<Definition> parsed;
        try { parsed = ParseRecords(records,85,11); }
        catch (InvalidDataException)
        {
            try { parsed = ParseRecords(records,89,13); }
            catch (InvalidDataException) { parsed = ParseRecords(records,90,13); }
        }
        if (Count+parsed.Count > 64008) throw new InvalidDataException("Too many NPC definitions.");
        definitions.AddRange(parsed);
    }
    private static List<Definition> ParseRecords(ReadOnlySpan<byte> data,int recordSize,int typeOffset)
    {
        var parsed = new List<Definition>();
        var reader=new EoSpanReader(data);
        Span<byte> normalized = stackalloc byte[89];
        while (reader.Remaining>0)
        {
            var length=reader.ReadNumber(1);
            if (length is < 1 or > 50 || length>reader.Remaining) throw new InvalidDataException("Truncated NPC name.");
            var name = reader.ReadLatin1(length);
            var reserved = name == "r";
            var size = reserved ? 3 : recordSize;
            scoped ReadOnlySpan<byte> record=reader.ReadBytes(size);
            // 0.4.61 inserts one byte at offset 34 in ordinary records.
            var trackStyle=size==90?EoWire.Number(record.Slice(34,1)):0;
            if(size==90)
            {
                record[..34].CopyTo(normalized);
                record[35..].CopyTo(normalized[34..]);
                record=normalized;
            }
            // Current67e0f0..67e10b: flags byte, then graphic short.
            parsed.Add(new(reserved ? 0 : EoWire.Number(record.Slice(1,2)),reserved?0:EoWire.Number(record.Slice(3,2)),reserved ? "" : name,reserved ? -1 : EoWire.Number(record.Slice(typeOffset,1)),reserved ? 0 : EoWire.Number(record.Slice(typeOffset+1,2)),
                !reserved && record.Length==89?EoWire.Number(record.Slice(35,1)):0,
                !reserved && record.Length==89 && EoWire.Number(record.Slice(49,1))%5>0,
                !reserved && record.Length==89?EoWire.Number(record.Slice(78,1))>0:null,
                !reserved && record.Length==89?EoWire.Number(record.Slice(12,1)):0,
                !reserved && record.Length==89?EoWire.Number(record.Slice(20,1)):0,
                !reserved && record.Length==89?EoWire.Number(record.Slice(22,1)):0,
                !reserved && record.Length==89?EoWire.Number(record.Slice(21,1)):0,
                // 0459 68352a–683550 store removal, alert and idle sound bytes.
                !reserved && record.Length==89?EoWire.Number(record.Slice(17,1)):0,
                !reserved && record.Length==89?EoWire.Number(record.Slice(18,1)):0,
                !reserved && record.Length==89?EoWire.Number(record.Slice(19,1)):0,
                // 0459 683715 stores ENF byte46 in the visibility and speech mode slot.
                !reserved && record.Length==89?EoWire.Number(record.Slice(46,1)):0,
                // 0459 683610..68363a: decoded numeric33, upper three bits.
                !reserved && record.Length==89?EoWire.Number(record.Slice(33,1))>>5:0,
                !reserved && record.Length==89?NpcReferenceStats.Read(record):null,trackStyle));
            if (parsed.Count > 64008) throw new InvalidDataException("Too many NPC definitions.");
        }
        return parsed;
    }
}
