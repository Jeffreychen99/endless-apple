namespace Endless.Apple.Protocol;

public sealed partial class RechargedSession
{
    internal byte[] DepositGuildEons(int ticket,int amount)=>Packet(34,WorldGuildWelcome.Family,
        [..EoWire.Number(ticket,4),..EoWire.Number(amount,4)]);
}

public sealed partial class RechargedWorldState
{
    public const int MinimumGuildDeposit=1000;
    private sealed record GuildDeposit(int Amount,int Wallet);
    private GuildDeposit? guildDeposit;
    public int? GuildBankBalance {get;private set;}
    public int GuildWallet
    {
        get
        {
            if(Inventory is {} bag)
                for(int i=0;i<bag.Entries.Count;i++)
                {
                    var entry=bag.Entries[i];
                    if(entry.ItemId==WorldBank.Eons.ItemId)return entry.Amount;
                }
            return 0;
        }
    }
    public bool CanDepositGuildEons=>CanEditGuildDescription && TransferBaseReady && !InventoryTransferBusy;

    public bool RequestGuildDeposit(WorldGuildWelcome master,string tag,int amount,int reviewedWallet)
    {
        if(!CanDepositGuildEons || !ReferenceEquals(master,GuildWelcome) || tag!=OwnGuildTag ||
            amount<MinimumGuildDeposit || reviewedWallet!=GuildWallet || amount>reviewedWallet)return false;
        guildDeposit=new(amount,reviewedWallet);guildEditTag=tag;guildEditMaster=master;guildEditAbandoned=false;
        DescriptionDraft=null;RanksDraft=null;
        return QueueGuildEdit(CommandKind.GuildDeposit,$"Depositing {amount:N0} Eons into [{tag.Trim()}]…");
    }

    private bool ReceiveGuildBankBalance(ReadOnlySpan<byte> data)
    {
        if(worldWireVersion!=RechargedWireVersion.Current0459 || GuildWelcome is null || OwnGuildTag is null ||
            guildVisit is not {} visit || !GuildContext(visit))return false;
        try{GuildBankBalance=EoWire.Number(data);return true;}
        catch(InvalidDataException){return false;}
    }

    private bool ReceiveGuildDeposit(ReadOnlySpan<byte> data)
    {
        if(worldWireVersion!=RechargedWireVersion.Current0459 || guildDeposit is not {} deposit ||
            !guildEditAction.Sent || data.Length<4)return false;
        int wallet;
        try{wallet=EoWire.Number(data[..4]);}catch(InvalidDataException){return false;}
        if(Inventory is {} inventory && !InventoryUnsupported)Inventory=inventory.WithEons(wallet);
        EndGuildEdit(wallet==deposit.Wallet-deposit.Amount?$"Deposited {deposit.Amount:N0} Eons. Wallet: {wallet:N0} Eons.":
            $"Wallet: {wallet:N0} Eons. The requested deposit could not be verified.");
        return true;
    }
}
