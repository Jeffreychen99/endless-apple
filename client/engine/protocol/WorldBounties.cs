namespace Endless.Apple.Protocol;

public sealed record BountyTarget(int Npc,int Category,int Killed,int Required,bool Claimed,int RewardValue,int RewardItem,int RewardAmount)
{
    public bool Ready=>!Claimed && Killed>=Required;
}
public sealed record BountyBoard(int ResetHours,int ResetMinutes,IReadOnlyList<BountyTarget> Targets)
{
    internal static BountyBoard Parse(ReadOnlySpan<byte> bytes)
    {
        var r=new EoSpanReader(bytes);
        int hours=r.ReadNumber(1),minutes=r.ReadNumber(1),count=r.ReadNumber(1);
        if(r.Remaining!=17*count)throw new InvalidDataException("Incomplete bounty board.");
        var targets=new BountyTarget[count];
        for(int i=0;i<count;i++)
            targets[i]=new(r.ReadNumber(2),r.ReadNumber(1),r.ReadNumber(2),r.ReadNumber(2),r.ReadNumber(1)>0,
                r.ReadNumber(4),r.ReadNumber(2),r.ReadNumber(3));
        return new(hours,minutes,Array.AsReadOnly(targets));
    }
}
public sealed partial class RechargedSession
{
    internal byte[] Bounties(int index)=>index<0?Packet(7,140,EoWire.Number(1,1)):Packet(42,140,EoWire.Number(index,1));
}
public sealed partial class RechargedWorldState
{
    public BountyBoard? Bounties {get;private set;}
    public string? BountyStatus {get;private set;}
    private WorldCommand? bountyRequest;
    private bool bountySent;
    private long bountyDeadline;
    public bool BountyPending=>bountyRequest is not null;
    private bool BountyClaimPending=>bountyRequest is {Value:>=0};
    public bool OpenBounties()=>QueueBounty(-1);
    public bool ClaimBounty(BountyBoard board,int index)=>ReferenceEquals(board,Bounties) && index>=0 && index<board.Targets.Count &&
        board.Targets[index].Ready && TransferReady && !TradeBusy && !DropPending && QueueBounty(index);
    private bool QueueBounty(int index)
    {
        if(worldWireVersion!=RechargedWireVersion.Current0459 || !Entered || TransitionPending || CutsceneInputLocked ||
            HumanVerificationRequired || BountyPending || Player is not {Hp:>0,Downed:false})return false;
        var command=new WorldCommand(CommandKind.Bounty,index,Generation:SceneRevision);
        if(!moves.Writer.TryWrite(command))return false;
        bountyRequest=command;bountySent=false;bountyDeadline=NowMilliseconds+10000;
        BountyStatus=index<0?"Loading bounties…":"Waiting for the bounty reward…";
        return true;
    }
    private byte[]? DispatchBounty(WorldCommand command,RechargedSession session)
    {
        if(command!=bountyRequest || bountySent)return null;
        if(command.Generation!=SceneRevision || TransitionPending || HumanVerificationRequired || CutsceneInputLocked ||
            Player is not {Hp:>0,Downed:false} || (command.Value>=0 && (Bounties is not {} board || command.Value>=board.Targets.Count || !board.Targets[command.Value].Ready)))
        {ClearBountyRequest("Bounty selection expired.");return null;}
        bountySent=true;return session.Bounties(command.Value);
    }
    private void ClearBountyRequest(string? status){bountyRequest=null;bountySent=false;bountyDeadline=0;BountyStatus=status;}
    public void CloseBounties()
    {
        Bounties=null;
        if(!bountySent || !BountyClaimPending)ClearBountyRequest(null);
    }
    private bool ExpireBounty()
    {
        if(bountyDeadline==0 || NowMilliseconds<bountyDeadline)return false;
        if(bountySent && BountyClaimPending)
        {bountyDeadline=0;BountyStatus="Reward unconfirmed. Reconnect to refresh your bounties.";}
        else ClearBountyRequest("The bounty board did not respond.");
        return true;
    }
    private bool ReceiveBounties(ReadOnlySpan<byte> packet)
    {
        if(packet[0]==7)
        {
            if(bountyRequest is not {Value:-1} || !bountySent)return false;
            try{Bounties=BountyBoard.Parse(packet[2..]);ClearBountyRequest(null);}
            catch(InvalidDataException){ClearBountyRequest("Could not read the bounty board.");}
            return true;
        }
        try
        {
            if(packet.Length!=20)throw new InvalidDataException("Incomplete bounty reward.");
            var r=new EoSpanReader(packet[2..]);
            var descriptor=ItemDescriptor.Parse(r.ReadBytes(10));
            int amount=r.ReadNumber(3),index=r.ReadNumber(1),weight=r.ReadNumber(2),capacity=r.ReadNumber(2);
            if(InventoryBaselineAvailable())
            {
                Inventory=Inventory!.Add(descriptor,amount,weight,capacity);
                LastItemAward=new(descriptor,amount,weight,capacity);
                ReconcileCraft();ReconcileAuctionBuy();ReconcileAuctionSelling();
            }
            if(Bounties is {} board && index<board.Targets.Count)
            {
                var targets=board.Targets.ToArray();
                targets[index]=targets[index] with {Claimed=true};
                Bounties=board with {Targets=Array.AsReadOnly(targets)};
            }
            if(bountySent && bountyRequest?.Value==index)ClearBountyRequest("Bounty reward received.");
        }
        catch(Exception error)when(error is InvalidDataException or OverflowException){return InvalidInventory(packet);}
        return true;
    }
}
