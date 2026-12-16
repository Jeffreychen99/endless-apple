namespace Endless.Apple.Protocol;

public sealed record WorldLookupDrop(int NpcId,double Percent);
public sealed record WorldLookupIngredient(int ItemId,int Amount);
public sealed record WorldLookupRecipe(string Shop,int Eons,int Gold,IReadOnlyList<WorldLookupIngredient> Ingredients);
public sealed record WorldItemDetails(IReadOnlyList<WorldLookupDrop> Found,IReadOnlyList<WorldLookupDrop> Drops,
    IReadOnlyList<WorldLookupDrop> Shared,IReadOnlyList<WorldLookupRecipe> Recipes,IReadOnlyList<int> IngredientFor,
    IReadOnlyList<string> SoldBy,IReadOnlyList<string> QuestRewards,int Maps,int Spots,int Chests)
{
    // Official 0x55b61d..0x55d64a. Reject partial/unknown layouts atomically.
    public static WorldItemDetails Parse(ReadOnlySpan<byte> payload)
    {
        if(payload.Length>60000)throw new InvalidDataException("Oversized lookup.");
        var reader=new EoSpanReader(payload);
        if(reader.ReadNumber(1)!=1)throw new InvalidDataException("Not an item lookup.");
        static WorldLookupDrop[] Drops(ref EoSpanReader r)
        {
            var values=new WorldLookupDrop[r.ReadNumber(1)];
            for(var i=0;i<values.Length;i++)
            {var id=r.ReadNumber(2);var rate=r.ReadNumber(2);if(id<1 || rate>10000)throw new InvalidDataException("Invalid drop.");values[i]=new(id,rate/100.0);}
            return values;
        }
        static string Text(ref EoSpanReader r)
        {
            var value=r.ReadLatin1(r.ReadNumber(1));
            if(value.Any(char.IsControl))throw new InvalidDataException("Invalid lookup label.");return value;
        }
        static string[] Labels(ref EoSpanReader r)
        {var values=new string[r.ReadNumber(1)];for(var i=0;i<values.Length;i++)values[i]=Text(ref r);return values;}
        var found=Drops(ref reader);var drops=Drops(ref reader);var shared=Drops(ref reader);
        var recipes=new WorldLookupRecipe[reader.ReadNumber(1)];
        for(var i=0;i<recipes.Length;i++)
        {
            var shop=Text(ref reader);var eons=reader.ReadNumber(3);var gold=reader.ReadNumber(3);
            var ingredients=new WorldLookupIngredient[reader.ReadNumber(1)];
            for(var j=0;j<ingredients.Length;j++)
            {var id=reader.ReadNumber(2);var amount=reader.ReadNumber(3);if(id<1 || amount<1)throw new InvalidDataException("Invalid ingredient.");ingredients[j]=new(id,amount);}
            recipes[i]=new(shop,eons,gold,ingredients);
        }
        var outputs=new int[reader.ReadNumber(1)];for(var i=0;i<outputs.Length;i++)outputs[i]=reader.ReadNumber(2);
        var shops=Labels(ref reader);var quests=Labels(ref reader);
        var maps=reader.ReadNumber(2);var spots=reader.ReadNumber(2);var chests=reader.ReadNumber(2);reader.EnsureEnd();
        return new(found,drops,shared,recipes,outputs,shops,quests,maps,spots,chests);
    }
}
