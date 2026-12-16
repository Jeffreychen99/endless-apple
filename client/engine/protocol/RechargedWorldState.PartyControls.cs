namespace Endless.Apple.Protocol;

public sealed record WorldPartyChoice(int Kind,int PlayerId,string Name,int Scene,int Membership);

public sealed partial class RechargedWorldState
{
    private sealed record PartyControl(int Kind,int PlayerId,string Name,int Scene,int Membership,int Generation,int MemberKey=-1);
    private PartyControl? partyControl;
    private bool partyControlSent;
    private string? partyControlOwnName;
    private long partyControlDeadline;
    private int partyControlGeneration;
    public bool PartyControlPending=>partyControl is not null;
    public bool PartyControlUnconfirmed {get;private set;}
    public string? PartyControlStatus {get;private set;}
    private bool PartyControlReady=>PartyInvitationReady && !PartyAcceptancePending && !PartyAcceptanceUnconfirmed && !PartyControlUnconfirmed && PartyIssue is null;
    private bool OwnPartyMember=>Party?.Members.Any(m=>m.PlayerId==playerId && string.Equals(m.Name,Player?.Name,StringComparison.OrdinalIgnoreCase))==true;
    public bool CanRequestParty(int kind,int id)=>!PartyControlPending && PartyControlReady && ValidPartyTarget(kind,id);
    private bool ValidPartyTarget(int kind,int id)=>!MapInvitationsRestricted && kind is 0 or 1 && id!=playerId && actors.ContainsKey(id)
        && Party?.Members.Any(m=>m.PlayerId==id)!=true && (kind!=0 || !OwnPartyMember);
    public WorldPartyChoice? ChoosePartyRequest(int kind,int id)=>CanRequestParty(kind,id)?new(kind,id,actors[id].Name,SceneRevision,partyGeneration):null;
    public bool RequestParty(int kind,int id)=>ChoosePartyRequest(kind,id) is {} choice && RequestParty(choice);
    public bool RequestParty(WorldPartyChoice choice)
    {
        if(!CanRequestParty(choice.Kind,choice.PlayerId) || choice.Scene!=SceneRevision || choice.Membership!=partyGeneration
            || !string.Equals(actors[choice.PlayerId].Name,choice.Name,StringComparison.OrdinalIgnoreCase))return false;
        return QueuePartyControl(new(choice.Kind,choice.PlayerId,choice.Name,choice.Scene,choice.Membership,++partyControlGeneration));
    }
    public bool CanLeaveParty(WorldParty value)=>ReferenceEquals(value.ControlIdentity,Party?.ControlIdentity) && OwnPartyMember && !PartyControlPending && PartyControlReady;
    public bool RequestLeaveParty(WorldParty value)
    {
        if(!CanLeaveParty(value))return false;
        return QueuePartyControl(new(2,playerId,Player!.Name,SceneRevision,partyGeneration,++partyControlGeneration));
    }
    public bool CanRemovePartyMember(WorldParty value,WorldPartyMember member)=>ReferenceEquals(value.ControlIdentity,Party?.ControlIdentity) && !PartyControlPending && PartyControlReady
        && Party!.Members.Any(m=>m.PlayerId==playerId && m.IsLeader && string.Equals(m.Name,Player?.Name,StringComparison.OrdinalIgnoreCase))
        && member.PlayerId!=playerId && Party.Members.Any(m=>m.SameIdentity(member));
    public bool RequestRemovePartyMember(WorldParty value,WorldPartyMember member)
    {
        if(!CanRemovePartyMember(value,member))return false;
        return QueuePartyControl(new(3,member.PlayerId,member.Name,SceneRevision,partyGeneration,++partyControlGeneration,member.Key));
    }
    private bool RemovalTargetCurrent(PartyControl value)=>Party is {} group
        && group.Members.FirstOrDefault(m=>m.Key==value.MemberKey && m.PlayerId==value.PlayerId && m.Name==value.Name) is {} member
        && group.Members.Any(m=>m.PlayerId==playerId && m.IsLeader && string.Equals(m.Name,Player?.Name,StringComparison.OrdinalIgnoreCase))
        && member.PlayerId!=playerId;
    private bool QueuePartyControl(PartyControl value)
    {
        if(!moves.Writer.TryWrite(new(CommandKind.PartyControl,value.PlayerId,Generation:value.Generation,Amount:value.Kind)))return false;
        partyControl=value;partyControlOwnName=Player!.Name;partyControlSent=false;partyControlDeadline=NowMilliseconds+10000;
        PartyControlStatus=value.Kind==3?"Removing party member…":value.Kind==2?"Leaving party…":"Requesting party…";CancelMovementIntent();if(value.Kind is 2 or 3)CancelQueuedPartyChat(true);return true;
    }
    private bool DispatchPartyControl(WorldCommand command,RechargedSession session,out byte[]? packet)
    {
        packet=null;if(partyControl is not {} value || value.Generation!=command.Generation)return false;
        if(value.Scene!=SceneRevision || value.Membership!=partyGeneration || !PartyControlReady
            || (value.Kind==3?!RemovalTargetCurrent(value):value.Kind==2?!OwnPartyMember:!ValidPartyTarget(value.Kind,value.PlayerId) || !string.Equals(actors[value.PlayerId].Name,value.Name,StringComparison.OrdinalIgnoreCase)))
        {FinishPartyControl("Party changed. Choose the action again.",false);return false;}
        partyControlSent=true;partyControlDeadline=NowMilliseconds+(value.Kind is 2 or 3?10000:30000);
        PartyControlStatus=value.Kind==3?"Removing party member…":value.Kind==2?"Leaving party…":"Party request sent. Waiting for a response…";
        packet=value.Kind==3?session.RemovePartyMember(value.MemberKey):value.Kind==2?session.LeaveParty():session.RequestParty(value.Kind,value.PlayerId);return true;
    }
    private void ReconcilePartyControl(bool fullSnapshot)
    {
        if(fullSnapshot && !PartyControlPending && PartyControlUnconfirmed){PartyControlUnconfirmed=false;PartyControlStatus="Party updated.";}
        if(!partyControlSent || partyControl is not {} value || PartyIssue is not null)return;
        var ownMember=Party?.Members.Any(m=>m.PlayerId==playerId && string.Equals(m.Name,partyControlOwnName,StringComparison.OrdinalIgnoreCase))==true;
        if(value.Kind==2)
        {if(!ownMember)FinishPartyControl("Left party.",false);return;}
        if(value.Kind==3)
        {
            if(!ownMember)FinishPartyControl("Party changed.",false);
            else if(!Party!.Members.Any(m=>m.Key==value.MemberKey && m.PlayerId==value.PlayerId && m.Name==value.Name))
                FinishPartyControl("Party member removed.",false);
            return;
        }
        if(ownMember && Party!.Members.Any(m=>m.PlayerId==value.PlayerId && string.Equals(m.Name,value.Name,StringComparison.OrdinalIgnoreCase)))FinishPartyControl(value.Kind==0?"Joined party.":"Player joined your party.",false);
    }
    private void FinishPartyControl(string? status,bool unconfirmed)
    {partyControl=null;partyControlOwnName=null;partyControlSent=false;partyControlDeadline=0;PartyControlStatus=status;PartyControlUnconfirmed=unconfirmed;}
    private bool ExpirePartyControl(long now)
    {
        if(partyControl is not {} value || now<partyControlDeadline)return false;
        var uncertain=partyControlSent && value.Kind is 2 or 3;
        FinishPartyControl(uncertain?"Party action unconfirmed. Reconnect to refresh.":partyControlSent?"No party update received.":"Party changed. Choose the action again.",uncertain);return true;
    }
    private void InterruptPartyControl(bool disconnected)
    {
        if(partyControl is null || partyControlSent && !disconnected)return;
        FinishPartyControl(partyControlSent?"Party action unconfirmed.":"Party changed. Choose the action again.",partyControlSent && partyControl.Kind is 2 or 3);
    }
}
