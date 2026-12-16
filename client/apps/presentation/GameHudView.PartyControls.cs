using Endless.Apple.Protocol;
using Endless.Apple.World;
namespace Endless.Apple.iOS;
public sealed partial class GameHudView
{
    public Func<int,int,bool>? CanRequestPlayerParty {get;set;}
    public Func<WorldParty,bool>? CanLeavePlayerParty {get;set;}
    public Func<WorldParty,WorldPartyMember,bool>? CanRemovePlayerPartyMember {get;set;}
    public Func<int,int,WorldPartyChoice?>? ChoosePlayerPartyRequest {get;set;}
    public event Action<WorldPartyChoice>? PlayerPartyRequested;
    private WorldConfirmationView partyControlReview=null!;
    public event Action<WorldParty>? PartyLeaveRequested;
    public event Action<WorldParty,WorldPartyMember>? PartyMemberRemoveRequested;
    private string? lastPartyControlStatus;
    private bool lastPartyControlPending;
    private void SetupPartyControls()
    {
        AddSubview(partyControlReview=new(worldChoiceWood,worldChoiceButton,"party-control-review"));
        playerOptions.CanParty=(kind,id)=>CanRequestPlayerParty?.Invoke(kind,id)==true;
        playerOptions.PartyRequested+=(actor,kind)=>
        {
            if(ChoosePlayerPartyRequest?.Invoke(kind,actor.Id) is not {} choice)return;
            StopControls();TransferOpened?.Invoke();
            partyControlReview.Show("Party request",kind==1?$"Invite {actor.Name} to your party?":$"Ask to join {actor.Name}'s party?",kind==1?"Invite":"Ask to join",
                ()=>PlayerPartyRequested?.Invoke(choice),()=>{});BringSubviewToFront(partyControlReview);
        };
        players.LeaveRequested+=value=>
        {
            if(CanLeavePlayerParty?.Invoke(value)!=true)return;
            StopControls();TransferOpened?.Invoke();partyControlReview.Show("Leave party","Leave your current party?","Leave party",()=>PartyLeaveRequested?.Invoke(value),()=>{});BringSubviewToFront(partyControlReview);
        };
        players.CanRemovePartyMember=(group,member)=>CanRemovePlayerPartyMember?.Invoke(group,member)==true;
        players.RemoveRequested+=(group,member)=>
        {
            if(CanRemovePlayerPartyMember?.Invoke(group,member)!=true)return;
            StopControls();TransferOpened?.Invoke();
            partyControlReview.Show("Remove member",$"Remove {member.Name} from your party?","Remove",()=>PartyMemberRemoveRequested?.Invoke(group,member),()=>{});BringSubviewToFront(partyControlReview);
        };
    }
    private readonly PresentationValue<(WorldParty?,bool,string?)> partyPresentation=new();
    public void UpdatePartyControls(WorldParty? value,bool canLeave,bool pending,string? status)
    {
        if(partyPresentation.Changed((value,canLeave,status)))players.UpdateParty(value,canLeave,status);
        playerOptions.RefreshTrade();
        if(lastPartyControlStatus!=status || lastPartyControlPending!=pending)
        {lastPartyControlStatus=status;lastPartyControlPending=pending;SetWorldNotice(status,NoticeSource.Party,pending);}
    }
}
