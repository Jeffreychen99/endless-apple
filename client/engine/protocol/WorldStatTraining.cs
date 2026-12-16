namespace Endless.Apple.Protocol;

public enum CharacterAttribute { Strength,Intelligence,Wisdom,Agility,Constitution,Charisma }

public sealed class StatAllocation
{
    private readonly int[] values;
    public int Total {get;}
    private StatAllocation(int[] values){this.values=values;Total=values.Sum();}
    public int this[CharacterAttribute stat]=>values[(int)stat];
    public static StatAllocation? From(IReadOnlyList<int> values)
    {
        if(values.Count!=6)return null;
        var copy=values.ToArray();
        if(copy.Any(v=>v is <0 or >64008) || copy.Sum() is <1 or >64008)return null;
        return new(copy);
    }
    internal static StatAllocation Single(CharacterAttribute stat)
    {
        if(!Enum.IsDefined(stat))throw new ArgumentOutOfRangeException(nameof(stat));
        var values=new int[6];values[(int)stat]=1;return new(values);
    }
    internal byte[] Payload()
    {
        var payload=new byte[13];var writer=new EoSpanWriter(payload);writer.WriteNumber(2,1);
        foreach(var stat in WorldStatTraining.WireOrder)writer.WriteNumber(this[stat],2);
        writer.EnsureEnd();return payload;
    }
}

public static class WorldStatTraining
{
    public static string DisplayName(this CharacterAttribute stat)=>stat switch {
        CharacterAttribute.Strength=>"Power",CharacterAttribute.Intelligence=>"Defense",
        CharacterAttribute.Wisdom=>"Accuracy",CharacterAttribute.Agility=>"Dexterity",
        CharacterAttribute.Constitution=>"Vitality",CharacterAttribute.Charisma=>"Aura",
        _=>throw new ArgumentOutOfRangeException(nameof(stat))};
    public static string IncreaseMessage(this CharacterAttribute stat)=>$"{stat.DisplayName()} increased.";
    public static ReadOnlySpan<CharacterAttribute> WireOrder=>[CharacterAttribute.Strength,CharacterAttribute.Wisdom,
        CharacterAttribute.Agility,CharacterAttribute.Intelligence,CharacterAttribute.Constitution,CharacterAttribute.Charisma];
    public static int Value(WorldAttributes attributes,CharacterAttribute stat)=>stat switch {
        CharacterAttribute.Strength=>attributes.Strength,CharacterAttribute.Intelligence=>attributes.Intelligence,
        CharacterAttribute.Wisdom=>attributes.Wisdom,CharacterAttribute.Agility=>attributes.Agility,
        CharacterAttribute.Constitution=>attributes.Constitution,CharacterAttribute.Charisma=>attributes.Charisma,
        _=>throw new ArgumentOutOfRangeException(nameof(stat))};
}
