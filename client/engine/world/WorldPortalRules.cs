using Endless.Apple.Protocol;

namespace Endless.Apple.World;

/// <summary>Current door request eligibility. Permission never changes server-owned open state.</summary>
public static class WorldPortalRules
{
    // Official4e4e92..4e4ec8 exempts7/8, but checks the level of all other
    // passages, including initially open portals. Open state alone is insufficient.
    public static bool CanEnter(MapPortal? portal,int? level)=>portal is null || portal.Type is 7 or 8 || portal.MinimumLevel==0 || level>=portal.MinimumLevel;
    public static bool CanInteract(MapPortal portal)=>portal.Type==7;
    public static bool HasKey(int category,WorldInventory? inventory,ItemCatalog items) => category==0 ||
        inventory?.Entries.Any(e=>e.Amount>0 && items.Find(e.ItemId) is {Type:9} key && key.EffectTarget==category)==true;

    public static bool CanRequest(MapPortal portal,WorldInventory? inventory,ItemCatalog items,
        WorldQuestJournal? active,WorldQuestHistory? completed,int? level=null) => CanEnter(portal,level) && (portal.Type switch
    {
        3=>HasKey(portal.Key,inventory,items),
        4=>completed?.QuestIds.Contains(portal.Key)==true,
        5=>active?.Entries.Any(q=>q.QuestId==portal.Key)==true || completed?.QuestIds.Contains(portal.Key)==true,
        _=>false
    });
}
