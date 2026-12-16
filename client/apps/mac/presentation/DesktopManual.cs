#if MACCATALYST
using CoreGraphics;
using Endless.Apple.Protocol;
using Endless.Apple.World;
using Foundation;
using UIKit;
namespace Endless.Apple.iOS;

// The official local help format contains headings, paragraphs and links to
// topics. The native page view loads only the selected topic.
internal sealed partial class DesktopManual:UIView
{
    private readonly DesktopHelpPage pages;
    private readonly DesktopGuildProfile guildProfile;
    private readonly UITextField guildTag=new(){Placeholder="Guild tag",BorderStyle=UITextBorderStyle.RoundedRect,
        AutocorrectionType=UITextAutocorrectionType.No,AutocapitalizationType=UITextAutocapitalizationType.AllCharacters,
        AccessibilityLabel="Guild tag",ReturnKeyType=UIReturnKeyType.Search};
    private readonly UIButton lookup=new HudButton(),members=new HudButton(),join=new HudButton(),leave=new HudButton(),description=new HudButton(),rankTitles=new HudButton(),assignRank=new HudButton();
    internal Func<WorldGuildInformation,string,int,bool>? AssignRank {get;set;}
    private DesktopGuildInput? assignmentDialog;
    internal Func<WorldGuildInformation,string,int,bool>? CanAssignRank {get;set;}
    internal void UpdateAssignment(bool available)
    {
        SetControlVisible(assignRank,showingGuild && available);
        if(assignRank.Hidden)assignmentDialog?.Close();else assignmentDialog?.Refresh();
    }
    private DesktopGuildRankEditor? rankEditor;
    internal Func<bool>? RequestRanks {get;set;}
    internal Func<GuildRanksDraft,string[],bool>? SaveRanks {get;set;}
    internal Action<GuildRanksDraft>? CancelRanks {get;set;}
    private GuildDescriptionDraft? shownDraft;
    private string? shownDescriptionStatus;
    private DesktopGuildDescription? descriptionReview;
    private DesktopConfirmation? departureReview;
    private DesktopGuildInput? recruitmentReview;
    internal Action<GuildDescriptionDraft>? CancelDescription {get;set;}
    internal Func<bool>? RequestDescription {get;set;}
    internal Func<GuildDescriptionDraft,string,bool>? SaveDescription {get;set;}
    private (WorldGuildWelcome Master,string Tag)? leaveTarget;
    private string? shownDepartureStatus;
    internal Func<WorldGuildWelcome,string,bool>? LeaveGuild {get;set;}
    internal Func<WorldGuildInformation,string,bool>? ApplyToGuild {get;set;}
    internal Func<bool>? LoadMembers {get;set;}
    private readonly UILabel feedback=new(){TextColor=UIColor.White,Font=EoTypography.Body(14)};
    internal Func<string,bool>? LookupGuild {get;set;}
    internal Action? GuildClosed {get;set;}
    private WorldGuildInformation? shownProfile;
    private (string? Issue,string? Status) shownLookupFeedback;
    private readonly UIButton close=new HudButton();
    private readonly UIButton acceptGlobal=new HudButton(){Hidden=true,AccessibilityIdentifier="global-agreement-accept"};
    private Action? globalAccepted;
    private readonly (UIView View,int Width)[] guildControls;
    private void SetControlVisible(UIView control,bool visible)
    {
        if(control.Hidden==!visible)return;
        control.Hidden=!visible;SetNeedsLayout();
    }
    private bool showingGuild,loaded;
    internal bool GuildVisible=>showingGuild && !Hidden;
    private readonly DialogCatalog? labels;
    private readonly string assetRoot;
    internal DesktopManual(string root,DialogCatalog? labels)
    {
        guildControls=[(guildTag,140),(lookup,120),(members,88),(join,68),(register,96),(transferOwner,178),
            (removeMember,88),(leave,74),(description,126),(rankTitles,118),(assignRank,120),(banner,111),(deposit,133)];
        this.labels=labels;assetRoot=root;guildProfile=new(root,labels){Hidden=true};Hidden=true;BackgroundColor=UIColor.FromRGBA(24,20,14,225);
        pages=new DesktopHelpPage(root);
        close.SetTitle("Close help",UIControlState.Normal);
        close.TouchUpInside+=(_,_)=>Hide();
        acceptGlobal.SetTitle("I agree, enter global chat",UIControlState.Normal);
        acceptGlobal.TouchUpInside+=(_,_)=>{var accepted=globalAccepted;Hide();accepted?.Invoke();};
        var ink=UIColor.FromRGB(248,224,178);
        guildTag.BackgroundColor=UIColor.FromRGB(58,45,32);guildTag.TextColor=ink;
        guildTag.AttributedPlaceholder=new NSAttributedString("Guild tag",new UIStringAttributes{ForegroundColor=ink});
        lookup.BackgroundColor=UIColor.FromRGB(99,74,45);lookup.TitleLabel!.Font=EoTypography.Body(16);
        lookup.SetTitleColor(ink,UIControlState.Normal);lookup.SetTitle("Look up guild",UIControlState.Normal);
        members.BackgroundColor=lookup.BackgroundColor;members.TitleLabel!.Font=lookup.TitleLabel.Font;
        members.SetTitleColor(ink,UIControlState.Normal);members.SetTitle("Members",UIControlState.Normal);
        members.TouchUpInside+=(_,_)=>{
            if(LoadMembers?.Invoke()==true){feedback.Text="Loading members…";members.Enabled=lookup.Enabled=false;}
        };
        join.BackgroundColor=lookup.BackgroundColor;join.TitleLabel!.Font=lookup.TitleLabel.Font;
        join.SetTitleColor(ink,UIControlState.Normal);join.SetTitle("Join…",UIControlState.Normal);
        join.TouchUpInside+=(_,_)=>ReviewRecruitment();
        leave.BackgroundColor=lookup.BackgroundColor;leave.TitleLabel!.Font=lookup.TitleLabel.Font;
        leave.SetTitleColor(ink,UIControlState.Normal);leave.SetTitle("Leave…",UIControlState.Normal);
        leave.TouchUpInside+=(_,_)=>ReviewDeparture();
        description.BackgroundColor=lookup.BackgroundColor;description.TitleLabel!.Font=lookup.TitleLabel.Font;
        description.SetTitleColor(ink,UIControlState.Normal);description.SetTitle("Description…",UIControlState.Normal);
        description.TouchUpInside+=(_,_)=>{if(RequestDescription?.Invoke()!=true)feedback.Text="Guild description unavailable.";};
        rankTitles.BackgroundColor=lookup.BackgroundColor;rankTitles.TitleLabel!.Font=lookup.TitleLabel.Font;
        rankTitles.SetTitleColor(ink,UIControlState.Normal);rankTitles.SetTitle("Rank titles…",UIControlState.Normal);
        rankTitles.TouchUpInside+=(_,_)=>{if(RequestRanks?.Invoke()!=true)feedback.Text="Guild ranks unavailable.";};
        assignRank.BackgroundColor=lookup.BackgroundColor;assignRank.TitleLabel!.Font=lookup.TitleLabel.Font;
        assignRank.SetTitleColor(ink,UIControlState.Normal);assignRank.SetTitle("Assign rank…",UIControlState.Normal);
        assignRank.TouchUpInside+=(_,_)=>ReviewAssignment();
        banner.BackgroundColor=lookup.BackgroundColor;banner.TitleLabel!.Font=lookup.TitleLabel.Font;
        banner.SetTitleColor(ink,UIControlState.Normal);banner.SetTitle("Banner…",UIControlState.Normal);
        banner.TouchUpInside+=(_,_)=>ReviewBanner();
        deposit.BackgroundColor=lookup.BackgroundColor;deposit.TitleLabel!.Font=lookup.TitleLabel.Font;
        deposit.SetTitleColor(ink,UIControlState.Normal);deposit.SetTitle("Guild bank…",UIControlState.Normal);
        deposit.TouchUpInside+=(_,_)=>ReviewDeposit();
        removeMember.BackgroundColor=lookup.BackgroundColor;removeMember.TitleLabel!.Font=lookup.TitleLabel.Font;
        removeMember.SetTitleColor(ink,UIControlState.Normal);removeMember.SetTitle("Remove…",UIControlState.Normal);
        removeMember.TouchUpInside+=(_,_)=>ReviewRemoval();
        transferOwner.BackgroundColor=lookup.BackgroundColor;transferOwner.TitleLabel!.Font=lookup.TitleLabel.Font;
        transferOwner.SetTitleColor(ink,UIControlState.Normal);transferOwner.SetTitle("Transfer ownership…",UIControlState.Normal);
        transferOwner.TouchUpInside+=(_,_)=>ReviewOwnership();
        register.BackgroundColor=lookup.BackgroundColor;register.TitleLabel!.Font=lookup.TitleLabel.Font;
        register.SetTitleColor(ink,UIControlState.Normal);register.SetTitle("Register…",UIControlState.Normal);
        register.TouchUpInside+=(_,_)=>ShowRegistrationForm();
        lookup.TouchUpInside+=(_,_)=>Search();
        guildTag.ShouldReturn=_=>{Search();return false;};
        AddSubviews(pages,guildProfile,founderUpdates,close,acceptGlobal,guildTag,lookup,members,join,leave,description,rankTitles,assignRank,register,transferOwner,removeMember,banner,deposit,feedback);
    }
    private bool founderDeparture;
    internal void UpdateDeparture(WorldGuildWelcome? master,string? tag,bool available,string? status,bool founder=false)
    {
        leaveTarget=master is not null && tag is not null?(master,tag):null;
        bool hidden=!showingGuild || leaveTarget is null;
        if(leave.Hidden!=hidden){leave.Hidden=hidden;SetNeedsLayout();}
        if(leaveTarget is not null)SetControlVisible(join,false);
        founderDeparture=founder;leave.Enabled=available || founder;
        if(shownDepartureStatus!=status && showingGuild && status is not null)feedback.Text=status;
        shownDepartureStatus=status;
    }
    internal void UpdateDescription(bool member,bool available,GuildDescriptionDraft? draft,string? status)
    {
        SetControlVisible(description,showingGuild && member);description.Enabled=available;
        if(!showingGuild || Hidden)return;
        if(status!=shownDescriptionStatus && (status is not null || feedback.Text==shownDescriptionStatus))feedback.Text=status;
        shownDescriptionStatus=status;
        if(draft is null)
        {
            descriptionReview?.Close();
            descriptionReview=null;shownDraft=null;return;
        }
        if(ReferenceEquals(shownDraft,draft) || Window?.RootViewController is not {} host || host.PresentedViewController is not null)return;
        shownDraft=draft;
        descriptionReview=new(labels,draft,value=>
        {
            if(value is null)CancelDescription?.Invoke(draft);
            else if(SaveDescription?.Invoke(draft,value)!=true)feedback.Text="Guild interaction changed. Open the description again.";
        },()=>descriptionReview=null);
        descriptionReview.Open(host);
    }
#if DEBUG
    internal void VerifyDescriptionReview()=>descriptionReview?.VerifyDescriptionPreview();
#endif
    internal void UpdateRanks(GuildRanksDraft? draft)
    {
        SetControlVisible(rankTitles,!description.Hidden);rankTitles.Enabled=description.Enabled;
        if(ReferenceEquals(rankEditor?.Draft,draft))return;
        CloseRankEditor();
        if(draft is null || Hidden || !showingGuild || Window?.RootViewController is not {} host || host.PresentedViewController is not null)return;
        rankEditor=new DesktopGuildRankEditor(labels,draft,values=>
        {
            if(SaveRanks?.Invoke(draft,values)!=true)feedback.Text="Guild interaction changed. Open the ranks again.";
        },()=>CancelRanks?.Invoke(draft),()=>rankEditor=null);
        rankEditor.Open(host);
    }
#if DEBUG
    internal async Task VerifyGlobalAgreementPreview()
    {
        var accepted=0;ShowGlobalAgreement(()=>accepted++);Hide();
        if(accepted!=0)throw new InvalidOperationException("Cancel accepted global agreement.");
        ShowGlobalAgreement(()=>accepted++);LayoutIfNeeded();
        if(pages.Topic!="globaltos" || pages.HasLink("globaltosagreed"))
            throw new InvalidOperationException("Agreement topic or consent path is incorrect.");
        if(acceptGlobal.Hidden || acceptGlobal.Frame.IntersectsWith(close.Frame) || !Bounds.Contains(acceptGlobal.Frame))
            throw new InvalidOperationException("Agreement controls overlap or are clipped.");
        await Task.Delay(200);
        Capture(this,"global-agreement-preview");Capture(pages,"global-agreement-page");
        acceptGlobal.SendActionForControlEvents(UIControlEvent.TouchUpInside);
        if(accepted!=1 || !Hidden)throw new InvalidOperationException("Agreement did not accept exactly once and dismiss.");
        Show();LayoutIfNeeded();
        if(!acceptGlobal.Hidden || pages.Topic!="index")throw new InvalidOperationException("Agreement leaked into normal help.");
        Hide();Console.WriteLine("Offline global agreement passed: cancel, topic, geometry, accept, normal help.");
    }
    internal async Task VerifyManualPreview()
    {
        void Visit(string previous,string next)
        {
            if(pages.Topic!=previous || !pages.FollowLink(next) || pages.Topic!=next)
                throw new InvalidOperationException("Help link failed.");
        }
        Visit("index","FAQ");Visit("FAQ","index");Visit("index","combat");
        LayoutIfNeeded();await Task.Delay(200);Capture(this,"manual-native-combat");
        Visit("combat","index");LayoutIfNeeded();await Task.Delay(200);Capture(this,"manual-native-index");
        if(pages.LoadedTopics!=3)throw new InvalidOperationException("Help reloaded cached topics or eagerly loaded other pages.");
        Console.WriteLine("Offline native help passed; 3 topics parsed for 5 page visits.");
    }
    private static void Capture(UIView view,string name)
    {
        view.LayoutIfNeeded();
        using var renderer=new UIGraphicsImageRenderer(view.Bounds.Size);
        using var image=renderer.CreateImage(_=>view.DrawViewHierarchy(view.Bounds,true));
        using var png=image.AsPNG();File.WriteAllBytes($"/tmp/mac-{name}.png",png!.ToArray());
    }
    internal void VerifyGuildControls()
    {
        LayoutIfNeeded();
        var controls=guildControls.Where(c=>!c.View.Hidden).Select(c=>c.View.Frame).ToArray();
        for(int i=0;i<controls.Length;i++)
        {
            var frame=controls[i];
            if(!Bounds.Contains(frame) || frame.Bottom>feedback.Frame.Top ||
                controls.Skip(i+1).Any(frame.IntersectsWith))
                throw new InvalidOperationException("Guild controls overlap or extend outside the window.");
        }
    }
    internal void VerifyRanksPreview()=>rankEditor?.VerifyPreview();
#endif
    internal bool CancelRankEditor()
    {
        if(rankEditor is null)return false;
        CancelRanks?.Invoke(rankEditor.Draft);CloseRankEditor();return true;
    }
    private void CloseRankEditor()
    {
        if(rankEditor is null)return;
        var old=rankEditor;rankEditor=null;old.Close();
    }
    internal void ReviewAssignment()
    {
        if(assignRank.Hidden || shownProfile is not {Members:{} roster} profile || Window?.RootViewController is not {} host || host.PresentedViewController is not null)return;
        const string instructions="Enter a member name and a rank from 1 (highest) to 9.";
        assignmentDialog=new(labels,$"Assign guild rank [{profile.Tag}]","Member name","Assign rank",
            (name,value)=>
            {
                var member=roster.FirstOrDefault(m=>string.Equals(m.Name,name.Trim(),StringComparison.OrdinalIgnoreCase));
                if(member is null || !int.TryParse(value,out var rank) || rank is <1 or >9 ||
                    CanAssignRank?.Invoke(profile,member.Name,rank)==false)
                    return (instructions,true,false);
                var title=profile.Ranks.FirstOrDefault(r=>r.Position==rank)?.Title;
                return ($"{member.Name}: {member.Rank} → rank {rank}{(title is null?"":$" ({title})")}",true,true);
            },(name,value)=>
            {
                if(!int.TryParse(value,out var rank) || AssignRank?.Invoke(profile,name,rank)!=true)
                    feedback.Text="Check your guild permissions, member name and new rank.";
            },()=>assignmentDialog=null,numberPrompt:"New rank");
        assignmentDialog.Open(host);
    }
#if DEBUG
    internal void VerifyAssignmentReview()
    {
        var dialog=assignmentDialog??throw new InvalidOperationException("Missing guild rank assignment form.");
        if(dialog.Submit.Enabled)throw new InvalidOperationException("Empty rank assignment enabled.");
        dialog.Field.Text="Reed";
        var rank=dialog.Number!;
        foreach(var value in new[]{"0","10","3"})
        {
            rank.Text=value;rank.SendActionForControlEvents(UIControlEvent.EditingChanged);
            if(dialog.Submit.Enabled!=(value=="3"))throw new InvalidOperationException("Rank assignment bounds mismatch.");
        }
        dialog.VerifyServicePreview("guild-assign");
    }
#endif
    internal void ReviewDeparture()
    {
        if(leaveTarget is not {} target || Window?.RootViewController is not {} host || host.PresentedViewController is not null)return;
        var founder=founderDeparture;
        departureReview=new(labels,founder?"Guild founder":$"Leave guild [{target.Tag.Trim()}]?",
            founder?"Transfer ownership to another guild leader before leaving.":
                "After leaving, you cannot join another guild for two moons.",
            founder?null:"Leave guild",()=>
            {
                if(LeaveGuild?.Invoke(target.Master,target.Tag)!=true)feedback.Text="Guild interaction changed. Open the Guild Master again.";
            },()=>departureReview=null);
        departureReview.Open(host);
    }
#if DEBUG
    internal void VerifyDepartureReview(bool founder)=>departureReview?.VerifyServicePreview(founder?"guild-founder-leave":"guild-leave");
#endif
    internal void ReviewRecruitment()
    {
        if(shownProfile is not {} profile || Window?.RootViewController is not {} host || host.PresentedViewController is not null)return;
        const string instructions="Enter the name of the recruiter in this room. They must accept your request.";
        recruitmentReview=new(labels,$"Join {profile.Name} [{profile.Tag}]","Recruiter name","Request to join",
            (value,_)=> (instructions,true,RechargedWorldState.ValidRecruiterName(value.Trim())),
            (value,_)=>
            {
                if(ApplyToGuild?.Invoke(profile,value)!=true)feedback.Text="Check the recruiter name and reopen the guild’s member list.";
            },()=>recruitmentReview=null);
        recruitmentReview.Open(host);
    }
#if DEBUG
    internal void VerifyRecruitmentReview()
    {
        var form=recruitmentReview??throw new InvalidOperationException("Missing guild recruitment form.");
        if(form.Submit.Enabled)throw new InvalidOperationException("Empty recruiter accepted.");
        form.Field.Text="Marin";form.Field.SendActionForControlEvents(UIControlEvent.EditingChanged);
        if(!form.Submit.Enabled)throw new InvalidOperationException("Valid recruiter refused.");
        form.VerifyServicePreview("guild-recruit");
    }
#endif
    private void Search()
    {
        if(LookupGuild?.Invoke(guildTag.Text??"")==true)
        {
            guildTag.ResignFirstResponder();feedback.Text="Looking up guild…";lookup.Enabled=false;SetControlVisible(members,false);SetControlVisible(join,false);
            shownProfile=null;guildProfile.Hidden=true;pages.Hidden=false;
            pages.ShowText("Guild Master",guildTag.Text?.Trim().ToUpperInvariant()??"");
        }
        else feedback.Text="Enter a guild tag of up to three letters.";
    }
    internal void UpdateLookup(WorldGuildInformation? result,bool pending,string? issue,bool canApply=false,string? applicationStatus=null)
    {
        if(!showingGuild || Hidden)return;
        lookup.Enabled=!pending;SetControlVisible(members,result is not null);members.Enabled=!pending;
        SetControlVisible(join,result?.Members is not null && leaveTarget is null);join.Enabled=canApply && !pending;
        var notices=(issue,applicationStatus);
        if(shownLookupFeedback!=notices)
        {
            if(issue is not null || applicationStatus is not null || feedback.Text==(shownLookupFeedback.Issue??shownLookupFeedback.Status))
                feedback.Text=issue??applicationStatus;
            shownLookupFeedback=notices;
        }
        if(result is null || ReferenceEquals(result,shownProfile))return;
        assignmentDialog?.Close();CloseRemovalDialog();recruitmentReview?.Close();
        shownProfile=result;feedback.Text=issue??applicationStatus;
        pages.Hidden=true;guildProfile.Hidden=false;guildProfile.Update(result);SetNeedsLayout();
    }
#if DEBUG
    internal void VerifyNativeGuildProfile()
    {
        LayoutIfNeeded();guildProfile.LayoutIfNeeded();guildProfile.VerifyProfile();
    }
#endif
    internal void ShowGlobalAgreement(Action accepted)
    {
        Show();globalAccepted=accepted;acceptGlobal.Hidden=false;
        pages.ShowTopic("globaltos","Global chat agreement");
        loaded=false;close.SetTitle("Cancel",UIControlState.Normal);SetNeedsLayout();
    }
    internal void Show(string? guildText=null)
    {
        if(showingGuild)CloseGuildReviews();
        globalAccepted=null;acceptGlobal.Hidden=true;guildProfile.Hidden=true;pages.Hidden=false;
        if(!loaded || guildText is not null || showingGuild)
            pages.ShowTopic(guildText is null?"index":"guild",guildText is null?null:"Guild Master",guildText);
        UpdateFormationWait(null);loaded=true;showingGuild=guildText is not null;shownProfile=null;shownLookupFeedback=default;feedback.Text=null;guildTag.Text="";lookup.Enabled=true;
        leaveTarget=null;shownDraft=null;shownDescriptionStatus=null;removeMember.Hidden=banner.Hidden=deposit.Hidden=transferOwner.Hidden=register.Hidden=assignRank.Hidden=rankTitles.Hidden=description.Hidden=leave.Hidden=members.Hidden=join.Hidden=true;guildTag.Hidden=lookup.Hidden=feedback.Hidden=!showingGuild;
        close.SetTitle(showingGuild?"Close":"Close help",UIControlState.Normal);
        Hidden=false;SetNeedsLayout();
    }
    private void CloseGuildReviews()
    {
        descriptionReview?.Close();descriptionReview=null;CloseFounderDialog();CloseOwnershipDialog();
        CloseRemovalDialog();CloseDepositDialog();CloseBannerEditor();assignmentDialog?.Close();departureReview?.Close();
        recruitmentReview?.Close();founderMaster=null;CloseRankEditor();guildTag.ResignFirstResponder();
    }
    internal void CloseGuildFromServer(){if(showingGuild)Hide(false);}
    internal void Hide()=>Hide(true);
    private void Hide(bool notifyGuild)
    {
        if(Hidden)return;
        globalAccepted=null;acceptGlobal.Hidden=true;CloseGuildReviews();Hidden=true;
        if(showingGuild && notifyGuild)GuildClosed?.Invoke();
    }
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        var w=Math.Min(640,Bounds.Width-48);var h=Math.Min(620,Bounds.Height-64);
        var x=(Bounds.Width-w)/2;var y=(Bounds.Height-h)/2;var toolbar=0.0;
        if(showingGuild)
        {
            double left=x,top=y;
            foreach(var (view,width) in guildControls)
            {
                if(view.Hidden)continue;
                var widthHere=Math.Min(width,w);
                if(left>x && left+widthHere>x+w){left=x;top+=42;}
                view.Frame=new CGRect(left,top,widthHere,38);left+=widthHere+4;
            }
            toolbar=top-y+70;
            feedback.Frame=new CGRect(x,y+toolbar-30,w,30);
        }
        pages.Frame=new CGRect(x,y+toolbar,w,h-44-toolbar);
        guildProfile.Frame=pages.Frame;
        founderUpdates.Frame=new CGRect(x,y,w,h-44);
        close.Frame=new CGRect(x,(Bounds.Height+h)/2-44,acceptGlobal.Hidden?w:w*.3,44);
        acceptGlobal.Frame=new CGRect(x+w*.3+4,(Bounds.Height+h)/2-44,w*.7-4,44);
    }
    protected override void Dispose(bool disposing)
    {if(disposing){pages.Dispose();guildProfile.Dispose();close.Dispose();acceptGlobal.Dispose();guildTag.Dispose();lookup.Dispose();members.Dispose();join.Dispose();CloseRankEditor();leave.Dispose();description.Dispose();founderUpdates.Dispose();register.Dispose();transferOwner.Dispose();removeMember.Dispose();banner.Dispose();deposit.Dispose();rankTitles.Dispose();assignRank.Dispose();feedback.Dispose();}base.Dispose(disposing);}
}
#endif
