namespace Endless.Apple.Protocol;

/// <summary>Official55418a..5545b0 / 67c03e..67c47a special-chest information.
/// This is informational; it is neither a contents snapshot nor an item award.</summary>
public sealed record WorldChestInformation(int ItemId,int RollCategory,int Attempt,int GuaranteedAt,int BonusPartsPerMillion)
{
    public bool Activated=>RollCategory>0;
    public string Roll=>RollCategory switch {0=>"Not activated",1=>"Far off",2=>"Off",3=>"Close",4=>"Very close",5=>"Super close",_=>"Winner"};
    public static WorldChestInformation Parse(ReadOnlySpan<byte> packet)
    {
        if(packet.Length!=15 || packet[0]!=24 || packet[1]!=235)throw new InvalidDataException("Unsupported chest information.");
        var data=packet[2..];
        // The desktop reads but does not use the first two chars; the third
        // is stored separately. Their identity semantics are not established.
        for(var i=0;i<3;i++)_=EoWire.Number(data.Slice(i,1));
        var item=EoWire.Number(data.Slice(3,2));if(item<=0)throw new InvalidDataException("Invalid special chest item.");
        return new(item,EoWire.Number(data.Slice(5,1)),EoWire.Number(data.Slice(6,2)),EoWire.Number(data.Slice(8,2)),EoWire.Number(data.Slice(10,3)));
    }
    public string Describe(Func<int,string?> itemName)
    {
        var lines=new List<string>{itemName(ItemId)??$"Item {ItemId}"};
        if(Activated)lines.Add($"Attempt: {Attempt:N0}");else lines.Add("Chest not activated");
        // Official67cf0c bounds at one million and truncates to hundredths
        // of a percent. Preserve the distinction between a bonus and an award.
        if(BonusPartsPerMillion>100)
        {
            var hundredths=Math.Min(BonusPartsPerMillion,1000000)/100;
            lines.Add($"Chance bonus: {hundredths/100}.{hundredths%100:00}%");
        }
        if(GuaranteedAt>0)lines.Add($"Guaranteed at: {GuaranteedAt:N0}");
        lines.Add($"Your roll: {Roll}");return string.Join("\n",lines);
    }
}
