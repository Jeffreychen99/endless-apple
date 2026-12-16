namespace Endless.Apple.Protocol;

/// <summary>Equipment and cosmetic slots from the current official type dispatch.</summary>
public static class EquipmentRules
{
    private static readonly IReadOnlyList<EquipmentSlot>[] slots=Enumerable.Range(0,28).Select(Build).ToArray();
    public static IReadOnlyList<EquipmentSlot> Slots(int type)=>type>=0 && type<slots.Length?slots[type]:Array.Empty<EquipmentSlot>();
    private static IReadOnlyList<EquipmentSlot> Build(int type)=>Array.AsReadOnly<EquipmentSlot>(type switch
    {
        >=10 and <=18 => [(EquipmentSlot)(type-10)],
        >=22 and <=27 => [(EquipmentSlot)(15+type-22)],
        19 => [EquipmentSlot.Ring1,EquipmentSlot.Ring2],
        20 => [EquipmentSlot.Armlet1,EquipmentSlot.Armlet2],
        21 => [EquipmentSlot.Bracer1,EquipmentSlot.Bracer2],
        _ => []
    });
    public static EquipmentSlot? StyleSlot(int type)=>type switch {12=>EquipmentSlot.CosmeticArmor,13=>EquipmentSlot.CosmeticHat,14=>EquipmentSlot.CosmeticBoots,_=>null};
    public static bool CanFit(int type,EquipmentSlot slot)=>Slots(type).Contains(slot) || StyleSlot(type)==slot;
    public static int SubLocation(EquipmentSlot slot) => slot is EquipmentSlot.Ring2 or EquipmentSlot.Armlet2 or EquipmentSlot.Bracer2 ? 1 : 0;
    public static EquipmentSlot? EmptySlot(int type,WorldEquipment? equipment)
    {
        if(equipment is not {Mode:>=0 and <5,SlotDescriptors.Count:15})return null;
        foreach(var slot in Slots(type))if(equipment.Descriptor(slot)?.ItemId==0)return slot;
        return null;
    }
}
