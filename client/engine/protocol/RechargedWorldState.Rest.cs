namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    private long postureDeadline;
    public Func<int,int,int,int,bool>? CanSitOnChair {get;set;}
    private (int X,int Y)? pendingChair;
    private int? playerStamina,playerMaxStamina;
    public bool PosturePending => postureDeadline>0;
    public string? PostureStatus {get;private set;}
    public bool CanChangePosture => !HumanVerificationRequired && !InventoryTransferBusy && Entered && !CutsceneInputLocked && !ItemUsePending && !TransitionPending && !MovePending && !EquipmentPending
        && !PosturePending && Player is {Hp:>0,Downed:false};
    private bool ExpirePosture()
    {
        if(!PosturePending || NowMilliseconds<postureDeadline)return false;
        postureDeadline=0;pendingChair=null;PostureStatus="Posture not confirmed. Try again.";return true;
    }
    public bool RequestSit(bool sitting,bool reconcile=false)
    {
        if(!CanChangePosture || Player is not {} p || !reconcile && p.Sitting==sitting)return false;
        pendingChair=null;CancelMovementIntent();Harvest.Cancel();
        if(!moves.Writer.TryWrite(new(CommandKind.Posture,sitting?1:0,Generation:SceneRevision)))return false;
        postureDeadline=NowMilliseconds+5000;PostureStatus=sitting?"Sitting down…":"Standing up…";return true;
    }
    public bool RequestChairSit(int x,int y)
    {
        if(!CanChangePosture || Player is not {Sitting:false} p || x is <0 or >249 || y is <0 or >249
            || IsOccupied(x,y) || CanSitOnChair?.Invoke(p.X,p.Y,x,y)!=true)return false;
        CancelMovementIntent();Harvest.Cancel();
        if(!moves.Writer.TryWrite(new(CommandKind.Posture,1,Generation:SceneRevision)))return false;
        pendingChair=(x,y);postureDeadline=NowMilliseconds+5000;PostureStatus="Sitting down…";return true;
    }
    private bool ApplyPosture(ReadOnlySpan<byte> packet)
    {
        var sitting=packet[0] is 2 or 21;
        // The desktop handler reads the positional prefix; current replies may
        // include one additional presentation byte, which is not a direction.
        if(packet.Length==(sitting?8:7))packet=packet[..^1];
        if(packet.Length!=(sitting?7:6))return false;
        var id=packet[0] is 2 or 37?playerId:EoWire.Number(packet.Slice(2,2));
        var x=EoWire.Number(packet.Slice(4,1));var y=EoWire.Number(packet.Slice(5,1));
        var direction=sitting?EoWire.Number(packet.Slice(6,1)):0;
        if(x>249 || y>249 || direction>3)throw new InvalidDataException("Invalid posture position.");
        if(!actors.TryGetValue(id,out var actor))return false;
        actors[id]=actor with {X=x,Y=y,Direction=sitting?direction:actor.Direction,Sitting=sitting,Fishing=sitting?actor.Fishing:null,ChairSitting=sitting && packet[1]==211,AttackStartedMilliseconds=null,CastStartedMilliseconds=null};
        if(id==playerId && actor.Sitting!=sitting)Sound(13);
        if(id==playerId){if(!sitting){ClearFishingRequest();FishingStatus=null;}postureDeadline=0;pendingChair=null;PostureStatus=null;CancelMovementIntent();Harvest.Cancel();}
        return true;
    }
    private bool ApplyRecovery(ReadOnlySpan<byte> packet)
    {
        // Official 0.4.58 0x50dcd9..0x50de98: absolute HP3, TP3, SP2.
        if(packet.Length!=10)throw new InvalidDataException("Unsupported recovery update.");
        var hp=EoWire.Number(packet.Slice(2,3));var tp=EoWire.Number(packet.Slice(5,3));
        var stamina=EoWire.Number(packet.Slice(8,2));
        playerStamina=stamina;
        if(Player is not {} actor)return true;
        actors[playerId]=actor with {Hp=hp,Tp=tp,Stamina=stamina};return true;
    }
}
