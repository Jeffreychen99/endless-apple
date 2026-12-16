#if DEBUG
using Foundation;
using Endless.Apple.Protocol;
namespace Endless.Apple.iOS;
public sealed partial class ConnectionViewController
{
    private static void ConfigurePartyControlsPreview(GameHudView hud,WorldActor own,WorldActor target)
    {
        WorldParty? group=NSProcessInfo.ProcessInfo.Arguments.Contains("--party-management-preview")
            ?new([new(0,own.Id,own.Name){IsLeader=true},new(2,target.Id,target.Name)]):null;var pending=false;
        bool CanRequest(int kind,int id)=>!pending && group is null && id==target.Id && kind is 0 or 1;
        void Refresh(string? status=null)=>hud.UpdatePartyControls(group,group is not null && !pending,pending,status);
        hud.CanRequestPlayerParty=CanRequest;
        hud.ChoosePlayerPartyRequest=(kind,id)=>CanRequest(kind,id)?new(kind,id,target.Name,0,0):null;
        hud.CanLeavePlayerParty=value=>ReferenceEquals(value,group) && !pending;
        hud.CanRemovePlayerPartyMember=(value,member)=>ReferenceEquals(value,group) && !pending && member.PlayerId!=own.Id && value.Members.Contains(member) && value.Members.Any(m=>m.PlayerId==own.Id && m.IsLeader);
        hud.PartyMemberRemoveRequested+=(value,member)=>
        {
            if(hud.CanRemovePlayerPartyMember(value,member)!=true)return;
            pending=true;Refresh("Removing party member…");NSTimer.CreateScheduledTimer(TimeSpan.FromSeconds(1),_=>{group=new(value.Members.Where(m=>m!=member).ToArray());pending=false;Refresh("Party member removed.");});
        };
        hud.PlayerPartyRequested+=choice=>
        {
            pending=true;Refresh("Party request sent. Waiting for a response…");
            NSTimer.CreateScheduledTimer(TimeSpan.FromSeconds(1),_=>
            {group=new([new(0,own.Id,own.Name),new(2,target.Id,target.Name)]);pending=false;Refresh("Joined party.");});
        };
        hud.PartyLeaveRequested+=value=>
        {
            if(!ReferenceEquals(value,group) || pending)return;
            pending=true;Refresh("Leaving party…");NSTimer.CreateScheduledTimer(TimeSpan.FromSeconds(1),_=>{group=null;pending=false;Refresh("Left party.");});
        };
        hud.AttackRequested+=()=>hud.ShowPlayerOptions(target,.65,.5);Refresh();
    }
    private static void ConfigurePartyInvitationPreview(GameHudView hud)
    {
        var kind=NSProcessInfo.ProcessInfo.Arguments.Contains("--party-join-request-preview")?0:1;
        var generation=0;var joined=false;var pending=false;
        void Show()
        {
            if(pending)return;
            hud.UpdatePartyInvitation(new(kind,2,"Partyfriend",++generation,0,Environment.TickCount64+30000),true,false,null);
        }
        void RefreshChat()=>hud.UpdateChat([],generation,true,null,false,null,joined,joined?null:pending?"Joining party…":"Join a party to chat here.");
        hud.PartyInvitationDismissed+=_=>hud.UpdatePartyInvitation(null,false,false,null);
        hud.PartyInvitationAccepted+=_=>
        {
            pending=true;hud.UpdatePartyInvitation(null,false,true,"Joining party…");RefreshChat();
            NSTimer.CreateScheduledTimer(TimeSpan.FromSeconds(1),_=>
            {pending=false;joined=true;generation++;hud.UpdatePartyInvitation(null,false,false,kind==0?"Player joined your party.":"Joined party.");RefreshChat();});
        };
        hud.AttackRequested+=Show;RefreshChat();Show();
    }
}
#endif
