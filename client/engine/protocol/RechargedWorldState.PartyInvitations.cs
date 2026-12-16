namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    public bool ReceiveInteractionInvitations {get;set;}=true;
    private WorldPartyInvitation? partyInvitation,acceptedPartyInvitation;
    private int partyInvitationGeneration;
    private bool partyAcceptanceSent;
    private string? partyAcceptanceOwnName;
    private long partyAcceptanceDeadline;
    public bool PartyAcceptancePending=>acceptedPartyInvitation is not null;
    public bool PartyAcceptanceUnconfirmed {get;private set;}
    public string? PartyAcceptanceStatus {get;private set;}
    private bool PartyInvitationReady=>TransferBaseReady && !SkillLearningPending && !TradeBusy && !DropPending && !SkillTrainerVisible && !BoardVisible && !BoardPending && questExit is null;
    public WorldPartyInvitation? PartyInvitation=>partyInvitation is {} value && value.Scene==SceneRevision && value.Expires>NowMilliseconds
        && !PartyAcceptancePending && !PartyAcceptanceUnconfirmed?value:null;
    public bool CanAcceptPartyInvitation(WorldPartyInvitation invitation)=>ReferenceEquals(PartyInvitation,invitation) && PartyInvitationReady && !MapInvitationsRestricted
        && !PartyControlPending && !PartyControlUnconfirmed && invitation.PlayerId!=playerId && PartyIssue is null && Party?.Members.Any(m=>m.PlayerId==invitation.PlayerId)!=true;
    public bool AcceptPartyInvitation(WorldPartyInvitation invitation)
    {
        if(!CanAcceptPartyInvitation(invitation))return false;
        var command=new WorldCommand(CommandKind.PartyAccept,invitation.PlayerId,Generation:invitation.Generation,Amount:invitation.Kind);
        if(!moves.Writer.TryWrite(command))return false;
        acceptedPartyInvitation=invitation;partyAcceptanceOwnName=Player!.Name;partyAcceptanceSent=false;partyAcceptanceDeadline=NowMilliseconds+10000;
        PartyAcceptanceStatus="Joining party…";CancelMovementIntent();InterruptChat();return true;
    }
    public void DismissPartyInvitation(WorldPartyInvitation invitation)
    {if(!ReferenceEquals(partyInvitation,invitation) || PartyAcceptancePending)return;partyInvitation=null;partyInvitationGeneration++;}
    private bool ApplyPartyInvitation(ReadOnlySpan<byte> packet)
    {
        if(!ReceiveInteractionInvitations || MapInvitationsRestricted)return false;
        try
        {
            var value=WorldPartyInvitation.Parse(packet,partyInvitationGeneration+1,SceneRevision,NowMilliseconds);
            if(PartyAcceptancePending || PartyAcceptanceUnconfirmed || value.PlayerId==playerId)return true;
            partyInvitationGeneration++;partyInvitation=value;PartyAcceptanceStatus=null;return true;
        }
        catch(InvalidDataException){PartyAcceptanceStatus="A party invitation could not be shown.";return true;}
    }
    private bool DispatchPartyAcceptance(WorldCommand command,RechargedSession session,out byte[]? packet)
    {
        packet=null;if(acceptedPartyInvitation is not {} choice || command.Generation!=choice.Generation)return false;
        if(!ReferenceEquals(partyInvitation,choice) || choice.Scene!=SceneRevision || choice.Expires<=NowMilliseconds || !PartyInvitationReady || MapInvitationsRestricted
            || PartyIssue is not null || Party?.Members.Any(m=>m.PlayerId==choice.PlayerId)==true)
        {FinishPartyAcceptance("Party invitation changed. Ask for a new invitation.",false);return false;}
        partyAcceptanceSent=true;partyAcceptanceDeadline=NowMilliseconds+10000;
        packet=session.AcceptPartyInvitation(choice.Kind,choice.PlayerId);return true;
    }
    private bool ApplyPartyRefusal(ReadOnlySpan<byte> packet)
    {
        if((!PartyAcceptancePending || !partyAcceptanceSent) && (!PartyControlPending || !partyControlSent))return false;
        try
        {
            // Current52d85a reads reason char and the remaining optional name.
            if(packet.Length is <3 or >35 || EoWire.Number(packet.Slice(2,1))>6)throw new InvalidDataException("Unsupported party refusal.");
            if(packet.Length>3)_=WorldChat.Text(packet[3..],32);
            if(PartyAcceptancePending)FinishPartyAcceptance("The party request was not accepted.",false);
            else FinishPartyControl("The party request was not accepted.",false);return true;
        }
        catch(InvalidDataException)
        {if(PartyAcceptancePending)FinishPartyAcceptance("Party request unconfirmed. Reconnect before joining another party.",true);
         else FinishPartyControl("Party action unconfirmed. Reconnect to refresh.",true);return true;}
    }
    private void ReconcilePartyAcceptance(bool fullSnapshot)
    {
        if(fullSnapshot && !PartyAcceptancePending && PartyAcceptanceUnconfirmed){PartyAcceptanceUnconfirmed=false;PartyAcceptanceStatus="Party updated.";}
        if(acceptedPartyInvitation is not {} choice || !partyAcceptanceSent || PartyIssue is not null || Party is not {} group)return;
        if(group.Members.Any(m=>m.PlayerId==playerId && string.Equals(m.Name,partyAcceptanceOwnName,StringComparison.OrdinalIgnoreCase)) && group.Members.Any(m=>m.PlayerId==choice.PlayerId && string.Equals(m.Name,choice.Name,StringComparison.OrdinalIgnoreCase)))
            FinishPartyAcceptance(choice.Kind==0?"Player joined your party.":"Joined party.",false);
    }
    private void FinishPartyAcceptance(string? message,bool unconfirmed)
    {acceptedPartyInvitation=null;partyAcceptanceOwnName=null;partyInvitation=null;partyAcceptanceSent=false;partyAcceptanceDeadline=0;PartyAcceptanceUnconfirmed=unconfirmed;PartyAcceptanceStatus=message;}
    private bool ExpirePartyInvitation(long now)
    {
        if(PartyAcceptancePending && now>=partyAcceptanceDeadline)
        {FinishPartyAcceptance(partyAcceptanceSent?"Party request unconfirmed. Reconnect before joining another party.":"Party invitation changed. Ask for a new invitation.",partyAcceptanceSent);return true;}
        if(partyInvitation is null || PartyAcceptancePending || now<partyInvitation.Expires)return false;
        partyInvitation=null;partyInvitationGeneration++;return true;
    }
    private void InterruptPartyInvitation(bool disconnected)
    {
        if(PartyAcceptancePending && partyAcceptanceSent && !disconnected)return; // Membership is server-wide after dispatch.
        if(PartyAcceptancePending)FinishPartyAcceptance(disconnected && partyAcceptanceSent?"Party request unconfirmed.":"Party invitation changed. Ask for a new invitation.",disconnected && partyAcceptanceSent);
        partyInvitation=null;partyInvitationGeneration++;
    }
}
