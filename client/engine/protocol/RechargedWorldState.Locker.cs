namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    public (byte Action,int Length,byte[] Prefix)? LockerWire {get;private set;}
    public int LockerWireRevision {get;private set;}
    public WorldLocker? Locker {get;private set;}
    public string? LockerStatus {get;private set;}
    public string? LockerIssue {get;private set;}
    private (int X,int Y)? lockerOpening;
    public (int X,int Y)? OpenedLocker {get;private set;}
    public WorldActionOutcome LockerOutcome=>lockerAction.Outcome;
    public bool LockerTransactionPending {get;private set;}
    public bool LockerOpeningPending=>lockerOpening is not null || lockerViewing;
    private bool LockerBusy=>LockerOpeningPending || LockerTransactionPending;
    public bool LockerVisible=>!lockerDismissed && (LockerBusy || Locker is not null || LockerStatus is not null);
    private bool lockerViewing,lockerDismissed=true;
    private int lockerGeneration;
    private readonly PendingWorldAction<WorldCommand> lockerAction=new();
    private ItemDescriptor? pendingLockerItem;
    private int pendingLockerAmount,pendingLockerInventoryAmount,pendingLockerStoredAmount;
    private bool pendingLockerWithdrawal;
    private bool LockerReady=>!SkillLearningPending && Entered && !TransitionPending && !CutsceneInputLocked && !TradeBusy && !DropPending
        && !MovePending && !PosturePending && !EquipmentPending && !ItemUsePending && !StatSpendPending
        && !Harvest.Pending && PendingPickup is null && !ShopPending && !shopTradeInFlight && !shopOpenInFlight
        && shopNpc is null && dialogueNpc is null && !talkQueued && transportNpc is null && !travelQueued
        && Inventory is not null && !InventoryUnsupported && Player is {Hp:>0,Downed:false};
    public bool CanOpenLocker(int x,int y)=>!LockerBusy && !ChestPending && LockerReady && x is >=0 and <=249 && y is >=0 and <=249
        && Player is {} p && Math.Abs(p.X-x)+Math.Abs(p.Y-y)==1;
    public bool RequestLockerOpen(int x,int y)
    {
        if(!CanOpenLocker(x,y))return false;
        var command=new WorldCommand(CommandKind.LockerOpen,x,Amount:y,Generation:lockerGeneration+1);
        if(!moves.Writer.TryWrite(command))return false;
        lockerGeneration++;lockerOpening=(x,y);lockerViewing=false;OpenedLocker=null;Locker=null;
        BeginLocker(command,"Opening locker…");return true;
    }
    public bool RequestLockerView()
    {
        if(LockerBusy || ChestPending || !LockerReady)return false;
        var command=new WorldCommand(CommandKind.LockerView,0,Generation:lockerGeneration+1);
        if(!moves.Writer.TryWrite(command))return false;
        lockerGeneration++;lockerViewing=true;lockerOpening=null;OpenedLocker=null;Locker=null;
        BeginLocker(command,"Loading locker…");return true;
    }
    private void BeginLocker(WorldCommand command,string status)
    {CancelMovementIntent();lockerAction.Begin(command,NowMilliseconds);lockerDismissed=false;LockerStatus=status;LockerIssue=null;}
    private bool NearOpenedLocker=>OpenedLocker is {} vault && Player is {} p && Math.Abs(p.X-vault.X)+Math.Abs(p.Y-vault.Y)==1;
    public bool CanTransferLocker(ItemDescriptor item,int amount,bool withdraw)
    {
        if(!LockerReady || LockerBusy || !NearOpenedLocker || Locker is not {} contents || amount is <=0 or >16194276)return false;
        var stored=contents.Entries.FirstOrDefault(e=>e.Descriptor==item)?.Amount??0;
        var owned=Inventory!.Entries.FirstOrDefault(e=>e.Descriptor==item)?.Amount??0;
        return withdraw?stored>=amount && (long)owned+amount<=int.MaxValue:owned>=amount && (long)stored+amount<=16194276;
    }
    public bool RequestLockerDeposit(ItemDescriptor item,int amount)=>RequestLockerTransfer(item,amount,false);
    public bool RequestLockerWithdraw(ItemDescriptor item,int amount)=>RequestLockerTransfer(item,amount,true);
    private bool RequestLockerTransfer(ItemDescriptor item,int amount,bool withdraw)
    {
        if(!CanTransferLocker(item,amount,withdraw))return false;
        var vault=OpenedLocker!.Value;
        var command=new WorldCommand(withdraw?CommandKind.LockerWithdraw:CommandKind.LockerDeposit,vault.X,Item:item,Amount:amount,Generation:lockerGeneration);
        if(!moves.Writer.TryWrite(command))return false;
        pendingLockerItem=item;pendingLockerAmount=amount;pendingLockerWithdrawal=withdraw;
        pendingLockerInventoryAmount=Inventory!.Entries.FirstOrDefault(e=>e.Descriptor==item)?.Amount??0;
        pendingLockerStoredAmount=Locker!.Entries.FirstOrDefault(e=>e.Descriptor==item)?.Amount??0;
        LockerTransactionPending=true;BeginLocker(command,withdraw?"Withdrawing…":"Depositing…");return true;
    }
    public void DismissLocker()
    {
        lockerDismissed=true;
        // Closing a sent transfer cannot cancel or forget its result.
        if(LockerTransactionPending && lockerAction.Sent){OpenedLocker=null;return;}
        if(LockerTransactionPending)FinishLocker("Transfer canceled.",WorldActionOutcome.Canceled);
        lockerGeneration++;lockerAction.Clear();lockerOpening=null;lockerViewing=false;OpenedLocker=null;Locker=null;LockerStatus=null;LockerIssue=null;
    }
    private void FinishLocker(string status,WorldActionOutcome outcome=WorldActionOutcome.Confirmed)
    {lockerAction.Clear(outcome);LockerTransactionPending=false;pendingLockerItem=null;lockerOpening=null;lockerViewing=false;LockerStatus=status;}
    private void FailLocker(string reason)
    {
        if(LockerTransactionPending && lockerAction.Sent)InventoryUnsupported=true;
        LockerIssue=reason;FinishLocker(InventoryUnsupported?"Transfer not confirmed. Reconnect before changing items.":reason,InventoryUnsupported?WorldActionOutcome.Uncertain:WorldActionOutcome.Rejected);
    }
    private bool DispatchLocker(WorldCommand command,RechargedSession session,out byte[]? packet)
    {
        packet=null;
        if(command.Generation!=lockerGeneration || command!=lockerAction.Command)return false;
        var open=command.Kind is CommandKind.LockerOpen or CommandKind.LockerView;
        var allowed=LockerReady && !ChestPending;
        if(command.Kind==CommandKind.LockerOpen)allowed&=lockerOpening is {} target && Player is {} p && Math.Abs(p.X-target.X)+Math.Abs(p.Y-target.Y)==1;
        else if(!open)allowed&=NearOpenedLocker && command.Item==pendingLockerItem
            && (Inventory?.Entries.FirstOrDefault(e=>e.Descriptor==pendingLockerItem)?.Amount??0)==pendingLockerInventoryAmount
            && (Locker?.Entries.FirstOrDefault(e=>e.Descriptor==pendingLockerItem)?.Amount??0)==pendingLockerStoredAmount;
        if(!allowed){FailLocker("Locker or item changed. Select it again.");return false;}
        packet=command.Kind switch {
            CommandKind.LockerOpen=>session.OpenLocker(command.Value,command.Amount),CommandKind.LockerView=>session.ViewLocker(),
            CommandKind.LockerDeposit=>session.DepositLocker(OpenedLocker!.Value.X,OpenedLocker.Value.Y,command.Item!,command.Amount),
            _=>session.WithdrawLocker(OpenedLocker!.Value.X,OpenedLocker.Value.Y,command.Item!,command.Amount)};
        lockerAction.MarkSent(NowMilliseconds);return true;
    }
    private bool ApplyLocker(ReadOnlySpan<byte> packet)
    {
        LockerWire=(packet[0],packet.Length,packet[..Math.Min(packet.Length,256)].ToArray());LockerWireRevision++;
        if(!lockerAction.Sent)return false;
        try
        {
            // Current raw26/64 (domain31/241): a refused transfer, not a missing result.
            if(packet[0]==31 && LockerTransactionPending)
            {
                if(packet.Length!=3)return false;
                var reason=EoWire.Number(packet.Slice(2,1));
                if(reason is not (0 or 1))return false;
                var message=reason==0?"Your locker has no free slots.":"Your locker is at full capacity.";
                FinishLocker(message,WorldActionOutcome.Rejected);LockerIssue=message;return true;
            }
            if(packet[0] is 36 or 38 && LockerOpeningPending)
            {
                var listing=WorldLocker.ParseOpen(packet);
                if(packet[0]==36 && lockerOpening is {} target && listing.X==target.X && listing.Y==target.Y)
                {if(!lockerDismissed)OpenedLocker=target;}
                else if(packet[0]!=38 || !lockerViewing)return false;
                Locker=listing;
                if(Inventory is {} bag)Inventory=bag with {Weight=listing.Weight,Capacity=listing.Capacity,WeightConfirmed=true};
                FinishLocker(OpenedLocker is null?"Locker contents · read only":"Locker opened.");LockerIssue=null;return true;
            }
            if(!LockerTransactionPending || pendingLockerItem is not {} item || Inventory is not {} contents || Locker is not {} vault)return false;
            int owned,stored,weight,capacity;var accepted=pendingLockerAmount;IReadOnlyList<LockerEntry> entries;
            if(packet[0]==2 && !pendingLockerWithdrawal)
            {
                var value=WorldLocker.ParseDeposit(packet);if(value.Item!=item)return false;
                owned=value.Remaining;entries=value.Entries;weight=value.Weight;capacity=value.Capacity;
                stored=entries.FirstOrDefault(e=>e.Descriptor==item)?.Amount??0;
                accepted=WorldTransferReconciliation.Accepted(pendingLockerInventoryAmount,pendingLockerStoredAmount,owned,stored,pendingLockerAmount,false,allowPartial:true);
            }
            else if(packet[0]==42 && pendingLockerWithdrawal)
            {
                var value=WorldLocker.ParseWithdraw(packet);if(value.Item!=item)return false;
                entries=value.Entries;weight=value.Weight;capacity=value.Capacity;
                owned=checked(pendingLockerInventoryAmount+value.Received);stored=entries.FirstOrDefault(e=>e.Descriptor==item)?.Amount??0;
                accepted=WorldTransferReconciliation.Accepted(pendingLockerInventoryAmount,pendingLockerStoredAmount,owned,stored,pendingLockerAmount,true);
            }
            else return false;
            var current=contents.Entries.FirstOrDefault(e=>e.Descriptor==item)?.Amount??0;
            if(InventoryUnsupported || current!=pendingLockerInventoryAmount && current!=owned)throw new InvalidDataException("Inventory changed during transfer.");
            var next=current==0 && owned>0?contents.Add(item,owned,weight,capacity):contents.SetAmount(new(item,owned,weight)) with {Capacity=capacity};
            Inventory=next;Locker=vault with {Weight=weight,Capacity=capacity,Entries=entries};
            FinishLocker(pendingLockerWithdrawal?"Withdrawal complete.":accepted<pendingLockerAmount?$"Deposited {accepted} of {pendingLockerAmount}.":"Deposit complete.");LockerIssue=null;return true;
        }
        catch(Exception error) when(error is InvalidDataException or OverflowException){FailLocker("Locker response could not be verified.");return true;}
    }
    private bool ExpireLocker(long now)
    {
        if(lockerAction.IsDue(now)){FailLocker("No response from the locker. Close and try again.");return true;}
        if((LockerBusy || OpenedLocker is not null) && (CutsceneInputLocked || Player is not {Hp:>0,Downed:false} || OpenedLocker is not null && !NearOpenedLocker))
        {InterruptLocker();return true;}
        return false;
    }
    private void InterruptLocker()
    {
        var ambiguous=LockerTransactionPending && lockerAction.Sent;
        if(ambiguous)InventoryUnsupported=true;
        FinishLocker(ambiguous?"Transfer not confirmed. Reconnect before changing items.":"Locker closed.");lockerGeneration++;OpenedLocker=null;Locker=null;lockerDismissed=true;
    }
}
