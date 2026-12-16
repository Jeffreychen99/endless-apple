namespace Endless.Apple.Protocol;

public readonly record struct MapSpawnPoint(int Id,int X,int Y);
public sealed record WorldSpawnRegistration(MapSpawnPoint Point,string Name,bool IsCurrent,int Fee,int Kind=1)
{
    public bool NewlyDiscovered {get;init;}

    internal static WorldSpawnRegistration Parse(MapSpawnPoint point,ReadOnlySpan<byte> data)
    {
        if(data.Length<9 || EoWire.Number(data.Slice(2,2))!=point.Id)
            throw new InvalidDataException("Invalid spawnpoint offer.");
        var current=EoWire.Number(data.Slice(4,1));
        if(current>1)throw new InvalidDataException("Invalid spawnpoint state.");
        return new(point,WorldChat.Text(data[8..],256),current==1,EoWire.Number(data.Slice(5,3)),EoWire.Number(data.Slice(1,1)))
            {NewlyDiscovered=EoWire.Number(data[..1])==0};
    }
}

public sealed partial class RechargedSession
{
    internal byte[] SpawnRegistrationPacket(int id,bool commit)=>Packet(commit?(byte)14:(byte)7,WorldInn.Family,EoWire.Number(id,2));
}

public sealed partial class RechargedWorldState
{
    public Func<MapSpawnPoint?>? SpawnPointOnMap {private get;set;}
    public WorldSpawnRegistration? SpawnRegistration {get;private set;}
    public string? SpawnRegistrationNotice {get;private set;}
    public bool SpawnRegistrationPending=>spawnRequest is not null;
    private (WorldCommand Command,MapSpawnPoint Point,int X,int Y,WorldSpawnRegistration? Commit)? spawnRequest;
    private bool spawnSent,spawnTimedOut;
    private long spawnDeadline;
    private (int Scene,int X,int Y) spawnOfferContext;
    private bool SpawnRegistrationSpending=>spawnRequest?.Commit is not null && !spawnTimedOut;
    private bool AtSpawnContext(MapSpawnPoint point,int scene,int x,int y)=>SceneRevision==scene &&
        SpawnPointOnMap?.Invoke()==point && !HumanVerificationRequired && !TransitionPending &&
        Player is {Hp:>0,Downed:false,Sitting:false} p && p.X==x && p.Y==y;

    public bool RequestSpawnRegistration(MapSpawnPoint point)
    {
        if(worldWireVersion!=RechargedWireVersion.Current0459 || point.Id is <=0 or >=253*253 ||
            Player is not {} p || !AtSpawnContext(point,SceneRevision,p.X,p.Y) ||
            !QueueSpawnRegistration(point,null,p))return false;
        SpawnRegistration=null;return true;
    }
    public bool CanRegisterSpawn(WorldSpawnRegistration offer)=>ReferenceEquals(offer,SpawnRegistration) &&
        AtSpawnContext(offer.Point,spawnOfferContext.Scene,spawnOfferContext.X,spawnOfferContext.Y) && !offer.IsCurrent && !InventoryUnsupported && Inventory is {} bag &&
        (bag.Entries.FirstOrDefault(i=>i.ItemId==1)?.Amount??0)>=offer.Fee;
    public bool RegisterSpawn(WorldSpawnRegistration offer)
    {
        if(!CanRegisterSpawn(offer) || Player is not {} p ||
            !AtSpawnContext(offer.Point,SceneRevision,p.X,p.Y))return false;
        return QueueSpawnRegistration(offer.Point,offer,p);
    }
    private bool QueueSpawnRegistration(MapSpawnPoint point,WorldSpawnRegistration? commit,WorldActor player)
    {
        if(!TransferBaseReady || InventoryTransferBusy || SpawnRegistrationPending)return false;
        var command=new WorldCommand(CommandKind.SpawnRegistration,point.Id,Generation:SceneRevision);
        if(!moves.Writer.TryWrite(command))return false;
        spawnRequest=(command,point,player.X,player.Y,commit);
        spawnSent=spawnTimedOut=false;spawnDeadline=NowMilliseconds+10000;
        SpawnRegistrationNotice=null;CancelMovementIntent();return true;
    }
    public void CloseSpawnRegistration()
    {
        SpawnRegistration=null;
        if(!spawnSent)spawnRequest=null;
    }
    private void ResetSpawnRegistration()
    {
        spawnRequest=null;spawnSent=spawnTimedOut=false;SpawnRegistration=null;SpawnRegistrationNotice=null;
    }
    private bool ExpireSpawnRegistration()
    {
        bool closed=false;
        if(SpawnRegistration is {} offer && !AtSpawnContext(offer.Point,spawnOfferContext.Scene,spawnOfferContext.X,spawnOfferContext.Y))
        {CloseSpawnRegistration();closed=true;}
        if(spawnRequest is not {} r || spawnTimedOut || NowMilliseconds<spawnDeadline)return closed;
        SpawnRegistration=null;
        if(!spawnSent || r.Commit is null)spawnRequest=null;
        else
        {
            spawnTimedOut=true;
            if(r.Commit.Fee>0)
            {
                inventoryBaselineInvalid=true;
                InventoryIssue="Spawnpoint payment unconfirmed. Reconnect before spending.";
            }
        }
        SpawnRegistrationNotice=spawnTimedOut?"Registration was not confirmed. Reconnect before trying again.":"The spawnpoint did not reply.";
        return true;
    }
    private byte[]? DispatchSpawnRegistration(WorldCommand cmd,RechargedSession session)
    {
        if(spawnRequest is not {} r || r.Command!=cmd || spawnSent)return null;
        if(!TransferBaseReady || !AtSpawnContext(r.Point,cmd.Generation,r.X,r.Y) ||
            r.Commit is {} offer && !CanRegisterSpawn(offer)){CloseSpawnRegistration();return null;}
        spawnSent=true;spawnDeadline=NowMilliseconds+10000;
        return session.SpawnRegistrationPacket(r.Point.Id,r.Commit is not null);
    }
    private bool ReceiveSpawnRegistration(byte action,ReadOnlySpan<byte> data)
    {
        if(!spawnSent || spawnRequest is not {} r || action!=(r.Commit is null?8:14))return false;
        try
        {
            if(r.Commit is null)
            {
                if(AtSpawnContext(r.Point,r.Command.Generation,r.X,r.Y))
                {
                    SpawnRegistration=WorldSpawnRegistration.Parse(r.Point,data);
                    spawnOfferContext=(r.Command.Generation,r.X,r.Y);
                }
            }
            else
            {
                if(data.Length<8)return false;
                int wallet=EoWire.Number(data.Slice(4,4));
                // A late reply may predate newer wallet updates after the lock expired.
                if(!spawnTimedOut && !InventoryUnsupported)Inventory=Inventory?.WithEons(wallet);
                if(ReferenceEquals(r.Commit,SpawnRegistration))SpawnRegistration=r.Commit with {IsCurrent=true,NewlyDiscovered=false};
                SpawnRegistrationNotice=$"Registered {r.Commit.Name} as your respawn location.";
            }
        }
        catch(InvalidDataException)
        {
            if(r.Commit is not null)return false;
            SpawnRegistrationNotice="Could not read the spawnpoint offer.";
        }
        spawnRequest=null;spawnSent=spawnTimedOut=false;return true;
    }
}
