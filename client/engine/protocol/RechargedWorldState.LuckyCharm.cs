namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    public WorldLuckyCharm? LuckyCharm {get;private set;}
    public bool LuckyCharmVisible {get;private set;}
    public bool LuckyCharmPending=>luckyDeadline>0;
    public string? LuckyCharmStatus {get;private set;}
    public Func<int,bool>? LuckyCharmItemAllowed {private get;set;}
    private long luckyDeadline;
    private int luckyScene,luckySelection;
    private bool luckySent,luckyDesiredVisible;
    private ItemDescriptor? luckyItem;
    private WorldLuckyCharm? luckyConsent;
    private bool LuckyReady=>ItemUseReady && !ItemUsePending && Player?.Downed!=true;
    private bool RequestLuckyCharm(ItemDescriptor item)
    {
        if(!LuckyReady || LuckyCharmPending || ItemType(item.ItemId)!=46 || Inventory!.Entries.Any(e=>e.Descriptor==item && e.Amount>0)!=true)return false;
        luckyDesiredVisible=true;luckyItem=item;LuckyCharm=null;LuckyCharmVisible=false;
        var queued=QueueLuckyCharm(0);LuckyCharmVisible=queued;return queued;
    }
    public bool RequestLuckyCharmSelection(int itemId,WorldLuckyCharm? reviewed=null)
    {
        if(!LuckyCharmVisible || LuckyCharm is null || LuckyCharmPending || !LuckyReady || itemId<=0 || itemId==LuckyCharm.ItemId || LuckyCharmItemAllowed?.Invoke(itemId)!=true)return false;
        if(LuckyCharm.Charge>500 && !ReferenceEquals(reviewed,LuckyCharm))return false;
        luckyConsent=reviewed;return QueueLuckyCharm(itemId);
    }
    private bool QueueLuckyCharm(int selection)
    {
        if(!moves.Writer.TryWrite(new(CommandKind.LuckyCharm,selection,Generation:SceneRevision)))return false;
        luckySelection=selection;luckyScene=SceneRevision;luckySent=false;luckyDeadline=NowMilliseconds+10000;
        LuckyCharmStatus=selection==0?"Loading Lucky Charm…":"Updating selection…";return true;
    }
    public void DismissLuckyCharm(){luckyDesiredVisible=false;LuckyCharmVisible=false;}
    private void InterruptLuckyCharm()
    {luckyDeadline=0;luckyItem=null;LuckyCharm=null;LuckyCharmVisible=false;LuckyCharmStatus=null;}
    private bool ExpireLuckyCharm(long now)
    {
        if(luckyDeadline==0 || now<luckyDeadline)return false;
        luckyDeadline=0;LuckyCharmStatus="Lucky Charm did not respond. Reopen it to refresh.";return true;
    }
    private bool ApplyLuckyCharm(ReadOnlySpan<byte> packet)
    {
        if(packet[0]!=2 || packet[1]!=230)return false;
        if(!LuckyCharmPending || !luckySent || luckyScene!=SceneRevision)return true;
        try
        {
            var result=WorldLuckyCharm.Parse(packet);
            LuckyCharm=result;luckyDeadline=0;LuckyCharmVisible=luckyDesiredVisible;
            LuckyCharmStatus=luckySelection==0?null:result.ItemId==luckySelection?"Selection updated.":"The server kept the previous selection.";
        }
        catch(InvalidDataException){luckyDeadline=0;LuckyCharmStatus="Lucky Charm response unavailable. Reopen it to refresh.";}
        return true;
    }
    private async Task DispatchLuckyCharm(WorldCommand command,Stream stream,RechargedSession session,CancellationToken token)
    {
        if(!LuckyCharmPending || luckySent || command.Generation!=SceneRevision || luckyScene!=SceneRevision || command.Value!=luckySelection)return;
        if(!LuckyReady || luckyItem is null || Inventory!.Entries.Any(e=>e.Descriptor==luckyItem && e.Amount>0)!=true
            || luckySelection>0 && (LuckyCharmItemAllowed?.Invoke(luckySelection)!=true || LuckyCharm is {Charge:>500} && !ReferenceEquals(luckyConsent,LuckyCharm)))
        {InterruptLuckyCharm();return;}
        luckySent=true;
        await stream.WriteAsync(session.ConfigureLuckyCharm(luckySelection),token);
    }
}
