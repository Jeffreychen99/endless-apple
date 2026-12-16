using Endless.Apple.Protocol;
namespace Endless.Apple.World;

public static class WorldLookupText
{
    public static IReadOnlyList<(int Id,string Name)> Search(ItemCatalog items,string query,int limit=20)
    {
        query=query.Trim();
        if(int.TryParse(query,out var id))return items.Find(id) is {} item?[(id,item.Name)]:[];
        var all=Enumerable.Range(1,items.Count).Select(i=>(Id:i,Name:items.Find(i)!.Name)).Where(i=>i.Name!="Unknown item");
        return all.Where(i=>i.Name.Contains(query,StringComparison.OrdinalIgnoreCase))
            .OrderBy(i=>i.Name.Equals(query,StringComparison.OrdinalIgnoreCase)?0:i.Name.StartsWith(query,StringComparison.OrdinalIgnoreCase)?1:2)
            .Take(limit).ToArray();
    }
    public static string Item(WorldItemLookupReply reply,ItemCatalog items,NpcCatalog npcs)
    {
        string Name(int id)=>items.Find(id)?.Name??$"Item {id}";
        var data=reply.Details;var lines=new List<string>{Name(reply.ItemId),$"Item #{reply.ItemId}","Base stats (local item data)",items.Find(reply.ItemId)?.BaseStatsText is {Length:>0} stats?stats:"No base bonuses listed.","","Server details"};
        foreach(var (title,rows) in new[]{("Found",data.Found),("Drop",data.Drops),("Shared",data.Shared)})
            foreach(var row in rows)lines.Add($"{title}: {npcs.Name(row.NpcId)??$"NPC {row.NpcId}"} · {row.Percent:g}%");
        foreach(var recipe in data.Recipes)
        {lines.Add($"Craft at {recipe.Shop} · {recipe.Eons} Eons / {recipe.Gold} Gold");lines.AddRange(recipe.Ingredients.Select(i=>$"  {i.Amount} × {Name(i.ItemId)}"));}
        lines.AddRange(data.IngredientFor.Select(i=>$"Ingredient for: {Name(i)}"));
        lines.AddRange(data.SoldBy.Select(s=>$"Sold by: {s}"));lines.AddRange(data.QuestRewards.Select(s=>$"Quest reward: {s}"));
        lines.Add($"Gathering: {data.Maps} maps · {data.Spots} spots · {data.Chests} chests");
        return string.Join("\n",lines);
    }
    public static string Range(RechargedWorldState world,ItemCatalog items,NpcCatalog npcs,SkillCatalog? skills=null)
    {
        var lines=new List<string>{$"Map {world.CurrentMapId} · visible coordinate snapshot"};
        foreach(var actor in world.Actors.OrderBy(a=>a.Id))lines.Add($"{actor.Name} · ({actor.X}, {actor.Y})");
        foreach(var npc in world.Npcs.Where(n=>n.DiedMilliseconds is null).OrderBy(n=>n.Id))lines.Add($"{npcs.Name(npc.DefinitionId)??$"NPC {npc.DefinitionId}"} · ({npc.X}, {npc.Y})");
        foreach(var item in world.GroundItems.OrderBy(i=>i.Id))lines.Add($"{items.Find(item.ItemId)?.Name??$"Item {item.ItemId}"} × {item.Amount} · ({item.X}, {item.Y})");
        foreach(var device in world.GroundDevices.OrderBy(d=>d.Kind).ThenBy(d=>d.Id))
        {
            var skill=device.Kind==GroundDeviceKind.Trap?skills?.Find(device.Graphic)?.Name:null;
            lines.Add($"{device.Describe(skill)} · ({device.X}, {device.Y})");
        }
        return string.Join("\n",lines);
    }
}
