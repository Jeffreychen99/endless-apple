namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    public Func<WorldActor,bool>? FishingRodEquipped {get;set;}
    public Func<int,int,bool>? FishingTile {get;set;}
    public string? FishingStatus {get;private set;}
    public WorldFishingCatch? FishingCatch {get;private set;}
    private WorldCommand? fishingCommand;
    private long fishingDeadline;
    private bool fishingSent,fishingUncertain;
    private WorldSkills? fishingRoster;
    private WorldSkillUse? fishingDefinition;
    public bool FishingPending=>fishingCommand is not null;

    private bool CanStartFishing=>Player is {Hp:>0,Downed:false,Sitting:false,Fishing:null} player &&
        FishingRodEquipped?.Invoke(player)==true && FishingTile?.Invoke(player.X,player.Y)==true &&
        !FishingPending && !fishingUncertain;

    private bool BeginFishing(int skill)
    {
        if(!CanStartFishing || Player is not {} player)return false;
        var command=new WorldCommand(CommandKind.Fishing,skill,Generation:SceneRevision);
        if(!moves.Writer.TryWrite(command))return false;
        fishingCommand=command;fishingRoster=Skills;fishingDefinition=SkillDefinition(skill);fishingSent=false;fishingDeadline=NowMilliseconds+10000;
        FishingStatus="Casting the fishing line…";FishingCatch=null;CancelMovementIntent();
        return true;
    }
    public bool CanReelFishing=>worldWireVersion==RechargedWireVersion.Current0459 && Entered && !TransitionPending && !CutsceneInputLocked &&
        !HumanVerificationRequired && !InventoryTransferBusy && !MovePending && !EquipmentPending && !ItemUsePending && !PosturePending &&
        !fishingUncertain && !FishingPending && Player is {Hp:>0,Downed:false,Sitting:true,Fishing:{} fishing} player &&
        fishing.CurrentEvent(NowMilliseconds)<2 && FishingRodEquipped?.Invoke(player)==true;
    public bool RequestFishingReel()
    {
        if(!CanReelFishing)return false;
        var command=new WorldCommand(CommandKind.Fishing,0,Generation:SceneRevision,Amount:1);
        if(!moves.Writer.TryWrite(command))return false;
        fishingCommand=command;fishingSent=false;fishingDeadline=NowMilliseconds+10000;
        FishingStatus="Reeling…";return true;
    }
    private byte[]? PrepareFishing(WorldCommand command,RechargedSession session)
    {
        if(fishingCommand!=command || fishingSent)return null;
        var valid=Entered && !TransitionPending && !CutsceneInputLocked && !HumanVerificationRequired && !EquipmentPending && !ItemUsePending && !PosturePending && command.Generation==SceneRevision &&
            Player is {Hp:>0,Downed:false} && !MovePending && !InventoryTransferBusy &&
            FishingRodEquipped?.Invoke(Player)==true &&
            (command.Amount==1?Player is {Sitting:true,Fishing:{} active} && active.CurrentEvent(NowMilliseconds)<2:
                Player is {Sitting:false,Fishing:null} && FishingTile?.Invoke(Player.X,Player.Y)==true && CanUseSkillForFishing(command.Value));
        if(!valid){ClearFishingRequest();FishingStatus="Fishing canceled.";return null;}
        if(command.Amount==1)SetFishingEvent(playerId,2,0,0);
        fishingSent=true;fishingDeadline=NowMilliseconds+10000;
        return command.Amount==1?session.ReelFishing():session.StartFishing(Player!.X,Player.Y);
    }
    private bool CanUseSkillForFishing(int skill)=>ReferenceEquals(Skills,fishingRoster) && !SkillsPending &&
        fishingDefinition==SkillDefinition(skill) && fishingDefinition?.Mode==WorldSkillUseMode.Fishing &&
        SkillResourceRestriction(skill) is null && Skills?.Entries.FirstOrDefault(s=>s.Id==skill) is {} learned &&
        Skills.Remaining(learned,NowMilliseconds)==0;
    private void ClearFishingRequest()
    {fishingCommand=null;fishingDeadline=0;fishingSent=false;fishingUncertain=false;fishingRoster=null;fishingDefinition=null;}
    private bool ExpireFishing(long now)
    {
        if(!FishingPending || fishingDeadline==0 || now<fishingDeadline)return false;
        fishingUncertain=fishingSent;fishingCommand=null;fishingDeadline=0;
        FishingStatus=fishingUncertain?"Fishing unconfirmed. Stand up or refresh before trying again.":"Fishing canceled.";
        return true;
    }
    private bool ApplyFishing(ReadOnlySpan<byte> packet)
    {
        if(worldWireVersion!=RechargedWireVersion.Current0459 || packet[1]!=238)return false;
        var body=packet[2..];var action=packet[0];
        try
        {
            switch(action)
            {
                case 2:
                    if(body.Length!=16)throw new InvalidDataException("Invalid fishing catch.");
                    var item=ItemDescriptor.Parse(body[..10]);var amount=EoWire.Number(body.Slice(10,3));
                    var weight=EoWire.Number(body.Slice(13,2));var lift=EoWire.Number(body.Slice(15,1));
                    WorldInventory? updated=null;
                    if(item.ItemId>0)
                    {
                        if(amount<=0)throw new InvalidDataException("Invalid fishing quantity.");
                        updated=Inventory?.Add(item,amount,weight,Inventory.Capacity);
                    }
                    if(updated is not null){Inventory=updated;FishingCatch=new(item,amount,weight);ReconcileCraft();ReconcileAuctionBuy();}
                    else if(item.ItemId>0)InventoryUnsupported=true;
                    SetFishingEvent(playerId,3,item.ItemId,lift);FishingSound(90,playerId);
                    ClearFishingRequest();
                    FishingStatus=item.ItemId>0?$"Caught {amount:N0} × {QuestItemName?.Invoke(item.ItemId)??"fish"}.":"Nothing was caught.";
                    return true;
                case 20: // raw15: another player's result
                    if(body.Length!=5)throw new InvalidDataException("Invalid nearby fishing result.");
                    var fisher=EoWire.Number(body[..2]);
                    SetFishingEvent(fisher,3,EoWire.Number(body.Slice(2,2)),EoWire.Number(body.Slice(4,1)));FishingSound(90,fisher);
                    return true;
                case 21: // raw16: nearby fishing posture
                case 36: // raw28: local fishing posture
                    if(body.Length!=5)throw new InvalidDataException("Invalid fishing posture.");
                    var id=action==36?playerId:EoWire.Number(body[..2]);
                    var x=EoWire.Number(body.Slice(2,1));var y=EoWire.Number(body.Slice(3,1));var direction=EoWire.Number(body.Slice(4,1));
                    if(x>249 || y>249 || direction>3)throw new InvalidDataException("Invalid fishing coordinates.");
                    if(actors.TryGetValue(id,out var actor))
                        actors[id]=actor with {X=x,Y=y,Direction=direction,Sitting=true,ChairSitting=false,Fishing=new(0,NowMilliseconds)};
                    if(id==playerId){FishingSound(13,id);ClearFishingRequest();FishingStatus="Fishing. Press Attack to reel; stand up to stop.";}
                    return true;
                case 46: // raw36: current reel result
                    if(body.Length!=3)throw new InvalidDataException("Invalid reel response.");
                    var parity=EoWire.Number(body[..1])+EoWire.Number(body.Slice(1,1))+EoWire.Number(body.Slice(2,1));
                    if((parity&1)!=0){SetFishingEvent(playerId,1,0,0);FishingSound(123,playerId);ClearFishingRequest();FishingStatus="The line slipped.";}
                    return true;
                case 22: // raw17: nearby reel
                    if(body.Length!=2)throw new InvalidDataException("Invalid nearby reel.");
                    var reeling=EoWire.Number(body);SetFishingEvent(reeling,1,0,0);FishingSound(123,reeling);return true;
                case 45: // raw35: overweight refusal
                case 37: // raw29: end fishing
                    if(body.Length!=(action==45?6:2))throw new InvalidDataException("Invalid fishing end.");
                    var ended=EoWire.Number(body[..2]);
                    if(action==45 && ended==playerId)
                    {
                        var currentWeight=EoWire.Number(body.Slice(2,2));var capacity=EoWire.Number(body.Slice(4,2));
                        if(Inventory is {} bag)Inventory=bag with {Weight=currentWeight,Capacity=capacity};
                    }
                    if(actors.TryGetValue(ended,out var stopped))actors[ended]=stopped with {Fishing=null};
                    if(ended==playerId){ClearFishingRequest();FishingStatus=action==45?"Too overweight to fish.":"Fishing ended.";}
                    return true;
            }
        }
        catch(Exception error)when(error is InvalidDataException or OverflowException)
        {
            if(action==2)InventoryUnsupported=true;
            FishingStatus="Fishing response unavailable. Refresh before continuing.";
        }
        return true;
    }
    private void FishingSound(int sound,int id)
    {
        if(controlSounds.Count<32 && Player is {} listener && actors.TryGetValue(id,out var actor))
            controlSounds.Enqueue(new(sound,WorldSoundCue.DistanceGain(actor.X,actor.Y,listener.X,listener.Y)){Bank=WorldSoundBank.Client,Frequency=sound==90?22000+Random.Shared.Next(4)*300:0});
    }
    private void SetFishingEvent(int id,int kind,int item,int lift)
    {
        if(actors.TryGetValue(id,out var actor) && actor.Fishing is not null)
            actors[id]=actor with {Fishing=new(kind,NowMilliseconds,item,lift)};
    }
}
