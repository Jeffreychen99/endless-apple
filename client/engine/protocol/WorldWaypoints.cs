namespace Endless.Apple.Protocol;

public sealed record Waypoint(int Id,int Map,int State,int UnlockCost,int TravelCost)
{
    public bool Unlocked=>State>=3;
    public int Cost=>Unlocked?TravelCost:UnlockCost;
}
public sealed record WaypointDirectory(int Kind,IReadOnlyList<Waypoint> Rows)
{
    internal static WaypointDirectory Parse(ReadOnlySpan<byte> body)
    {
        var r=new EoSpanReader(body);
        int mode=r.ReadNumber(1);
        if(r.Remaining%6!=0 || r.Remaining/6>252)throw new InvalidDataException("Invalid waypoint list.");
        var rows=new List<Waypoint>();
        while(r.Remaining>0)
        {
            int id=r.ReadNumber(1),map=r.ReadNumber(2),unlock=r.ReadNumber(1),travel=r.ReadNumber(1),state=r.ReadNumber(1);
            rows.Add(new(id,map,state,unlock,travel));
        }
        return new(mode,rows.AsReadOnly());
    }
}
public sealed partial class RechargedSession
{
    internal byte[] ReadWaypoints()=>Packet(38,221,EoWire.Number(0,1));
    internal byte[] UseWaypoint(Waypoint point)=>Packet(point.Unlocked?(byte)35:(byte)34,221,EoWire.Number(point.Id,1));
}
public sealed partial class RechargedWorldState
{
    public const int WaystoneId=2250;
    public WaypointDirectory? Waypoints {get;private set;}
    public Func<bool>? MapBlocksFastTravel {private get;set;}
    public string? WaypointStatus {get;private set;}
    public int Waystones=>Inventory?.Entries.FirstOrDefault(i=>i.ItemId==WaystoneId)?.Amount??0;
    private readonly PendingWorldAction<WorldCommand> waypointAction=new();
    private Waypoint? chosenWaypoint;
    public bool WaypointPending=>waypointAction.Command is not null;
    private bool WaypointSpending=>chosenWaypoint is not null;
    public bool OpenWaypoints()=>QueueWaypoint(null);
    public bool ChooseWaypoint(Waypoint row)=>Waypoints?.Rows.Any(p=>ReferenceEquals(p,row))==true && !WaypointPending &&
        TransferReady && !TradeBusy && !DropPending && row.Cost<=Waystones &&
        (!row.Unlocked || MapBlocksFastTravel?.Invoke()==false) && QueueWaypoint(row);
    private bool QueueWaypoint(Waypoint? row)
    {
        if(worldWireVersion!=RechargedWireVersion.Current0459 || !Entered || TransitionPending || HumanVerificationRequired || CutsceneInputLocked || WaypointPending)return false;
        var cmd=new WorldCommand(CommandKind.Waypoint,row?.Id??-1,Generation:SceneRevision);
        if(!moves.Writer.TryWrite(cmd))return false;
        waypointAction.Begin(cmd,NowMilliseconds);chosenWaypoint=row;
        WaypointStatus=row is null?"Loading waypoints…":"Waiting for the server…";return true;
    }
    private byte[]? DispatchWaypoint(WorldCommand cmd,RechargedSession session)
    {
        if(cmd!=waypointAction.Command || waypointAction.Sent)return null;
        if(cmd.Generation!=SceneRevision || TransitionPending || HumanVerificationRequired || CutsceneInputLocked ||
            chosenWaypoint is {} point && (Waypoints?.Rows.Any(w=>ReferenceEquals(w,point))!=true || InventoryUnsupported ||
                point.Cost>Waystones || point.Unlocked && (MapBlocksFastTravel?.Invoke()!=false || Player is not {Hp:>0,Downed:false})))
        {EndWaypoint("Waypoint selection expired.");return null;}
        waypointAction.MarkSent(NowMilliseconds);
        return chosenWaypoint is {} row?session.UseWaypoint(row):session.ReadWaypoints();
    }
    private void EndWaypoint(string? status){waypointAction.Clear();chosenWaypoint=null;WaypointStatus=status;}
    public void CloseWaypoints()
    {
        Waypoints=null;
        if(!waypointAction.Sent || !WaypointSpending)EndWaypoint(null);
    }
    private bool ExpireWaypoints()
    {
        if(!waypointAction.IsDue(NowMilliseconds))return false;
        if(waypointAction.Sent && WaypointSpending)
        {inventoryBaselineInvalid=true;InventoryIssue="Waystone payment unconfirmed. Refresh inventory before spending.";}
        EndWaypoint("Waypoint reply delayed.");return true;
    }
    private bool ReceiveWaypoints(byte action,ReadOnlySpan<byte> bytes)
    {
        try
        {
            if(action==38)
            {
                if(!waypointAction.Sent || chosenWaypoint is not null || waypointAction.Command?.Generation!=SceneRevision)return false;
                Waypoints=WaypointDirectory.Parse(bytes);EndWaypoint(null);return true;
            }
            var r=new EoSpanReader(bytes);int id=r.ReadNumber(1),map=r.ReadNumber(2),spent=r.ReadNumber(3),left=r.ReadNumber(3);r.EnsureEnd();
            if(InventoryBaselineAvailable() && Inventory!.Entries.FirstOrDefault(i=>i.ItemId==WaystoneId)?.Descriptor is {} item)
                Inventory=Inventory.SetAmount(new(item,left,Inventory.Weight)) with {WeightConfirmed=Inventory.WeightConfirmed};
            if(waypointAction.Sent && chosenWaypoint is {} requested && requested.Id==id && requested.Map==map && requested.Unlocked==(action==35))
            {
                if(action==34 && Waypoints is {} list)
                    Waypoints=list with {Rows=Array.AsReadOnly(list.Rows.Select(p=>p.Id==id?p with {State=3}:p).ToArray())};
                if(action==35)Waypoints=null;
                string note=action==34?$"Waypoint unlocked for {spent} waystones.":$"Fast travel confirmed for {spent} waystones.";
                EndWaypoint(note);AddChat(new(++chatId,WorldChatChannel.System,"Waypoints",note));
            }
            return true;
        }
        catch(InvalidDataException)
        {
            if(waypointAction.Sent && !WaypointSpending)EndWaypoint("Could not read the waypoint list.");
            return false;
        }
    }
}
