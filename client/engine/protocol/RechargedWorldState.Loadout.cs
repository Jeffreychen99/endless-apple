namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    private int? requestedLoadout;
    private WorldEquipment? loadoutBaseline;
    private int loadoutScene;
    private bool loadoutSent;
    private long loadoutDeadline;
    internal bool LoadoutPending=>requestedLoadout is not null;
    public string? LoadoutStatus {get;private set;}
    private bool LoadoutReady=>LoadoutBaseReady && !BankPending && !Harvest.Pending && !DropPending &&
        !TradeBusy && !SkillLearningPending && !HumanVerificationRequired;

    public bool RequestLoadout(int mode)
    {
        if(mode is <0 or >1 || LoadoutPending || !LoadoutReady || Equipment is not {} equipped ||
            equipped.Mode==mode || Paperdoll?.PlayerId!=playerId)return false;
        if(!moves.Writer.TryWrite(new(CommandKind.SwitchLoadout,mode,Generation:SceneRevision)))return false;
        requestedLoadout=mode;loadoutBaseline=equipped;loadoutScene=SceneRevision;
        loadoutSent=false;loadoutDeadline=NowMilliseconds+10000;
        LoadoutStatus=$"Switching to loadout {mode+1}…";return true;
    }
    private byte[]? DispatchLoadout(WorldCommand command,RechargedSession session)
    {
        if(requestedLoadout!=command.Value || loadoutSent)return null;
        if(session.WireVersion!=RechargedWireVersion.Current0459 || !LoadoutReady || command.Generation!=SceneRevision ||
            !ReferenceEquals(loadoutBaseline,Equipment) || Paperdoll?.PlayerId!=playerId)
        {EndLoadout("Equipment or scene changed. Open your Paperdoll and try again.");return null;}
        loadoutSent=true;
        return session.SwitchOwnLoadout(playerId,command.Value);
    }
    private bool ApplyLoadout(ReadOnlySpan<byte> packet)
    {
        // 0.4.59 5a208c: owner short, loadout char, 15 ten-byte gear descriptors.
        // We request the full page each time and never speculate from a cached page.
        if(!loadoutSent || requestedLoadout is not {} mode)return false;
        if(packet.Length<5 || EoWire.Number(packet.Slice(2,2))!=playerId || EoWire.Number(packet.Slice(4,1))!=mode)return false;
        if(packet.Length!=155 || SceneRevision!=loadoutScene || Equipment is not {} current ||
            current.CosmeticDescriptors is not {Count:8})
        {EndLoadout("Loadout reply incomplete. Reconnect to refresh your equipment.");return true;}
        try
        {
            var descriptors=new ItemDescriptor[15];
            for(var i=0;i<descriptors.Length;i++)descriptors[i]=ItemDescriptor.Parse(packet.Slice(5+i*10,10));
            Equipment=current with {Mode=mode,Slots=Array.AsReadOnly(descriptors.Select(d=>d.ItemId).ToArray()),SlotDescriptors=Array.AsReadOnly(descriptors)};
            if(Paperdoll?.PlayerId==playerId)Paperdoll=Paperdoll with {Equipment=Equipment};
            loadoutSent=false;
            EndLoadout($"Loadout {mode+1} equipped.");
        }
        catch(InvalidDataException){EndLoadout("Unsupported loadout reply. Reconnect to refresh your equipment.");}
        return true;
    }
    private void EndLoadout(string message)
    {
        if(loadoutSent && ReferenceEquals(Equipment,loadoutBaseline))
        {
            Equipment=null;
            if(Paperdoll?.PlayerId==playerId)Paperdoll=null;
        }
        requestedLoadout=null;loadoutBaseline=null;loadoutSent=false;LoadoutStatus=message;
    }
}
public sealed partial class RechargedSession
{
    internal byte[] SwitchOwnLoadout(int owner,int mode)
    {
        if(wireVersion!=RechargedWireVersion.Current0459 || owner<=0 || mode is <0 or >1)
            throw new ArgumentOutOfRangeException(nameof(mode));
        // 4ffc9c + 679e21: send the short owner, the selected zero-based
        // loadout and char 1 to request its descriptors (raw 31/53).
        return Packet(40,227,[..EoWire.Number(owner,2),..EoWire.Number(mode,1),..EoWire.Number(1,1)]);
    }
}
