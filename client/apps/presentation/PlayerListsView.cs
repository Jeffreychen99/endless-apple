using CoreGraphics;
using UIKit;
using Endless.Apple.Protocol;
using Endless.Apple.World;
namespace Endless.Apple.iOS;

internal sealed class PlayerListsView:UIView
{
    private readonly NearbyPlayersView nearby;
    private readonly PartyMembersView party;
#if MACCATALYST
    private readonly UITableView online=new(){BackgroundColor=UIColor.FromRGB(49,38,22),RowHeight=45};
    private readonly DesktopRosterTable rosterTable;
    private readonly UIImageView rosterHeader=new(){UserInteractionEnabled=false};
#else
    private readonly UIScrollView online=new(){BackgroundColor=UIColor.FromRGB(49,38,22)};
    private readonly List<UILabel> rows=[];
#endif
    private readonly UIButton nearbyTab=new HudButton(),onlineTab=new HudButton(),partyTab=new HudButton(),refresh=new HudButton();
    private readonly UILabel status=Label(14);

#if MACCATALYST
    internal Action? GroupSettingsRequested {get;set;}
    private readonly UIButton filters=new HudButton();
    private bool onlinePending;
    private OnlineRosterFilter filter;
    private string? ownName,ownGuild;
    private IReadOnlyList<string>? knownFriends;
    public event Action<string>? WhisperRequested;
#if DEBUG
    internal void VerifyGuildRoster(params string[] names)
    {
        if(filter!=OnlineRosterFilter.Guild || !rosterTable.Players.Select(p=>p.Name).SequenceEqual(names))
            throw new InvalidOperationException("Guild roster does not match the expected online members.");
    }
#endif
    internal void SelectRosterFilter(OnlineRosterFilter mode){filter=mode;RebuildRows();}
    internal void UpdateRosterContext(string? owner,IReadOnlyList<string>? friends,string? guild=null)
    {
        if(owner==ownName && guild==ownGuild && ReferenceEquals(knownFriends,friends))return;
        ownName=owner;ownGuild=guild;knownFriends=friends;
        if(current is not null)RebuildRows();
    }
#endif
    private readonly ClassCatalog classes;
    private WorldOnlinePlayers? current;
    private string onlineSummary="Refresh to load online players.";
    public bool OnlineVisible {get;private set;}
    public bool PartyVisible {get;private set;}
    public event Action<WorldParty>? LeaveRequested;
    public event Action<WorldParty,WorldPartyMember>? RemoveRequested;
    public Func<WorldParty,WorldPartyMember,bool>? CanRemovePartyMember {get=>party.CanRemove;set=>party.CanRemove=value;}
    public void UpdateParty(WorldParty? value,bool canLeave,string? message)=>party.Update(value,canLeave,message);
    public event Action<WorldActor>? Selected;
    public event Action? ModeChanged,RefreshRequested;
    private static UILabel Label(float size)=>new(){Font=EoTypography.Body(size),TextColor=UIColor.FromRGB(245,225,178),Lines=0};
    public PlayerListsView(string root,UIImage button)
    {
        classes=ClientAssets.For(root).Store.Classes;
#if MACCATALYST
        party=new(button,ClientAssets.For(root).MapName,new DesktopHudArt(root).Crop(42,0,0,477,18));
#else
        party=new(button);
#endif
        party.LeaveRequested+=value=>LeaveRequested?.Invoke(value);party.RemoveRequested+=(group,member)=>RemoveRequested?.Invoke(group,member);nearby=new(button);nearby.Selected+=actor=>Selected?.Invoke(actor);
        AddSubviews(nearby,online,party,status,nearbyTab,onlineTab,partyTab,refresh);online.AccessibilityIdentifier="online-players";status.AccessibilityIdentifier="online-players-status";
        foreach(var (b,text,id) in new[]{(nearbyTab,"Nearby","players-nearby-tab"),(onlineTab,"Online","players-online-tab"),(partyTab,"Party","players-party-tab"),(refresh,"Refresh","online-players-refresh")})
        {b.SetBackgroundImage(button,UIControlState.Normal);b.SetTitle(text,UIControlState.Normal);EoTypography.StyleAction(b,16.5f);b.SetTitleColor(UIColor.FromRGB(245,225,178),UIControlState.Normal);b.SetTitleColor(UIColor.FromRGB(143,123,87),UIControlState.Disabled);b.AccessibilityIdentifier=id;}
        nearbyTab.TouchUpInside+=(_,_)=>SetMode(false);onlineTab.TouchUpInside+=(_,_)=>SetMode(true);partyTab.TouchUpInside+=(_,_)=>SetPartyMode();refresh.TouchUpInside+=(_,_)=>{
#if MACCATALYST
            if(PartyVisible){GroupSettingsRequested?.Invoke();return;}
#endif
            RefreshRequested?.Invoke();
        };
#if MACCATALYST
        rosterTable=new DesktopRosterTable(classes,name=>WhisperRequested?.Invoke(name));online.Source=rosterTable;
        rosterHeader.Image=new DesktopHudArt(root).Crop(36,0,0,485,18);
        rosterHeader.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;
        AddSubview(rosterHeader);online.BackgroundColor=UIColor.Clear;
        online.SeparatorStyle=UITableViewCellSeparatorStyle.None;
        filters.SetTitle("Everyone",UIControlState.Normal);
        filters.SetBackgroundImage(button,UIControlState.Normal);filters.AccessibilityLabel="Filter online players";
        filters.ShowsMenuAsPrimaryAction=true;AddSubview(filters);
#endif
        UpdateOnline(null,false,null);RefreshMode();
    }
    internal void SetMode(bool onlineMode)
    {
        if(OnlineVisible==onlineMode && !PartyVisible)return;
        PartyVisible=false;
        OnlineVisible=onlineMode;RefreshMode();ModeChanged?.Invoke();if(onlineMode)RefreshRequested?.Invoke();
    }
    internal void SetPartyMode(){if(PartyVisible)return;PartyVisible=true;OnlineVisible=false;RefreshMode();ModeChanged?.Invoke();}
    private void RefreshMode()
    {
#if MACCATALYST
        filters.Hidden=rosterHeader.Hidden=!OnlineVisible;
#endif
        nearby.Hidden=OnlineVisible || PartyVisible;party.Hidden=!PartyVisible;online.Hidden=refresh.Hidden=!OnlineVisible;status.Hidden=PartyVisible;status.Text=OnlineVisible?RosterSummary:"Tap a player to view their paperdoll.";nearbyTab.Selected=!OnlineVisible && !PartyVisible;onlineTab.Selected=OnlineVisible;partyTab.Selected=PartyVisible;SetNeedsLayout();
#if MACCATALYST
        refresh.Hidden=!OnlineVisible && !PartyVisible;
        refresh.SetTitle(PartyVisible?"Settings":"Refresh",UIControlState.Normal);
        refresh.Enabled=PartyVisible || !onlinePending;
#endif
    }
    public void Update(IEnumerable<WorldActor> snapshot,int? ownId)=>nearby.Update(snapshot,ownId);
    public void UpdateOnline(WorldOnlinePlayers? snapshot,bool pending,string? message)
    {
#if MACCATALYST
        onlinePending=pending;refresh.Enabled=PartyVisible || !pending;
#else
        refresh.Enabled=!pending;
#endif
        onlineSummary=message??(snapshot is null?"Refresh to load online players.":snapshot.Entries.Count==0?"No players reported online.":$"{snapshot.Entries.Count} players online");if(OnlineVisible)status.Text=RosterSummary;
        if(ReferenceEquals(current,snapshot))return;
        current=snapshot;RebuildRows(preservePosition:true);
    }
    private void RebuildRows(bool preservePosition=false)
    {
        var snapshot=current;
        IEnumerable<WorldOnlinePlayer>? entries=snapshot?.Entries;
#if MACCATALYST
        var guild=ownGuild??snapshot?.GuildFor(ownName);
        if(filter==OnlineRosterFilter.Guild && guild is null || filter==OnlineRosterFilter.Friends && knownFriends is null)filter=OnlineRosterFilter.All;
        string Title(OnlineRosterFilter mode)=>mode switch{OnlineRosterFilter.Guild=>"My guild",OnlineRosterFilter.Friends=>"Friends",_=>"Everyone"};
        var options=Enum.GetValues<OnlineRosterFilter>().Select(mode=>
        {
            var action=UIAction.Create(Title(mode),null,null,_=>SelectRosterFilter(mode));
            action.State=mode==filter?UIMenuElementState.On:UIMenuElementState.Off;
            if(mode==OnlineRosterFilter.Guild && guild is null || mode==OnlineRosterFilter.Friends && knownFriends is null)
                action.Attributes=UIMenuElementAttributes.Disabled;
            return action;
        }).ToArray();
        filters.Menu=UIMenu.Create(options);filters.SetTitle(Title(filter),UIControlState.Normal);
        entries=snapshot?.Visible(filter,ownName,knownFriends,ownGuild);
        rosterTable.Owner=ownName;rosterTable.Players=entries?.ToArray()??[];online.ReloadData();
        if(OnlineVisible)status.Text=RosterSummary;
#else
        foreach(var row in rows){row.RemoveFromSuperview();row.Dispose();}rows.Clear();
        if(entries is not null)foreach(var player in entries)
        {
            var row=Label(16);row.AccessibilityIdentifier=$"online-player-{rows.Count}";
            var details=new[]{player.Title,classes.Find(player.ClassId),player.Guild}.Where(s=>!string.IsNullOrWhiteSpace(s));
            row.Text=player.Name+"\n"+string.Join(" · ",details);rows.Add(row);online.AddSubview(row);
        }
#endif
        if(!preservePosition)online.ContentOffset=CGPoint.Empty;
        SetNeedsLayout();
    }
    private string RosterSummary
    {
        get
        {
#if MACCATALYST
            if(refresh.Enabled && filter!=OnlineRosterFilter.All && current is not null)
                return $"{rosterTable.Players.Length} of {current.Entries.Count} players online";
#endif
            return onlineSummary;
        }
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing)
        {
#if MACCATALYST
            online.Source=null;rosterTable.Dispose();rosterHeader.Image?.Dispose();
#else
            foreach(var row in rows)row.Dispose();
#endif
            nearby.Dispose();party.Dispose();
        }
        base.Dispose(disposing);
    }
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();var w=Bounds.Width;
#if MACCATALYST
        var scale=w/485;
        nearbyTab.Frame=new CGRect(3*scale,0,59*scale,24*scale);
        onlineTab.Frame=new CGRect(65*scale,0,59*scale,24*scale);
        partyTab.Frame=new CGRect(127*scale,0,59*scale,24*scale);
        filters.Frame=new CGRect(189*scale,0,85*scale,24*scale);
        status.Frame=new CGRect(279*scale,0,99*scale,24*scale);
        status.Font=EoTypography.Body(10*scale);status.AdjustsFontSizeToFitWidth=true;
        refresh.Frame=new CGRect(381*scale,0,67*scale,24*scale);
        foreach(var b in new[]{nearbyTab,onlineTab,partyTab,filters,refresh})EoTypography.StyleAction(b,12*scale);
        rosterHeader.Frame=new CGRect(0,26*scale,w,18*scale);
        online.Frame=new CGRect(20*scale,44*scale,437*scale,Math.Max(0,Bounds.Height-44*scale));
        online.RowHeight=17*scale;
        nearby.Frame=party.Frame=new CGRect(3*scale,26*scale,w-8*scale,Math.Max(0,Bounds.Height-26*scale));
#else
        var tab=(w-12)/3;
        nearbyTab.Frame=new CGRect(0,0,tab,44);onlineTab.Frame=new CGRect(tab+6,0,tab,44);partyTab.Frame=new CGRect((tab+6)*2,0,tab,44);
        nearby.Frame=new CGRect(0,96,w,Math.Max(0,Bounds.Height-96));status.Frame=new CGRect(0,49,OnlineVisible?w-96:w,40);refresh.Frame=new CGRect(w-88,48,88,44);
        party.Frame=new CGRect(0,49,w,Math.Max(0,Bounds.Height-49));
        online.Frame=new CGRect(0,96,w,Math.Max(0,Bounds.Height-96));
        nfloat y=0;
        foreach(var row in rows){var h=(nfloat)Math.Max(48,row.SizeThatFits(new CGSize(w-20,nfloat.MaxValue)).Height+10);row.Frame=new CGRect(10,y+5,w-20,h-10);y+=h;}
        online.ContentSize=new CGSize(w,y+8);
#endif
    }
}
