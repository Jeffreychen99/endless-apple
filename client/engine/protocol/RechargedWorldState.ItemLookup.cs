namespace Endless.Apple.Protocol;

public sealed record WorldItemLookupReply(int ItemId,DateTimeOffset ReceivedUtc,byte[] Payload,WorldItemDetails Details);

public sealed partial class RechargedWorldState
{
    public bool ItemLookupPending {get;private set;}
    public string? ItemLookupStatus {get;private set;}
    public WorldItemLookupReply? ItemLookupReply {get;private set;}
    private int lookupItem,lookupGeneration;
    private long lookupDeadline;
    private bool lookupSent,lookupUncertain;
    public ReferenceResult? ReferenceLookupReply {get;private set;}
    private ReferenceKind lookupKind;
    private string lookupShop="";
    public bool RequestItemLookup(int id)=>BeginLookup(ReferenceKind.Item,id,"");
    public bool RequestNpcLookup(int id)=>worldWireVersion==RechargedWireVersion.Current0459 && BeginLookup(ReferenceKind.Npc,id,"");
    public bool RequestShopLookup(string name)=>worldWireVersion==RechargedWireVersion.Current0459 &&
        name.Trim() is {Length:>0 and <=128} query && query.All(c=>c is >= ' ' and <= '~') && BeginLookup(ReferenceKind.Shop,0,query);
    private bool BeginLookup(ReferenceKind kind,int id,string shop)
    {
        if((kind!=ReferenceKind.Shop && id is <1 or >64008) || !Entered || TransitionPending || HumanVerificationRequired || ItemLookupPending || lookupUncertain)return false;
        if(!moves.Writer.TryWrite(new(CommandKind.ItemLookup,id,Generation:SceneRevision,IntentGeneration:++lookupGeneration)))return false;
        lookupKind=kind;lookupShop=shop;ReferenceLookupReply=null;lookupItem=id;ItemLookupReply=null;ItemLookupStatus=null;lookupSent=false;
        ItemLookupPending=true;lookupDeadline=NowMilliseconds+15000;return true;
    }
    private void EndItemLookup(string status)
    {
        if(!ItemLookupPending)return;
        // Replies have no item identity. Once a sent request is uncertain, a new
        // request on this connection could incorrectly consume its late reply.
        lookupUncertain|=lookupSent;ItemLookupPending=false;lookupDeadline=0;ItemLookupStatus=status;
    }
    private bool ExpireItemLookup()
    {
        if(!ItemLookupPending || NowMilliseconds<lookupDeadline)return false;
        EndItemLookup("Lookup timed out; further lookups require a fresh session.");return true;
    }
    private bool ApplyItemLookup(ReadOnlySpan<byte> packet)
    {
        if(!ItemLookupPending || !lookupSent)return true;
        try
        {
            if(packet.Length is <3 or >60002)throw new InvalidDataException();
            if(EoWire.Number(packet.Slice(2,1))!=(int)lookupKind)return true;
            if(lookupKind==ReferenceKind.Item)
            {
                var details=WorldItemDetails.Parse(packet[2..]);
                ItemLookupReply=new(lookupItem,DateTimeOffset.UtcNow,packet[2..].ToArray(),details);
            }
            else ReferenceLookupReply=ReferenceResult.Parse(packet[2..],lookupItem);
        }
        catch(InvalidDataException){EndItemLookup("Unsupported item lookup reply.");return true;}
        ItemLookupPending=false;lookupDeadline=0;ItemLookupStatus=null;return true;
    }
}
