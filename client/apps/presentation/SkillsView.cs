using CoreGraphics;
using Foundation;
using UIKit;
using Endless.Apple.Protocol;
using Endless.Apple.World;

namespace Endless.Apple.iOS;

/// <summary>Known skills and explicit activation/target choices. Server owns all outcomes.</summary>
internal sealed partial class SkillsView:UIView
{
    private readonly UIScrollView list=new(){AlwaysBounceVertical=true,BackgroundColor=UIColor.FromRGB(49,38,22)};
    private readonly UILabel status=Label(13.75f);
    private readonly UIButton refresh=new HudButton();
    private readonly UIImage button;
    private readonly SkillCatalog catalog;
    internal SkillCatalog Catalog=>catalog;
#if DEBUG
    internal void SetPreviewValue(string value)
    {refresh.AccessibilityValue=value;foreach(var row in rows)if(row.Use is {} use)use.AccessibilityValue=value;}
#endif
    private readonly EgfArchive archive;
    private readonly Dictionary<int,UIImage?> images=[];
    private sealed record SkillRow(UIView View,UILabel Title,UILabel Description,UILabel Cooldown,WorldSkill Skill,UIImageView? Icon,UIButton? Use,UIButton[] Assign,UIView Divider);
    private readonly List<SkillRow> rows=[];
    private WorldSkills? current;
    internal bool HasRoster=>current is not null;
    private NSTimer? clock;
#if MACCATALYST
    internal const int QuickCastSlots=DesktopHotkeys.Count;
    private const double ActiveCooldownInterval=1;
#else
    internal const int QuickCastSlots=2;
    private const double ActiveCooldownInterval=.125;
#endif
    internal static string SlotLabel(int slot)
    {
#if MACCATALYST
        var (column,alternate)=DesktopHotkeys.Key(slot);
        return alternate?$"⇧F{column+1}":$"F{column+1}";
#else
        return (slot+1).ToString();
#endif
    }
    private readonly int?[] quickCastIds=new int?[QuickCastSlots];
    internal readonly record struct QuickCastState(int? Id,int Remaining,bool Ready,string Status,int RemainingMilliseconds,int DurationMilliseconds);
    internal event Action? QuickCastChanged;
    private QuickCastPreferences? preferences;
    internal void RestoreQuickCast(string server,int characterId)
    {
        preferences=new(server,characterId);
        for(var slot=0;slot<QuickCastSlots;slot++)quickCastIds[slot]=preferences.Read(slot);
#if MACCATALYST
        for(var slot=0;slot<QuickCastSlots;slot++)
            desktopItems[slot]=quickCastIds[slot] is null?preferences.ReadItem(slot):null;
#endif
        ValidateQuickCast();UpdateCooldowns();
    }
    private void SetQuickCast(int slot,int? id)
    {
#if MACCATALYST
        if(desktopItems[slot] is not null)
        {
            desktopItems[slot]=null;
            preferences?.WriteItem(slot,null);
        }
#endif
        if(quickCastIds[slot]==id)return;
        quickCastIds[slot]=id;preferences?.Write(slot,id);
    }
    private void ValidateQuickCast()
    {
        if(current is null)return;
        for(var slot=0;slot<QuickCastSlots;slot++)
            if(quickCastIds[slot] is {} id && (!current.Entries.Any(skill=>skill.Id==id) || catalog.Find(id)?.Use is null))SetQuickCast(slot,null);
    }
    internal void ToggleQuickCast(int id,int slot=0)
    {
        if(slot is <0 or >=QuickCastSlots)throw new ArgumentOutOfRangeException(nameof(slot));
        if(current?.Entries.Any(skill=>skill.Id==id)!=true || catalog.Find(id)?.Use is null)return;
        SetQuickCast(slot,quickCastIds[slot]==id?null:id);UpdateCooldowns();
    }
    internal QuickCastState QuickCastAt(int slot)
    {
        var id=quickCastIds[slot];
        var skill=current?.Entries.FirstOrDefault(skill=>skill.Id==id);
        var milliseconds=skill is not null?RemainingMilliseconds(skill,Environment.TickCount64):0;
        var remaining=(milliseconds+999)/1000;
        var ready=id is {} spell && skill is not null && !refreshPending && preparingSkill is null && remaining==0 && canUse?.Invoke(spell)==true;
        var status=id is null?"Not assigned":remaining>0?$"Cooldown {remaining}s":ready?"Ready"
            :UnavailableReason?.Invoke(id.Value)??ResourceRestriction?.Invoke(id.Value)
            ??(refreshPending?"Updating skills…":preparingSkill is not null?"Preparing spell…":"Skill unavailable right now.");
#if MACCATALYST
        return new(id,remaining,ready,status,0,0);
#else
        var duration=skill is null?0:Math.Max(skill.CooldownSeconds*1000,catalog.Find(skill.Id)?.Use?.CooldownMilliseconds??0);
        return new(id,remaining,ready,status,milliseconds,Math.Max(milliseconds,duration));
#endif
    }
    private void UpdateClock()
    {
        var cooling=false;var now=Environment.TickCount64;
        for(var slot=0;!cooling && slot<QuickCastSlots;slot++)
            cooling=current?.Entries.FirstOrDefault(skill=>skill.Id==quickCastIds[slot]) is {} skill && RemainingMilliseconds(skill,now)>0;
        var interval=cooling?ActiveCooldownInterval:!Hidden?1:0;
        if(clock?.TimeInterval==interval)return;
        clock?.Invalidate();clock?.Dispose();
        clock=interval>0?NSTimer.CreateRepeatingScheduledTimer(interval,_=>UpdateCooldowns()):null;
    }
    public event Action? RefreshRequested;
    public event Action<int>? UseRequested;
    public event Action? UseCanceled;
    private int? preparingSkill;
    private int? selectingTileSkill;
    public void SetTileSelection(int? id){selectingTileSkill=id;UpdateCooldowns();}
    private bool partyAvailable;
    private bool refreshPending;
    private Func<int,bool>? canUse;
    public Func<int,string?>? ResourceRestriction {get;set;}
    public Func<int,string?>? UnavailableReason {get;set;}
    public Func<int,int>? CooldownRemainingMilliseconds {get;set;}
    private int RemainingMilliseconds(WorldSkill skill,long now)
        =>CooldownRemainingMilliseconds?.Invoke(skill.Id)??current!.RemainingMilliseconds(skill,now);
    private int Remaining(WorldSkill skill,long now)=>(RemainingMilliseconds(skill,now)+999)/1000;
    public SkillsView(string root)
    {
        catalog=ClientAssets.For(root).Store.Skills;archive=ClientAssets.For(root).Archive($"gfx/gfx{SkillIconArt.ArchiveId:000}.egf");
        button=new DesktopHudArt(root).Button();refresh.SetBackgroundImage(button,UIControlState.Normal);
        refresh.SetTitle("Refresh",UIControlState.Normal);refresh.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);refresh.TitleLabel!.Font=EoTypography.Body(16.5f);
        Hidden=true;AccessibilityIdentifier="skills-panel";refresh.AccessibilityIdentifier="skills-refresh";status.AccessibilityIdentifier="skills-status";
        refresh.TouchUpInside+=(_,_)=>RefreshRequested?.Invoke();AddSubviews(status,refresh,list);
        Update(null,false,null);
    }
    private static UILabel Label(nfloat size)=>new(){Font=EoTypography.Body(size),TextColor=UIColor.FromRGB(245,225,178),Lines=0};
    public void SetVisible(bool visible)
    {
        if(Hidden==!visible)return;
        Hidden=!visible;UpdateCooldowns();
        if(!visible && (preparingSkill is not null || selectingTileSkill is not null))UseCanceled?.Invoke();
    }
    public void Update(WorldSkills? value,bool pending,string? message,Func<int,bool>? canUse=null,string? useStatus=null,int? preparingSkill=null,bool partyAvailable=false)
    {
        this.canUse=canUse;this.preparingSkill=preparingSkill;this.partyAvailable=partyAvailable;refreshPending=pending;refresh.Enabled=!pending && preparingSkill is null;
        status.Text=useStatus switch {"Skill sent to server. Refreshing cooldowns…"=>"Waiting for skill response…","Skill sent to server."=>"Skill sent.",_=>useStatus??message??(value is null?"Refresh to load your skills.":value.Entries.Count==0?"No learned skills.":$"{value.Entries.Count} learned")};
        if(ReferenceEquals(current,value)){UpdateCooldowns();return;}
        var first=current is null;
        current=value;
        ValidateQuickCast();
        RebuildRows();
        if(first)list.ContentOffset=CGPoint.Empty;
    }
    private void RebuildRows()
    {
        foreach(var row in rows){row.View.RemoveFromSuperview();row.View.Dispose();}rows.Clear();
        foreach(var skill in current?.Entries??Array.Empty<WorldSkill>())
        {
            var data=catalog.Find(skill.Id);var row=new UIView();var title=Label(16.5f);var cooldown=Label(13.75f);var description=Label(13.75f);
            title.Text=data?.Name??$"Skill {skill.Id}";cooldown.Text="";description.Text=data?.Description;
            if(data is not null && (data.TpCost>0 || data.StaminaCost>0))description.Text+=(string.IsNullOrEmpty(description.Text)?"":"\n")+string.Join(" · ",new[]{data.TpCost>0?$"TP: {data.TpCost}":null,data.StaminaCost>0?$"Stamina: {data.StaminaCost}":null}.Where(t=>t is not null));
            row.AccessibilityIdentifier=$"skill-{skill.Id}";title.AccessibilityIdentifier=$"skill-name-{skill.Id}";cooldown.AccessibilityIdentifier=$"skill-cooldown-{skill.Id}";
            row.AddSubviews(title,description,cooldown);
            UIImageView? icon=null;UIButton? use=null;UIButton[] assign=[];
            if(Icon(data?.Icon??0) is {} image)
            {
                icon=new UIImageView(image){ContentMode=UIViewContentMode.ScaleAspectFit};icon.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;icon.Layer.MinificationFilter=CoreAnimation.CALayer.FilterNearest;row.AddSubview(icon);
            }
            if(data?.Use is not null)
            {
                use=new HudButton {AccessibilityIdentifier=$"skill-use-{skill.Id}"};
                use.SetBackgroundImage(button,UIControlState.Normal);use.SetTitle("Use",UIControlState.Normal);use.TitleLabel!.Font=EoTypography.Body(16.5f);use.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);
                use.TouchUpInside+=(_,_)=>{if(this.preparingSkill==skill.Id || selectingTileSkill==skill.Id)UseCanceled?.Invoke();else if(this.canUse?.Invoke(skill.Id)==true)UseRequested?.Invoke(skill.Id);};row.AddSubview(use);
#if MACCATALYST
                if(icon is not null)EnableDesktopSpellDrag(icon,skill.Id);
                row.AddGestureRecognizer(new UITapGestureRecognizer(()=>
                {
                    if(canUse?.Invoke(skill.Id)==true)UseRequested?.Invoke(skill.Id);
                }){ButtonMaskRequired=UIEventButtonMask.Secondary});
#else
                assign=new UIButton[QuickCastSlots];
                for(var slot=0;slot<QuickCastSlots;slot++)
                {
                    var targetSlot=slot;
                    var action=new HudButton {AccessibilityIdentifier=slot==0?$"skill-quick-cast-{skill.Id}":$"skill-quick-cast-{slot+1}-{skill.Id}"};
                    action.SetBackgroundImage(button,UIControlState.Normal);action.TitleLabel!.Font=EoTypography.Body(13.75f);
                    action.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);
                    action.TouchUpInside+=(_,_)=>ToggleQuickCast(skill.Id,targetSlot);row.AddSubview(action);assign[slot]=action;
                }
#endif
            }
            var divider=new UIView{BackgroundColor=UIColor.FromRGB(137,100,48)};row.AddSubview(divider);
            rows.Add(new(row,title,description,cooldown,skill,icon,use,assign,divider));list.AddSubview(row);
        }
        UpdateCooldowns();SetNeedsLayout();
    }
    internal UIImage? Icon(int id)
    {
        if(images.TryGetValue(id,out var found))return found;
        var source=SkillIconArt.Read(archive,id);UIImage? image=null;
        if(source is not null)
        {
            using var data=NSData.FromArray(WorldRenderer.Png(source));image=UIImage.LoadFromData(data);
        }
        images[id]=image;return image;
    }
    private readonly QuickCastState?[] quickCastPresentation=new QuickCastState?[QuickCastSlots];
    private void UpdateCooldowns()
    {
        var now=Environment.TickCount64;
        if(!Hidden)foreach(var row in rows)
        {
            for(var slot=0;slot<row.Assign.Length;slot++)
            {
                var assign=row.Assign[slot];var assigned=quickCastIds[slot]==row.Skill.Id;
                #if MACCATALYST
                var assignmentTitle=assigned?$"Clear {SlotLabel(slot)}":SlotLabel(slot);
#else
                var assignmentTitle=assigned?$"Clear slot {slot+1}":$"Assign to slot {slot+1}";
                #endif
                if(assign.CurrentTitle!=assignmentTitle)assign.SetTitle(assignmentTitle,UIControlState.Normal);
                var assignmentValue=assigned?"Assigned":"Not assigned";
                if(assign.AccessibilityValue!=assignmentValue)assign.AccessibilityValue=assignmentValue;
            }
            var remaining=Remaining(row.Skill,now);
            var definition=catalog.Find(row.Skill.Id)?.Use;
            var selected=preparingSkill==row.Skill.Id || selectingTileSkill==row.Skill.Id;
            var text=selectingTileSkill==row.Skill.Id?"Choose a tile":preparingSkill==row.Skill.Id?"Preparing…"
                :remaining>0?$"Cooldown {remaining}s":refreshPending?"Updating…"
                :definition?.Mode==WorldSkillUseMode.Party && !partyAvailable?"Party required":definition is not null?UnavailableReason?.Invoke(row.Skill.Id)??ResourceRestriction?.Invoke(row.Skill.Id)??"Ready":"Learned";
            if(row.Cooldown.Text!=text)row.Cooldown.Text=text;
            if(row.Use is not {} use)continue;
            var title=selected?"Cancel":"Use";
            if(use.CurrentTitle!=title)use.SetTitle(title,UIControlState.Normal);
            var enabled=selected || remaining==0 && canUse?.Invoke(row.Skill.Id)==true;
            if(use.Enabled!=enabled)use.Enabled=enabled;
        }
        UpdateClock();
        var changed=false;
        for(var slot=0;slot<QuickCastSlots;slot++)
        {
            var state=QuickCastAt(slot);
            if(quickCastPresentation[slot]==state)continue;
            quickCastPresentation[slot]=state;
            changed=true;
        }
        if(changed)QuickCastChanged?.Invoke();
    }
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();var w=Bounds.Width;
#if MACCATALYST
        nfloat y=0;
        LayoutDesktopSkills();
#else
        status.Frame=new CGRect(0,0,Math.Max(0,w-94),44);refresh.Frame=new CGRect(w-88,0,88,44);list.Frame=new CGRect(0,50,w,Math.Max(0,Bounds.Height-50));nfloat y=0;
#endif
        foreach(var row in rows)
        {
            var description=row.Description;var textWidth=Math.Max(0,w-70);
            var descriptionHeight=string.IsNullOrEmpty(description.Text)?0:description.SizeThatFits(new CGSize(textWidth,1000)).Height;
            var use=row.Use;
            var columns=Math.Clamp((int)(w/62),1,QuickCastSlots);
#if !MACCATALYST
            var assignmentRows=(QuickCastSlots+columns-1)/columns;
#endif
#if MACCATALYST
            var descriptionTop=50;
            var h=(nfloat)Math.Max(56,descriptionTop+(double)descriptionHeight+6);
            row.View.Frame=new CGRect(0,y,w,h);
#else
            var descriptionTop=use is null?58:80+assignmentRows*48+4;
            var h=(nfloat)Math.Max(use is null?78:144,descriptionTop+(double)descriptionHeight+12);row.View.Frame=new CGRect(0,y,w,h);
#endif
            row.Title.Frame=new CGRect(62,7,textWidth,23);
            row.Cooldown.Frame=new CGRect(62,34,Math.Max(0,textWidth-(use is null?0:72)),24);
            if(use is not null)use.Frame=new CGRect(w-72,28,64,44);
            var assignWidth=(w-8*(columns+1))/columns;
            for(var slot=0;slot<row.Assign.Length;slot++)row.Assign[slot].Frame=new CGRect(8+(slot%columns)*(assignWidth+8),80+(slot/columns)*48,assignWidth,44);
            description.Frame=new CGRect(62,descriptionTop,textWidth,descriptionHeight);
            if(row.Icon is {} icon)icon.Frame=new CGRect(10,12,42,42);
            row.Divider.Frame=new CGRect(8,h-1,w-16,1);y+=h;
        }
        list.ContentSize=new CGSize(w,y);
    }
    protected override void Dispose(bool disposing)
    {if(disposing){clock?.Invalidate();clock?.Dispose();foreach(var image in images.Values)image?.Dispose();button.Dispose();}base.Dispose(disposing);}
}
