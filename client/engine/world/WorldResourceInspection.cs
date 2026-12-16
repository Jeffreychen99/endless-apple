namespace Endless.Apple.World;

/// <summary>Desktop map/item metadata plus reported amounts; absence never means depletion.</summary>
public sealed record WorldResourceInspection(string Name,int? Amount,int Capacity)
{
    public string Availability=>Amount is {} amount
        ?$"Reported: {amount}"+(Capacity>0?$"/{Capacity}":""):"Availability unknown";
    public string Description=>$"{Name} · {Availability}";
    public static WorldResourceInspection Describe(MapResource resource,ItemCatalog items,int? amount)
    {
        var name=items.Find(resource.ItemId)?.Name;
        if(string.IsNullOrWhiteSpace(name))name=resource.Type is 3 or 4?"Ore node":resource.Type is 5 or 6?"Wood node":"Resource node";
        return new(name,amount,resource.Capacity);
    }
}
