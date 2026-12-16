using System.Text;
using Endless.Apple.Protocol;

namespace Endless.Apple.World;

public sealed record QuestRewardItem(int ItemId,int Amount);
public sealed record QuestEligibility(int QuestId,int Kind,int Prerequisite,int StartNpc,int EndNpc,int MinimumLevel,int MaximumLevel)
{
    public int OfferGroup {get;init;}
}
public sealed record QuestRewards(int Experience,int AdditionalExperience,IReadOnlyList<QuestRewardItem> PossibleItems,IReadOnlyList<QuestRewardItem> ChanceItems)
{
    public string Describe(Func<int,string?> itemName)
    {
        var lines=new List<string> {$"{Experience:N0} EXP"};
        if(AdditionalExperience>0)lines.Add($"Additional EXP: {AdditionalExperience:N0}");
        void Items(string label,IReadOnlyList<QuestRewardItem> items)
        {
            if(items.Count==0)return;
            lines.Add(label+": "+string.Join(", ",items.Select(i=>(i.Amount>0?$"{i.Amount:N0}× ":"")+(itemName(i.ItemId) ?? $"Item {i.ItemId}"))));
        }
        Items("Possible",PossibleItems);Items("Chance",ChanceItems);
        return string.Join("\n",lines);
    }
}

/// <summary>Names and potential rewards keyed by explicit IDs in the current official EQF table.</summary>
public sealed class QuestCatalog
{
    private bool frozen;
    internal QuestCatalog Freeze(){frozen=true;return this;}
    private readonly Dictionary<int,string> names=[];
    private readonly Dictionary<int,QuestRewards> rewards=[];
    private readonly Dictionary<int,int> repeatLimits=[];
    private readonly Dictionary<int,QuestEligibility> eligibility=[];
    public IEnumerable<QuestEligibility> Eligibility=>eligibility.Values;
    public QuestEligibility? Rule(int id)=>eligibility.GetValueOrDefault(id);
    public int? RepeatLimit(int id)=>repeatLimits.TryGetValue(id,out var limit)?limit:null;
    public QuestRewards? Rewards(int id)=>rewards.GetValueOrDefault(id);
    public int Count => names.Count;
    public string? Find(int id) => names.GetValueOrDefault(id);
    public static QuestCatalog Load(string root)
    {
        var catalog=new QuestCatalog();
        foreach(var path in Directory.GetFiles(Path.Combine(root,"data","pub"),"dat_quest*.epf").Order(StringComparer.Ordinal))
            catalog.Append(File.ReadAllBytes(path));
        return catalog;
    }
    public void Append(ReadOnlySpan<byte> data)
    {
        if(frozen)throw new InvalidOperationException("Shared asset catalogs are immutable.");
        // Official 0x7041b7..0x704a95; 0x70639c looks up the explicit ID,
        // not the sequential record position. Decode reward metadata; skip state links structurally.
        var records=CurrentPubFormat.Records(data,"EQF"u8,56);
        var reader=new EoSpanReader(records);var parsed=new Dictionary<int,string>();
        var parsedRewards=new Dictionary<int,QuestRewards>();
        var parsedLimits=new Dictionary<int,int>();
        var parsedEligibility=new Dictionary<int,QuestEligibility>();
        while(reader.Remaining>0)
        {
            var length=reader.ReadNumber(1);
            if(length is <1 or >30)throw new InvalidDataException("Invalid quest title length.");
            var name=Encoding.Latin1.GetString(reader.ReadBytes(length));
            if(name.Any(char.IsControl))throw new InvalidDataException("Invalid quest title.");
            var id=reader.ReadNumber(2);
            var metadata=reader.ReadBytes(24);
            parsedEligibility[id]=new(id,EoWire.Number(metadata[..1]),EoWire.Number(metadata.Slice(3,2)),
                EoWire.Number(metadata.Slice(5,2)),EoWire.Number(metadata.Slice(7,2)),EoWire.Number(metadata.Slice(11,2)),EoWire.Number(metadata.Slice(13,2)))
                {OfferGroup=EoWire.Number(metadata.Slice(15,1))/16};
            // Current7078e0 /70793b..707954: low nibble of the packed char
            // immediately before EXP becomes+34; limit messages590c8e display it.
            parsedLimits[id]=EoWire.Number(metadata.Slice(15,1))%16;
            // Official tooltip 0x6d6725/0x6d67be: EXP and additional EXP,
            // not gold. Currency is an item in the possible/chance lists.
            var experience=EoWire.Number(metadata.Slice(16,4));
            var additional=EoWire.Number(metadata.Slice(20,4));
            var lists=new List<QuestRewardItem>[2];
            for(var list=0;list<2;list++)
            {
                lists[list]=[];
                var count=reader.ReadNumber(1);
                for(var item=0;item<count;item++)
                {
                    var itemId=reader.ReadNumber(2);var amount=reader.ReadNumber(4);
                    if(itemId<=0)throw new InvalidDataException("Invalid quest reward item.");
                    // Desktop merges repeated entries, including repeated currency.
                    var index=lists[list].FindIndex(i=>i.ItemId==itemId);
                    if(index<0)lists[list].Add(new(itemId,amount));
                    else
                    {
                        var total=(long)lists[list][index].Amount+amount;
                        if(total>int.MaxValue)throw new InvalidDataException("Quest reward quantity too large.");
                        lists[list][index]=new(itemId,(int)total);
                    }
                }
            }
            parsedRewards[id]=new(experience,additional,lists[0].AsReadOnly(),lists[1].AsReadOnly());
            var states=reader.ReadNumber(2);
            for(var state=0;state<states;state++)
            {
                reader.ReadNumber(2);
                var links=reader.ReadNumber(1);
                reader.ReadBytes(links*3); // type char + target short
            }
            if(id<=0 || names.ContainsKey(id) || !parsed.TryAdd(id,name) || names.Count+parsed.Count>64008)
                throw new InvalidDataException("Invalid or duplicate quest ID.");
        }
        foreach(var entry in parsed)names.Add(entry.Key,entry.Value);
        foreach(var entry in parsedRewards)rewards.Add(entry.Key,entry.Value);
        foreach(var entry in parsedLimits)repeatLimits.Add(entry.Key,entry.Value);
        foreach(var entry in parsedEligibility)eligibility.Add(entry.Key,entry.Value);
    }
}
