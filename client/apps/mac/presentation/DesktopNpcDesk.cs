#if MACCATALYST
using CoreGraphics;
using Foundation;
using Endless.Apple.Protocol;
using Endless.Apple.World;
using UIKit;
namespace Endless.Apple.iOS;

internal sealed class DesktopNpcDesk(RechargedWorldState world,NpcDesk desk,DialogCatalog? dialogs):DesktopServiceForm(dialogs)
{
    internal NpcDesk Offer=>desk;
    private bool? confirmation;
    private bool showingRules;
    private ShadowRoster? shownRoster;
    private ShadowLog? shownLog,lastLog;
    private GuideTable? tableSource;
    private int rulesRevision=world.GuideRulesRevision;
    private UIButton? submit,withdraw;
    private UILabel? message;
    protected override void Draw()
    {
        Clear();submit=withdraw=null;message=null;
        Label(desk.Kind==NpcDeskKind.Charger?"Aeven Charger":"Shadow Master",true);
        if(showingRules)
        {
            var path=Path.Combine(ClientBundle.WorldAssets,"data","txt","guide.txt");
            var rules=new UITextView{Text=File.Exists(path)?File.ReadAllText(path)+(string.IsNullOrWhiteSpace(world.GuideRulesNote)?"":"\n\n"+world.GuideRulesNote):"Guide rules unavailable.",
                Editable=false,Font=EoTypography.Body(15),TextColor=UIColor.FromRGB(241,220,175),BackgroundColor=UIColor.Clear};
            rules.HeightAnchor.ConstraintEqualTo(285).Active=true;content.AddArrangedSubview(rules);
            DismissButton("Back",()=>{showingRules=false;Draw();});
        }
        else if(shownLog is {} log)
        {
            Label($"Log {log.Id} · {log.Title}",true);
            var lines=new List<string>{log.Message};
            if(log.Chat.Count>0){lines.Add("Chat snapshot");lines.AddRange(log.Chat);}
            if(log.Global.Count>0){lines.Add("Global snapshot");lines.AddRange(log.Global);}
            var text=new UITextView{Text=string.Join("\n",lines),Editable=false,Font=EoTypography.Body(14),TextColor=UIColor.FromRGB(241,220,175),BackgroundColor=UIColor.Clear};
            text.HeightAnchor.ConstraintEqualTo(225).Active=true;content.AddArrangedSubview(text);
            DismissButton("Back",()=>{shownLog=null;Draw();});
        }
        else if(shownRoster is {} roster)
        {
            Label(roster.Kind==ShadowList.Logs?"Guide logs":"Shadow Guides",true);
            if(roster.Rows.Count==0)Label("No entries.");
            else
            {
                tableSource=new(roster,row=>world.ReadGuideLog(desk,row));
                var table=new UITableView{Source=tableSource,RowHeight=36,BackgroundColor=UIColor.Clear};
                table.HeightAnchor.ConstraintEqualTo(225).Active=true;content.AddArrangedSubview(table);
            }
            message=Label(world.DeskStatus??"");
            DismissButton("Back",()=>{shownRoster=null;Draw();});
        }
        else if(confirmation is {} applying)
        {
            Label(DialogText(applying?250:253,applying?"Submit your guide application?":"Cancel your guide application?"));
            Button(applying?"Submit application":"Withdraw application",()=>{
                confirmation=null;world.ChangeGuideApplication(desk,applying);Draw();
            });
            DismissButton("Back",()=>{confirmation=null;Draw();});
        }
        else if(desk.Kind==NpcDeskKind.ShadowMaster)
        {
            submit=Button(Caption(851,"Submit application"),()=>{if(world.GuideApplied || world.GuideRole>1){world.ChangeGuideApplication(desk,true);Refresh();}else{confirmation=true;Draw();}});
            withdraw=Button(Caption(852,"Cancel application"),()=>{confirmation=false;Draw();});
            Button(Caption(853,"View guide rules"),()=>{world.ReadGuideRules(desk);showingRules=true;Draw();});
            if(world.CanBrowseGuides){Button("Guide logs",()=>world.BrowseGuides(desk,ShadowList.Logs));Button("Shadow Guides",()=>world.BrowseGuides(desk,ShadowList.Guides));}
            message=Label("");Refresh();
        }
        DismissButton("Close",()=>{world.CloseNpcDesk();DismissViewController(false,null);});
        PreferredContentSize=new CGSize(440,showingRules || shownRoster is not null?430:world.CanBrowseGuides?390:desk.Kind==NpcDeskKind.Charger?140:300);View!.SetNeedsLayout();
    }
    private sealed class GuideTable(ShadowRoster roster,Action<ShadowEntry> selected):UITableViewSource
    {
        public override nint RowsInSection(UITableView table,nint section)=>roster.Rows.Count;
        public override UITableViewCell GetCell(UITableView table,NSIndexPath index)
        {
            var cell=table.DequeueReusableCell("guide-entry")??new UITableViewCell(UITableViewCellStyle.Default,"guide-entry");
            var config=cell.DefaultContentConfiguration;
            config.Text=roster.Rows[index.Row].Text;
            config.TextProperties.Color=UIColor.FromRGB(241,220,175);
            cell.ContentConfiguration=config;cell.BackgroundColor=UIColor.Clear;
            cell.Accessory=roster.Kind==ShadowList.Logs?UITableViewCellAccessory.DisclosureIndicator:UITableViewCellAccessory.None;
            cell.SelectionStyle=roster.Kind==ShadowList.Logs?UITableViewCellSelectionStyle.Default:UITableViewCellSelectionStyle.None;
            return cell;
        }
        public override void RowSelected(UITableView table,NSIndexPath index)
        {
            table.DeselectRow(index,false);
            if(roster.Kind==ShadowList.Logs)selected(roster.Rows[index.Row]);
        }
    }
    private ShadowRoster? lastRoster;
    internal void Refresh()
    {
        if(!ReferenceEquals(lastLog,world.GuideLog))
        {lastLog=world.GuideLog;shownLog=lastLog;Draw();return;}
        if(!ReferenceEquals(lastRoster,world.ShadowRoster))
        {lastRoster=world.ShadowRoster;shownRoster=lastRoster;showingRules=false;confirmation=null;Draw();return;}
        if(rulesRevision!=world.GuideRulesRevision)
        {rulesRevision=world.GuideRulesRevision;showingRules=true;Draw();return;}
        if(submit is not null)submit.Enabled=!world.DeskPending;
        if(withdraw is not null)withdraw.Enabled=!world.DeskPending && world.GuideApplied;
        if(message is not null)message.Text=world.DeskStatus??(world.DeskDialog is {} id?DialogText(id,"Shadow Master replied.")+world.GuideRequirement?.ToString():"");
    }
}
public sealed partial class GameHudView
{
    private DesktopNpcDesk? deskPanel;
    internal void UpdateNpcDesk(RechargedWorldState world)
    {
        var offer=sceneLocked || world.HumanVerificationRequired?null:world.OpenDesk;
        if(deskPanel is {} panel)
        {
            if(ReferenceEquals(panel.Offer,offer)){panel.Refresh();return;}
            deskPanel=null;panel.DismissViewController(false,panel.Dispose);
        }
        if(offer is null || Window?.RootViewController is not {} host || host.PresentedViewController is not null)return;
        deskPanel=new DesktopNpcDesk(world,offer,dialogs){ModalPresentationStyle=UIModalPresentationStyle.FormSheet,ModalInPresentation=true};
        StopControls();host.PresentViewController(deskPanel,true,null);
    }
    internal string? DeskMessage(RechargedWorldState world)=>world.DeskStatus??(world.DeskDialog is {} id?dialogs?.Find(id)?.Text+world.GuideRequirement?.ToString():null);
}
#endif
