namespace Endless.Apple.Protocol;

// Read-only current desktop lookup, shared by attached tools and client presentation.
public sealed partial class RechargedSession
{
    internal byte[] LookupReference(ReferenceKind kind,int id,string shop)=>kind switch
    {
        ReferenceKind.Item=>LookupItem(id),
        ReferenceKind.Npc when wireVersion==RechargedWireVersion.Current0459 && id is >0 and <=64008=>
            Packet(20,113,[..EoWire.Number(2,1),..EoWire.Number(id,2)]),
        ReferenceKind.Shop when wireVersion==RechargedWireVersion.Current0459=>
            Packet(20,113,[..EoWire.Number(3,1),..System.Text.Encoding.Latin1.GetBytes(shop)]),
        _=>throw new InvalidOperationException("Unsupported reference lookup.")
    };
    public byte[] LookupItem(int id)
    {
        if(id is <1 or >64008)throw new ArgumentOutOfRangeException(nameof(id));
        if(wireVersion is not (RechargedWireVersion.Current0458 or RechargedWireVersion.Current0459))throw new InvalidOperationException("Item lookup requires 0.4.58.");
        // Official 0x5075f8..0x5076ac: type char1, ID short; raw17/22.
        return Packet(20,113,[..EoWire.Number(1,1),..EoWire.Number(id,2)]);
    }
}
