using Endless.Apple.Protocol;
namespace Endless.Apple.World;

public sealed record SkillAppearance(string Name,string Description,string Chant,int Icon)
{
    public int ClassId {get;init;}
    public bool ShowInClassWindow {get;init;}
    public int Range {get;init;}
    public int Cooldown {get;init;}
    public int Category {get;init;}
    public int Preparation {get;init;}
    public CombatSlotGroup? CombatGroup {get;init;}
    public int TrapStyle {get;init;}
    public int EffectKind {get;init;}
    public SkillStatusDefinition? Status {get;init;}
    public int TargetQualifier {get;init;}
    public int TpCost {get;init;}
    public int StaminaCost {get;init;}
    public WorldSkillUse? Use=>Activation is {} route?route with {TpCost=TpCost,StaminaCost=StaminaCost,RequiresFrontTrap=EffectKind==23}:null;
    private WorldSkillUse? Activation=>EffectKind==18 && Preparation==0?new(WorldSkillUseMode.Fishing,0):EffectKind==17 && Preparation==0?new(WorldSkillUseMode.Instrument,0):EffectKind==15 ? (Category==9 && Preparation==0 && Range is >=1 and <=10 && Cooldown>0 ? new(WorldSkillUseMode.Dash,0){DashDistance=Range,CooldownMilliseconds=Cooldown*100}:null) :Category==1 && Preparation==0 && (EffectKind==4 && TargetQualifier is 0 or 4 || EffectKind==0 && TargetQualifier is 15 or 17)?new(WorldSkillUseMode.PlayerSupport,0)
        :Category==1 && EffectKind==19 && TargetQualifier==0 && Preparation==0?new(WorldSkillUseMode.NpcInspect,0)
        :Category==1 && EffectKind is >=0 and <=252 && EffectKind!=19 && TargetQualifier is >=0 and <=252 && Preparation is >=0 and <=32767?new(WorldSkillUseMode.ActorDamage,Preparation*100){RequiresPlayerCombatMap=TargetQualifier==1}
        :Preparation is >=0 and <=32767 && Category is >=2 and <=9
        ? new(Category==9?WorldSkillUseMode.Self:Category==7?WorldSkillUseMode.Party:Category==8?WorldSkillUseMode.Special:Category==6?WorldSkillUseMode.Coordinate:WorldSkillUseMode.Area,Preparation*100):null;
    public bool InstantSelfUse=>Category==9 && Preparation==0;
    public int? SelfUsePreparationMilliseconds=>Category==9 && Preparation is >=0 and <=32767?Preparation*100:null;
}
public sealed class SkillCatalog
{
    private bool frozen;
    internal SkillCatalog Freeze(){frozen=true;return this;}
    private readonly List<SkillAppearance> entries=[];
    public int Count=>entries.Count;
    public SkillAppearance? Find(int id)=>id>0 && id<=entries.Count?entries[id-1]:null;
    public static SkillCatalog Load(string root)
    {
        var result=new SkillCatalog();
        foreach(var path in Directory.GetFiles(Path.Combine(root,"data","pub"),"dat_skills*.epf").Order(StringComparer.Ordinal))result.Append(File.ReadAllBytes(path));
        if(result.Count==0)throw new InvalidDataException("Skill tables are missing.");
        return result;
    }
    public void Append(ReadOnlySpan<byte> data)
    {
        if(frozen)throw new InvalidOperationException("Shared asset catalogs are immutable.");
        // Current ESF: three one-byte string lengths, three strings, 119 numeric bytes.
        // MonoGame's classic two-string/60-byte format cannot parse these tables.
        var records=CurrentPubFormat.Records(data,"ESF"u8,CurrentPubFormat.GameplayRevision(data));
        var parsed=new List<SkillAppearance>();var reader=new EoSpanReader(records);
        while(reader.Remaining>0)
        {
            var n=reader.ReadNumber(1);var d=reader.ReadNumber(1);var c=reader.ReadNumber(1);
            var name=reader.ReadLatin1(n);var description=reader.ReadLatin1(d);var chant=reader.ReadLatin1(c);
            var record=reader.ReadBytes(119);
            var icon=EoWire.Number(record[..2]);
            // Current6b907f stores ESF29/2 at+34;6b92b4 category at+28.
            // Self path6be4eb requires category9; nonzero+34 prepares first.
            var preparation=EoWire.Number(record.Slice(29,2));
            var category=EoWire.Number(record.Slice(86,1));
            //6b900a/6b901e store signed TP/SP costs at+3a/+3c.
            var tpCost=Math.Max(0,(int)(short)EoWire.Number(record.Slice(20,2)));
            var spCost=Math.Max(0,(int)(short)EoWire.Number(record.Slice(22,2)));
            // Current6b9091 ->+3e;6b9111 ->+4e. The verified ordinary
            // player support subset has kind4/qualifier0 or4, or kind0/qualifier15 or17, without preparation.
            var effectKind=EoWire.Number(record.Slice(31,1));var qualifier=EoWire.Number(record.Slice(45,1));
            SkillStatusDefinition? status=qualifier!=0 || EoWire.Number(record.Slice(69,1))!=0
                ?new(EoWire.Number(record.Slice(68,1)),(short)EoWire.Number(record.Slice(62,2))*100):null;
            parsed.Add(new(name=="r"?"Unknown skill":name,description,chant,icon){ClassId=EoWire.Number(record.Slice(14,2)),ShowInClassWindow=EoWire.Number(record.Slice(18,1))>0,Status=status,Range=EoWire.Number(record.Slice(24,2)),Cooldown=EoWire.Number(record.Slice(27,2)),CombatGroup=EoWire.Number(record.Slice(84,1)) switch{1=>CombatSlotGroup.Passive,2=>CombatSlotGroup.Attack,_=>null},TrapStyle=EoWire.Number(record.Slice(32,1)),Category=category,Preparation=preparation,EffectKind=effectKind,TargetQualifier=qualifier,TpCost=tpCost,StaminaCost=spCost});
            if(entries.Count+parsed.Count>64008)throw new InvalidDataException("Too many skills.");
        }
        entries.AddRange(parsed);
    }
}
