using Endless.Apple.Protocol;
namespace Endless.Apple.World;

public enum NpcInteractionKind { None, Conversation, Shop, Transport, Unsupported, Skills, Bank }
public readonly record struct NpcInteraction(NpcInteractionKind Kind,int QuestId=0)
{
    // Windows 4b088c selects 4f6f38 for weapon subtypes 1–3 and 4f6fb0 otherwise.
    public static int? MouseAttackFacing(WorldActor attacker,WorldNpc target,int weaponSubtype)
    {
        int dx=target.X-attacker.X,dy=target.Y-attacker.Y;
        int reach=weaponSubtype is >=1 and <=3?5:1;
        if(target.DiedMilliseconds is not null || dx!=0 && dy!=0 || Math.Abs(dx)+Math.Abs(dy)>reach)return null;
        return dx>0?3:dx<0?1:dy>0?0:dy<0?2:attacker.Direction;
    }

    // Workshop fixtures share catalog graphic 317 and use the ordinary shop
    // service. A phone tap on their tile need not land on an opaque body pixel.
    public static WorldNpc? WorkshopAt(NpcCatalog catalog,IEnumerable<WorldNpc> npcs,int x,int y)
    {
        WorldNpc? station=null;
        foreach(var npc in npcs)
        {
            if(npc.X!=x || npc.Y!=y || npc.DiedMilliseconds is not null)continue;
            // An ambiguous tile must still be resolved by the visible picker.
            if(station is not null || !catalog.CanShop(npc.DefinitionId) || catalog.Graphic(npc.DefinitionId)!=317)
                return null;
            station=npc;
        }
        return station;
    }

    public static NpcInteraction Resolve(bool creature,bool conversation,bool shop,string? name,WorldQuestJournal? journal)
    {
        if(creature)return new(NpcInteractionKind.None);
        // Quest NPCs open with quest zero so the server chooses the dialogue
        // and offered titles. Objective text mentioning a name is not an offer.
        if(conversation)return new(NpcInteractionKind.Conversation);
        if(shop && journal?.QuestForNpc(name) is {} quest)return new(NpcInteractionKind.Conversation,quest);
        return new(shop?NpcInteractionKind.Shop:conversation?NpcInteractionKind.Conversation:NpcInteractionKind.Unsupported);
    }
    public static NpcInteraction Resolve(NpcCatalog catalog,int definition,WorldQuestJournal? journal) =>
        catalog.CanBank(definition)?new(NpcInteractionKind.Bank):catalog.CanTeachSkill(definition)?new(NpcInteractionKind.Skills):catalog.CanTransport(definition) ? new(NpcInteractionKind.Transport) : Resolve(catalog.IsCreature(definition),catalog.CanTalk(definition),catalog.CanShop(definition),catalog.Name(definition),journal);
}
