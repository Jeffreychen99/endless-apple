namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    private StatAllocation? trainingAllocation;
    private WorldCommand? pendingTraining;
    private int nextTrainingRequest;
    private WorldAttributes? trainingAttributes;
    private WorldPointBalances? trainingPoints;
    private bool trainingSent,trainingAttributesSeen,trainingPointsSeen;
    private long trainingDeadline;
    public bool StatSpendPending=>trainingAllocation is not null;
    public bool StatSpendUnconfirmed {get;private set;}
    public string? StatSpendStatus {get;private set;}

    private bool TrainingAvailable=>!InventoryTransferBusy && Entered && !CutsceneInputLocked && !TransitionPending
        && !EquipmentPending && !ItemUsePending && !ShopPending && !shopTradeInFlight && !LockerTransactionPending
        && !Harvest.Pending && !travelQueued && Player is {Hp:>0,Downed:false} && Points is {StatPoints:>0}
        && Attributes is not null && AttributeIssue is null && ProgressionIssue is null;
    private bool TrainingReady=>!MovePending && TrainingAvailable;
    // A walking acknowledgement gates dispatch, not the availability indicator.
    public bool CanOfferStatPoint(CharacterAttribute stat)=>!StatSpendPending && TrainingAvailable && Enum.IsDefined(stat)
        && WorldStatTraining.Value(Attributes!,stat)<64008;
    public bool CanSpendStatPoint(CharacterAttribute stat)=>!MovePending && CanOfferStatPoint(stat);
    public bool RequestStatPoint(CharacterAttribute stat)=>CanSpendStatPoint(stat) && RequestStatAllocation(StatAllocation.Single(stat));
    public bool CanSpendStatAllocation(StatAllocation allocation)
    {
        if(StatSpendPending || !TrainingReady || allocation.Total>Points!.StatPoints)return false;
        foreach(var stat in WorldStatTraining.WireOrder)
            if(WorldStatTraining.Value(Attributes!,stat)+allocation[stat]>64008)return false;
        return true;
    }
    public bool RequestStatAllocation(StatAllocation allocation)
    {
        if(!CanSpendStatAllocation(allocation))return false;
        CancelMovementIntent();
        var command=new WorldCommand(CommandKind.StatPoint,++nextTrainingRequest,Generation:SceneRevision);
        if(!moves.Writer.TryWrite(command))return false;
        pendingTraining=command;trainingAllocation=allocation;trainingAttributes=Attributes;trainingPoints=Points;
        trainingSent=trainingAttributesSeen=trainingPointsSeen=StatSpendUnconfirmed=false;
        trainingDeadline=NowMilliseconds+10000;StatSpendStatus="Training…";return true;
    }
    private void ObserveTraining(bool attributes=false,bool points=false)
    {
        if(!trainingSent || trainingAllocation is not {} allocation || trainingAttributes is null || trainingPoints is null)return;
        trainingAttributesSeen|=attributes;trainingPointsSeen|=points;
        if(!trainingAttributesSeen || !trainingPointsSeen || Attributes is null || Points is null)return;
        if(Points.StatPoints!=trainingPoints.StatPoints-allocation.Total)return;
        foreach(var s in WorldStatTraining.WireOrder)
            if(WorldStatTraining.Value(Attributes,s)!=WorldStatTraining.Value(trainingAttributes,s)+allocation[s])return;
        pendingTraining=null;trainingAllocation=null;trainingAttributes=null;trainingPoints=null;trainingDeadline=0;
        StatSpendUnconfirmed=false;StatSpendStatus=allocation.Total==1?Enum.GetValues<CharacterAttribute>().First(s=>allocation[s]>0).IncreaseMessage():"Attributes increased.";
    }
    private bool ExpireTraining(long now)
    {
        if(!StatSpendPending || trainingDeadline==0 || now<trainingDeadline)return false;
        trainingDeadline=0;
        if(!trainingSent)
        {pendingTraining=null;trainingAllocation=null;StatSpendStatus="Training canceled. Try again when ready.";}
        else
        {StatSpendUnconfirmed=true;StatSpendStatus="Training unconfirmed. Reconnect before spending more points.";}
        return true;
    }
    private void InterruptTraining()
    {
        if(StatSpendPending)ExpireTraining(long.MaxValue);
    }
}
