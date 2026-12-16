namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    internal const byte LockerUpgradeAction=246;
    public WorldBank? Bank {get;private set;}
    public string? BankStatus {get;private set;}
    public bool BankVisible {get;private set;}
    public WorldActionOutcome BankOutcome=>bankAction.Outcome;
    public bool BankPending=>bankAction.Command is not null && (BankVisible || BankMutationPending);
    private bool BankMutationPending=>bankAction.Command?.Kind is CommandKind.BankTransfer or CommandKind.BankLockerUpgrade;
    public Func<int,bool>? CanBank {get;set;}
    private readonly PendingWorldAction<WorldCommand> bankAction=new();
    private (int Id,int Definition,int X,int Y,int Scene)? bankNpc;
    private bool bankWithdraw;
    private int bankCash,bankBalance,bankCurrency;
    private bool BankReady=>TransferBaseWithoutBank && !Harvest.Pending && !TradeBusy && !DropPending && !SkillLearningPending && Player is {Sitting:false};
    private bool BankContext=>bankNpc is {} at && at.Scene==SceneRevision && npcs.TryGetValue(at.Id,out var npc)
        && npc.DefinitionId==at.Definition && npc.X==at.X && npc.Y==at.Y && npc.DiedMilliseconds is null && CanBank?.Invoke(at.Definition)==true;
    public int? BankCash=>BankWallet(1);
    public int? BankGold=>BankWallet(2);
    private int? BankWallet(int currency)
    {
        if(Inventory is not {} bag || InventoryUnsupported)return null;
        int? cash=null;
        foreach(var entry in bag.Entries)
        {
            if(entry.ItemId!=currency)continue;
            if(cash is not null)return null;
            cash=entry.Amount;
        }
        return cash??0;
    }
    private static int BankBalance(WorldBank listing,int currency)=>currency==1?listing.Balance:listing.GoldBalance;
    public bool RequestBank(int npcId)
    {
        if(!WorldNpc.IsAddressableInstance(npcId,worldWireVersion))return false;
        if(!BankReady || bankAction.Command is not null || !npcs.TryGetValue(npcId,out var npc) || npc.DiedMilliseconds is not null || CanBank?.Invoke(npc.DefinitionId)!=true)return false;
        var command=new WorldCommand(CommandKind.BankOpen,npcId,Generation:SceneRevision);
        if(!moves.Writer.TryWrite(command))return false;
        CancelMovementIntent();bankAction.Begin(command,NowMilliseconds);bankNpc=(npc.Id,npc.DefinitionId,npc.X,npc.Y,SceneRevision);
        Bank=null;BankVisible=true;BankStatus="Loading bank…";return true;
    }
    public bool CanTransferBank(bool withdraw,int amount)=>CanTransferBankCurrency(1,withdraw,amount);
    public bool CanTransferBankGold(bool withdraw,int amount)=>worldWireVersion==RechargedWireVersion.Current0459 && CanTransferBankCurrency(2,withdraw,amount);
    private bool CanTransferBankCurrency(int currency,bool withdraw,int amount)
    {
        if(!BankReady || !BankVisible || BankPending || !BankContext || Bank is not {} bank
            || BankWallet(currency) is not {} cash || amount<=0)return false;
        var balance=BankBalance(bank,currency);
        return withdraw?amount<=balance && (long)cash+amount<=int.MaxValue:amount<=cash && (long)balance+amount<=int.MaxValue;
    }

    public bool RequestBankTransfer(bool withdraw,int amount)=>RequestBankTransfer(1,withdraw,amount);
    public bool RequestBankGoldTransfer(bool withdraw,int amount)=>worldWireVersion==RechargedWireVersion.Current0459 && RequestBankTransfer(2,withdraw,amount);
    private bool RequestBankTransfer(int currency,bool withdraw,int amount)
    {
        if(!CanTransferBankCurrency(currency,withdraw,amount))return false;
        var command=new WorldCommand(CommandKind.BankTransfer,withdraw?1:0,Generation:SceneRevision,Amount:amount);
        if(!moves.Writer.TryWrite(command))return false;
        CancelMovementIntent();bankWithdraw=withdraw;bankCurrency=currency;
        bankCash=BankWallet(currency)!.Value;bankBalance=BankBalance(Bank!,currency);
        bankAction.Begin(command,NowMilliseconds);BankStatus=withdraw?"Withdrawing…":"Depositing…";return true;
    }
    public bool CanUpgradeBankLocker(WorldBank listing,bool slots)
        =>worldWireVersion==RechargedWireVersion.Current0459 && BankReady && BankVisible && !BankPending && BankContext
            && ReferenceEquals(listing,Bank) && listing.LockerUpgradeCost(slots) is {} cost && BankCash is {} cash && cash>=cost;

    public bool RequestBankLockerUpgrade(WorldBank listing,bool slots)
    {
        if(!CanUpgradeBankLocker(listing,slots) || listing.LockerUpgradeCost(slots) is not {} cost)return false;
        var command=new WorldCommand(CommandKind.BankLockerUpgrade,slots?1:0,Generation:SceneRevision,Amount:cost);
        if(!moves.Writer.TryWrite(command))return false;
        CancelMovementIntent();bankCash=BankCash!.Value;
        bankAction.Begin(command,NowMilliseconds);BankStatus="Upgrading locker…";return true;
    }

    public void DismissBank()
    {BankVisible=false;if(!bankAction.Sent){bankAction.Clear(WorldActionOutcome.Canceled);Bank=null;bankNpc=null;}}
    private void InterruptBank()
    {
        BankVisible=false;
        if(BankMutationPending && bankAction.Sent){InventoryUnsupported=true;BankStatus="Bank transaction unconfirmed. Reconnect before spending.";}
        bankAction.Clear(InventoryUnsupported?WorldActionOutcome.Uncertain:WorldActionOutcome.Canceled);bankNpc=null;Bank=null;
    }
    private bool ExpireBank(long now)
    {
        if(bankAction.Command is null)return false;
        if(now<bankAction.Deadline && (BankContext || bankAction.Sent && BankMutationPending))return false;
        if(BankMutationPending && bankAction.Sent){InventoryUnsupported=true;BankStatus="Bank transaction unconfirmed. Reconnect before spending.";}
        else BankStatus="Bank did not respond. Close and try again.";
        bankAction.Clear(InventoryUnsupported?WorldActionOutcome.Uncertain:WorldActionOutcome.Rejected);return true;
    }
    private async Task DispatchBank(WorldCommand command,Stream stream,RechargedSession session,CancellationToken token)
    {
        if(bankAction.Command!=command)return;
        var valid=BankReady && BankContext && BankVisible && command.Generation==SceneRevision;
        if(command.Kind==CommandKind.BankTransfer)
            valid&=Bank is {} bank && BankBalance(bank,bankCurrency)==bankBalance && BankWallet(bankCurrency)==bankCash;
        if(command.Kind==CommandKind.BankLockerUpgrade)
            valid&=Bank?.LockerUpgradeCost(command.Value==1)==command.Amount && BankCash==bankCash;
        if(!valid){bankAction.Clear(WorldActionOutcome.Rejected);BankStatus="Bank changed. Close and try again.";return;}
        bankAction.MarkSent(NowMilliseconds);
        var packet=command.Kind switch
        {
            CommandKind.BankOpen=>session.OpenBank(command.Value),
            CommandKind.BankLockerUpgrade=>session.UpgradeBankLocker(command.Value==1,
                command.Value==1?Bank!.LockerSlotsLevel:Bank!.LockerCapacityLevel),
            _=>session.BankTransfer(Bank!.Context,bankWithdraw,command.Amount,bankCurrency)
        };
        await stream.WriteAsync(packet,token);
    }
    private bool ApplyBank(ReadOnlySpan<byte> packet)
    {
        if(bankAction.Command is not {} command || !bankAction.Sent)return false;
        try
        {
            if(packet[0]==36)
            {
                if(command.Kind!=CommandKind.BankOpen || !BankContext)return false;
                var listing=WorldBank.Parse(packet);
                if(BankVisible){Bank=listing;BankStatus=null;}
            }
            else if(packet[0]==LockerUpgradeAction)
            {
                if(command.Kind!=CommandKind.BankLockerUpgrade || Bank is not {} bank || Inventory is null)return false;
                var result=WorldBank.ParseLockerUpgrade(packet);
                var slots=command.Value==1;
                if(result.Cash!=bankCash-command.Amount || result.CapacityLevel!=bank.LockerCapacityLevel+(slots?0:1)
                    || result.SlotsLevel!=bank.LockerSlotsLevel+(slots?1:0))
                    throw new InvalidDataException("Changed locker upgrade quote.");
                ApplyBankCash(result.Cash);
                Bank=bank with {LockerCapacityLevel=result.CapacityLevel,LockerSlotsLevel=result.SlotsLevel};
                BankStatus=slots?"Locker slots upgraded.":"Locker capacity upgraded.";
            }
            else
            {
                if(command.Kind!=CommandKind.BankTransfer || Bank is not {} bank || Inventory is null)return false;
                var result=WorldBank.ParseCurrencyTransfer(packet);
                if(result.Currency!=bankCurrency || (bankCurrency==1?result.GoldBalance!=bank.GoldBalance:result.EonBalance!=bank.Balance))
                    throw new InvalidDataException("Bank transfer receipt changed the currency or an unrelated balance.");
                var confirmedBalance=bankCurrency==1?result.EonBalance:result.GoldBalance;
                WorldTransferReconciliation.Accepted(bankCash,bankBalance,result.Cash,confirmedBalance,command.Amount,bankWithdraw);
                ApplyBankCash(result.Cash,bankCurrency);
                Bank=bank with {Balance=result.EonBalance,GoldBalance=result.GoldBalance};
                BankStatus=bankWithdraw?"Withdrawal confirmed.":"Deposit confirmed.";
            }
            bankAction.Clear(WorldActionOutcome.Confirmed);
        }
        catch(InvalidDataException)
        {
            if(BankMutationPending)InventoryUnsupported=true;
            BankStatus=BankMutationPending?"Bank transaction unconfirmed. Reconnect before spending.":"Bank reply unavailable. Close and try again.";
            bankAction.Clear(BankMutationPending?WorldActionOutcome.Uncertain:WorldActionOutcome.Rejected);
        }
        return true;
    }
    private void ApplyBankCash(int amount,int currency=1)
    {
        var bag=Inventory!;
        if(BankWallet(currency) is not {} existing || existing!=bankCash && existing!=amount)
            throw new InvalidDataException("Changed bank cash baseline.");
        Inventory=bag.WithCurrency(currency==1?WorldBank.Eons:WorldBank.Gold,amount);
    }
}
