using Endless.Apple.Protocol;

namespace Endless.Apple.World;

/// <summary>Read-only current EIF base bonuses, formatted once when the catalog loads.</summary>
internal static class ItemStatistics
{
    internal static string Describe(ReadOnlySpan<byte> record)
    {
        var values=new List<string>();
        var low=EoWire.Number(record.Slice(24,2));var high=EoWire.Number(record.Slice(26,2));
        if(low!=0 || high!=0)values.Add($"Damage {low}–{high}");
        foreach(var (label,offset) in new[]{("HP",18),("TP",20),("Stamina",22),("Accuracy",28),("Evade",30),("Armor",32)})
        {var value=EoWire.Number(record.Slice(offset,2));if(value!=0)values.Add($"{label} +{value}");}
        foreach(var (label,offset) in new[]{("Power",35),("Defense",36),("Accuracy",37),("Dexterity",38),("Vitality",39),("Aura",40)})
        {var value=EoWire.Number(record.Slice(offset,1));if(value!=0)values.Add($"{label} +{value}");}
        return string.Join(" · ",values);
    }
}
