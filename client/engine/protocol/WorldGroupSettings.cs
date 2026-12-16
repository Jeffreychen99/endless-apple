namespace Endless.Apple.Protocol;

public sealed record GroupModes(bool LeaderInvites,bool SharedDrops,bool ShareLocation);
public sealed record GroupSettings(string Name,GroupModes Modes,bool Leader,int Changes,int Limit)
{
    public bool CanEditGroup=>Leader && Changes<Limit;
    internal static GroupSettings Parse(ReadOnlySpan<byte> bytes)
    {
        var r=new EoSpanReader(bytes);
        int changes=r.ReadNumber(1),limit=r.ReadNumber(1);
        bool Flag(ref EoSpanReader input)=>input.ReadNumber(1) switch{0=>false,1=>true,_=>throw new InvalidDataException("Invalid group option.")};
        var modes=new GroupModes(Flag(ref r),Flag(ref r),Flag(ref r));
        bool leader=Flag(ref r);
        string name=r.Remaining>0?WorldChat.Text(r.ReadBytes(r.Remaining),32):"";
        return new(name,modes,leader,changes,limit);
    }
}
public sealed partial class RechargedSession
{
    internal byte[] GroupOptions(GroupModes? modes)=>modes is null?Packet(7,225,EoWire.Number(1,1)):
        Packet(240,225,[..EoWire.Number(modes.LeaderInvites?1:0,1),..EoWire.Number(modes.SharedDrops?1:0,1),..EoWire.Number(modes.ShareLocation?1:0,1)]);
}
public sealed partial class RechargedWorldState
{
    private readonly PendingWorldAction<WorldCommand> groupSettingsAction=new();
    private int groupSettingsMembership;
    private GroupModes? proposedGroupModes;
    public GroupSettings? GroupOptions {get;private set;}
    public bool GroupSettingsPending=>groupSettingsAction.Command is not null;
    public string? GroupSettingsStatus {get;private set;}
    public bool OpenGroupSettings()=>QueueGroupModes(null);
    public bool SaveGroupSettings(GroupSettings current,GroupModes modes)
    {
        if(!ReferenceEquals(current,GroupOptions) || modes==current.Modes ||
            !current.CanEditGroup && (modes.LeaderInvites!=current.Modes.LeaderInvites || modes.SharedDrops!=current.Modes.SharedDrops))return false;
        return QueueGroupModes(modes);
    }
    private bool QueueGroupModes(GroupModes? modes)
    {
        if(worldWireVersion!=RechargedWireVersion.Current0459 || !PartyReady || !Entered || TransitionPending || HumanVerificationRequired || GroupSettingsPending)return false;
        var cmd=new WorldCommand(CommandKind.GroupSettings,modes is null?0:1,Generation:SceneRevision);
        if(!moves.Writer.TryWrite(cmd))return false;
        groupSettingsAction.Begin(cmd,NowMilliseconds);proposedGroupModes=modes;groupSettingsMembership=partyGeneration;
        GroupSettingsStatus=modes is null?"Loading group settings…":"Saving group settings…";return true;
    }
    private async Task DispatchGroupSettings(WorldCommand cmd,RechargedSession session,Stream stream,CancellationToken token)
    {
        if(cmd!=groupSettingsAction.Command || groupSettingsAction.Sent)return;
        if(cmd.Generation!=SceneRevision || groupSettingsMembership!=partyGeneration || !PartyReady || HumanVerificationRequired || TransitionPending)
        {CloseGroupSettings();return;}
        groupSettingsAction.MarkSent(NowMilliseconds);
        if(proposedGroupModes is {} modes)await stream.WriteAsync(session.GroupOptions(modes),token);
        await stream.WriteAsync(session.GroupOptions(null),token);
    }
    private bool ReceiveGroupSettings(ReadOnlySpan<byte> bytes)
    {
        if(!PartyReady || !groupSettingsAction.Sent || groupSettingsMembership!=partyGeneration)return false;
        try
        {
            var result=GroupSettings.Parse(bytes);
            GroupOptions=result;
            GroupSettingsStatus=proposedGroupModes is null?null:result.Modes==proposedGroupModes?"Group settings updated.":"The server kept different group settings.";
            proposedGroupModes=null;groupSettingsAction.Clear();return true;
        }
        catch(InvalidDataException){groupSettingsAction.Clear();proposedGroupModes=null;GroupSettingsStatus="Invalid group settings reply.";return true;}
    }
    public void CloseGroupSettings(){GroupOptions=null;groupSettingsAction.Clear();proposedGroupModes=null;GroupSettingsStatus=null;}
    private bool CheckGroupSettings()
    {
        if(GroupSettingsPending && groupSettingsAction.IsDue(NowMilliseconds))
        {groupSettingsAction.Clear();proposedGroupModes=null;GroupOptions=null;GroupSettingsStatus="Group settings unconfirmed. Reopen to refresh.";return true;}
        if((GroupOptions is not null || GroupSettingsPending) && (!PartyReady || partyGeneration!=groupSettingsMembership))
        {CloseGroupSettings();return true;}
        return false;
    }
}
