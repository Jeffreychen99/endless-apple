using Endless.Apple.Protocol;
namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    private WorldConfirmationView partyInvitationView=null!;
    private WorldPartyInvitation? visiblePartyInvitation;
    private string? partyAcceptanceMessage;
    private bool partyAcceptancePending;
    public event Action<WorldPartyInvitation>? PartyInvitationAccepted,PartyInvitationDismissed;
    private void SetupPartyInvitation()=>AddSubview(partyInvitationView=new(worldChoiceWood,worldChoiceButton,"party-invitation"));
    public void UpdatePartyInvitation(WorldPartyInvitation? invitation,bool available,bool pending,string? message)
    {
        if(message!=partyAcceptanceMessage || pending!=partyAcceptancePending)
        {partyAcceptanceMessage=message;partyAcceptancePending=pending;SetWorldNotice(message,NoticeSource.Party,pending);}
        if(sceneLocked || !available || modals.BlocksInvitation)invitation=null;
        if(ReferenceEquals(invitation,visiblePartyInvitation))return;
        visiblePartyInvitation=invitation;
        if(invitation is null){partyInvitationView.Hide();return;}
        var text=invitation.Kind==0?$"{invitation.Name} wants to join your party. Allow them to join?":$"{invitation.Name} invited you to join their party.";
        ShowModal(partyInvitationView,()=>partyInvitationView.Show("Party request",text,invitation.Kind==0?"Allow":"Join party",
            ()=>{visiblePartyInvitation=null;PartyInvitationAccepted?.Invoke(invitation);},()=>{visiblePartyInvitation=null;PartyInvitationDismissed?.Invoke(invitation);}));
    }
}
