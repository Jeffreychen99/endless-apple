using Endless.Apple.Protocol;
namespace Endless.Apple.World;

public sealed record NpcReferenceStats(int Level,int Experience,int Hp,int Tp,int MinDamage,int MaxDamage,int HitRate,int Evade,int Armor,bool Undead)
{
    internal static NpcReferenceStats Read(ReadOnlySpan<byte> record)=>new(
        EoWire.Number(record.Slice(83,2)),EoWire.Number(record.Slice(85,3)),EoWire.Number(record.Slice(52,4)),
        EoWire.Number(record.Slice(56,2)),EoWire.Number(record.Slice(58,3)),EoWire.Number(record.Slice(61,3)),
        EoWire.Number(record.Slice(64,3)),EoWire.Number(record.Slice(67,3)),EoWire.Number(record.Slice(70,3)),
        EoWire.Number(record.Slice(74,1))>0);
}
