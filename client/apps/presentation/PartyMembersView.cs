using CoreGraphics;
using UIKit;
using Endless.Apple.Protocol;
namespace Endless.Apple.iOS;
internal sealed class PartyMembersView:UIView
{
    private readonly UIScrollView list=new(){BackgroundColor=UIColor.FromRGB(49,38,22)};
    private readonly UILabel status=new(){Font=EoTypography.Body(14),TextColor=UIColor.FromRGB(245,225,178),Lines=2};
    private readonly UIButton leave=new HudButton();
    private readonly List<UILabel> rows=[];
    private readonly List<UIButton> removeButtons=[];
    private readonly UIImage button;
    private WorldParty? current;
    private readonly Func<int,string?>? mapName;
#if MACCATALYST
    private readonly UIImageView header=new();
    private readonly List<UILabel> healthRows=[],mapRows=[];
#endif
    public event Action<WorldParty>? LeaveRequested;
    public event Action<WorldParty,WorldPartyMember>? RemoveRequested;
    public Func<WorldParty,WorldPartyMember,bool>? CanRemove {get;set;}
    public PartyMembersView(UIImage button,Func<int,string?>? mapName=null,UIImage? headerArt=null)
    {
        this.button=button;this.mapName=mapName;
#if MACCATALYST
        header.Image=headerArt;header.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;
        AddSubview(header);
#endif
        AddSubviews(list,status,leave);list.AccessibilityIdentifier="party-members";status.AccessibilityIdentifier="party-members-status";
        leave.SetBackgroundImage(button,UIControlState.Normal);leave.SetTitle("Leave party",UIControlState.Normal);EoTypography.StyleAction(leave,16.5f);
        leave.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);leave.SetTitleColor(UIColor.FromRGB(143,123,87),UIControlState.Disabled);leave.AccessibilityIdentifier="party-leave";
        leave.TouchUpInside+=(_,_)=>{if(current is {} value && leave.Enabled)LeaveRequested?.Invoke(value);};Update(null,false,null);
    }
    public void Update(WorldParty? value,bool canLeave,string? message)
    {
        var actionsChanged=leave.Enabled!=canLeave;
        if(actionsChanged)leave.Enabled=canLeave;
        var text=message??(value is {Members.Count:>0}?$"{value.Members.Count} party members":"You are not in a party.");
        if(status.Text!=text)status.Text=text;
        if(ReferenceEquals(current,value)){if(actionsChanged)RefreshRemoval();return;}
        if(SameRows(current,value)){current=value;UpdateDetails();RefreshRemoval();return;}
#if MACCATALYST
        foreach(var label in healthRows.Concat(mapRows)){label.RemoveFromSuperview();label.Dispose();}
        healthRows.Clear();mapRows.Clear();
#endif
        current=value;foreach(var row in rows){row.RemoveFromSuperview();row.Dispose();}rows.Clear();
        foreach(var remove in removeButtons){remove.RemoveFromSuperview();remove.Dispose();}removeButtons.Clear();
        if(value is not null)foreach(var member in value.Members)
        {
            var row=new UILabel(){Font=EoTypography.Body(17),TextColor=UIColor.FromRGB(245,225,178),Text=member.Name+(member.IsLeader?" · Leader":""),AccessibilityIdentifier=$"party-member-{rows.Count}",Lines=2};rows.Add(row);list.AddSubview(row);
#if MACCATALYST
            UILabel Detail()=>new(){TextColor=UIColor.FromRGB(245,225,178),AdjustsFontSizeToFitWidth=true,MinimumScaleFactor=.7f};
            var health=Detail();var location=Detail();healthRows.Add(health);mapRows.Add(location);list.AddSubviews(health,location);
#endif
            var remove=new HudButton(){AccessibilityIdentifier=$"party-remove-{member.Key}",Hidden=true};
            remove.SetBackgroundImage(button,UIControlState.Normal);remove.SetTitle("Remove",UIControlState.Normal);EoTypography.StyleAction(remove,15);
            remove.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);remove.SetTitleColor(UIColor.FromRGB(143,123,87),UIControlState.Disabled);
            remove.TouchUpInside+=(_,_)=>{if(current is {} group && CanRemove?.Invoke(group,member)==true)RemoveRequested?.Invoke(group,member);};
            removeButtons.Add(remove);list.AddSubview(remove);
        }
        UpdateDetails();RefreshRemoval();
        list.ContentOffset=CGPoint.Empty;SetNeedsLayout();
    }
    private static bool SameRows(WorldParty? before,WorldParty? after)
    {
        if(before is null || after is null || before.Members.Count!=after.Members.Count)return false;
        for(int i=0;i<before.Members.Count;i++)
        {
            var a=before.Members[i];var b=after.Members[i];
            if(a.Key!=b.Key || a.PlayerId!=b.PlayerId || a.Name!=b.Name || a.IsLeader!=b.IsLeader)return false;
        }
        return true;
    }
    private void UpdateDetails()
    {
#if MACCATALYST
        if(current is null)return;
        for(int i=0;i<rows.Count;i++)
        {
            var member=current.Members[i];
            string place=member.MapId>0?mapName?.Invoke(member.MapId)??$"Map {member.MapId}":"Location unavailable";
            rows[i].Text=member.Name+(member.IsLeader?" *":"")+(member.Level>0?$" {member.Level}":"");
            rows[i].AccessibilityLabel=member.Name+(member.IsLeader?", party leader":"")+$", level {member.Level}";
            rows[i].Lines=1;rows[i].AdjustsFontSizeToFitWidth=true;
            healthRows[i].Text=$"HP {member.HealthPercent}%   TP {member.ManaPercent}%";
            mapRows[i].Text=place;
        }
#endif
    }
    private void RefreshRemoval()
    {
        if(current is not {} group)return;
        var layoutChanged=false;
        for(var i=0;i<removeButtons.Count;i++)
        {
            // Retain row geometry while a sent action waits for confirmation.
            var allowed=CanRemove?.Invoke(group,group.Members[i])==true;
            if(allowed && removeButtons[i].Hidden){removeButtons[i].Hidden=false;layoutChanged=true;}
            if(removeButtons[i].Enabled!=allowed)removeButtons[i].Enabled=allowed;
        }
        if(layoutChanged)SetNeedsLayout();
    }
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();var w=Bounds.Width;
#if MACCATALYST
        var scale=w/477;
        status.Frame=new CGRect(8*scale,0,w-104*scale,21*scale);status.Font=EoTypography.Body(11*scale);
        leave.Frame=new CGRect(w-92*scale,0,88*scale,21*scale);EoTypography.StyleAction(leave,11*scale);
        header.Frame=new CGRect(0,23*scale,w,18*scale);
        list.Frame=new CGRect(0,41*scale,w,Math.Max(0,Bounds.Height-41*scale));
        for(int i=0;i<rows.Count;i++)
        {
            var remove=removeButtons[i];rows[i].Font=EoTypography.Body(11*scale);
            rows[i].Frame=new CGRect(20*scale,i*17*scale,126*scale,17*scale);
            healthRows[i].Font=mapRows[i].Font=EoTypography.Body(10*scale);
            healthRows[i].Frame=new CGRect(155*scale,i*17*scale,145*scale,17*scale);
            mapRows[i].Frame=new CGRect(307*scale,i*17*scale,(remove.Hidden?150:125)*scale,17*scale);
            remove.SetTitle("×",UIControlState.Normal);
            remove.AccessibilityLabel=$"Remove {current?.Members[i].Name} from party";
            remove.Frame=new CGRect(442*scale,i*17*scale,20*scale,17*scale);EoTypography.StyleAction(remove,11*scale);
        }
        list.ContentSize=new CGSize(w,rows.Count*17*scale);
#else
        status.Frame=new CGRect(0,0,w,40);list.Frame=new CGRect(0,44,w,Math.Max(0,Bounds.Height-94));
        nfloat y=0;for(var i=0;i<rows.Count;i++){var remove=removeButtons[i];rows[i].Frame=new CGRect(10,y,w-(remove.Hidden?20:112),48);remove.Frame=new CGRect(w-94,y+2,88,44);y+=50;}list.ContentSize=new CGSize(w,y+4);leave.Frame=new CGRect(w-126,Bounds.Height-44,126,44);
#endif
    }
    protected override void Dispose(bool disposing){if(disposing){
#if MACCATALYST
        header.Image?.Dispose();foreach(var label in healthRows.Concat(mapRows))label.Dispose();
#endif
        foreach(var row in rows)row.Dispose();foreach(var remove in removeButtons)remove.Dispose();}base.Dispose(disposing);}
}
