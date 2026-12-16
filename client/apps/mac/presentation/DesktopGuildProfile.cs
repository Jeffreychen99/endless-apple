#if MACCATALYST
using CoreGraphics;
using Endless.Apple.Protocol;
using Endless.Apple.World;
using UIKit;

namespace Endless.Apple.iOS;

/// <summary>Guild profile and roster use native labels, without reloading a browser for each receipt.</summary>
internal sealed class DesktopGuildProfile(string root,DialogCatalog? labels):UIScrollView
{
    private readonly UIStackView content=new(){Axis=UILayoutConstraintAxis.Vertical,Spacing=7};
    private WorldGuildInformation? shown;
    private UIStackView? memberSection;
    private UILabel? memberHeading;
    private readonly List<MemberRow> memberRows=[];
    private double measuredWidth;
#if DEBUG
    private int layoutMeasurements;
#endif

    private sealed record MemberRow(UIStackView View,UILabel Position,UILabel Name,UILabel Rank,UILabel Seen)
    {
        internal void Update(WorldGuildMember member,WorldGuildMember? previous)
        {
            if(member.RankPosition!=previous?.RankPosition)Position.Text=member.RankPosition?.ToString()??"";
            if(member.Name!=previous?.Name)Name.Text=member.Name;
            if(member.Rank!=previous?.Rank)Rank.Text=member.Rank;
            if(member.Activity!=previous?.Activity)
                Seen.Text=member.Activity switch {0=>"Online",1=>"Today",2=>"1 day ago",_=>$"{member.Activity-1} days ago"};
        }
        internal void Remove(UIStackView owner)
        {
            owner.RemoveArrangedSubview(View);View.RemoveFromSuperview();
            Position.Dispose();Name.Dispose();Rank.Dispose();Seen.Dispose();View.Dispose();
        }
    }
    internal void Update(WorldGuildInformation profile)
    {
        if(ReferenceEquals(shown,profile))return;
        var previous=shown;
        var preserve=previous?.Tag==profile.Tag;
        shown=profile;
        if(previous?.Members is {} oldRoster && profile.Members is {} newRoster &&
            previous with {Members=newRoster}==profile)
        {
            if(!ReferenceEquals(oldRoster,newRoster))UpdateMembers(newRoster,oldRoster);
            return;
        }
        if(memberSection is {} oldSection)
            foreach(var row in memberRows)row.Remove(oldSection);
        memberRows.Clear();memberSection=null;
        memberHeading?.Dispose();memberHeading=null;
        foreach(var child in content.ArrangedSubviews)
        {content.RemoveArrangedSubview(child);child.RemoveFromSuperview();child.Dispose();}
        if(content.Superview is null)AddSubview(content);
        BackgroundColor=UIColor.FromRGB(68,53,38);
        Label($"{profile.Name} [{profile.Tag}]",true);
        if(profile.Banner is {} banner)
        {
            var emblem=new DesktopGuildEmblem(root);
            emblem.Update(profile.Tag,banner);
            content.AddArrangedSubview(emblem);
        }
        Field(labels?.Label(741)??"Founder:",profile.Founder.Length==0?"Unclaimed":profile.Founder);
        if(profile.Since.Length>0)Field(labels?.Label(742)??"Since:",profile.Since);
        if(profile.BankRating is int bank)
            Field(labels?.Label(743)??"Bank:",bank is >=0 and <5?labels?.Label(744+bank)??bank.ToString():bank.ToString());
        if(profile.Level is int level)
            Field("Guild level:",profile.LevelProgress is int progress?$"{level} ({progress:N0} / 100,000)":level.ToString());
        if(profile.Members is {} roster)
        {
            memberSection=new UIStackView{Axis=UILayoutConstraintAxis.Vertical,Spacing=content.Spacing};
            memberHeading=Text("",true);memberSection.AddArrangedSubview(memberHeading);
            memberSection.AddArrangedSubview(CreateRow("#","Name","Title","Last seen").View);
            content.AddArrangedSubview(memberSection);
            UpdateMembers(roster,null);
        }
        Label("Guild description",true);Label(profile.Description);
        if(profile.Ranks.Count>0)
        {
            Label("Ranking system",true);
            foreach(var rank in profile.Ranks)
                Label($"{rank.Position}. {rank.Title}{(rank.Position switch{1=>" +++",2=>" ++",3=>" +",_=>""})}");
        }
        if(!preserve)ContentOffset=CGPoint.Empty;
        InvalidateContentSize();
    }
    private void UpdateMembers(IReadOnlyList<WorldGuildMember> roster,IReadOnlyList<WorldGuildMember>? previous)
    {
        var section=memberSection!;
        var changed=roster.Count!=previous?.Count;
        if(changed)memberHeading!.Text=$"Members ({roster.Count})";
        while(memberRows.Count>roster.Count)
        {
            var row=memberRows[^1];
            row.Remove(section);memberRows.RemoveAt(memberRows.Count-1);
        }
        for(int i=0;i<roster.Count;i++)
        {
            if(i==memberRows.Count)
            {
                var row=CreateRow("","","","");
                memberRows.Add(row);section.AddArrangedSubview(row.View);
            }
            var old=previous is not null && i<previous.Count?previous[i]:null;
            if(roster[i]!=old)
            {
                memberRows[i].Update(roster[i],old);
                changed=true;
            }
        }
        if(changed)InvalidateContentSize();
    }

    private static MemberRow CreateRow(string position,string name,string rank,string seen)
    {
        var view=new UIStackView{Axis=UILayoutConstraintAxis.Horizontal,Spacing=10,
            Alignment=UIStackViewAlignment.Top};
        var row=new MemberRow(view,Text(position),Text(name),Text(rank),Text(seen));
        view.AddArrangedSubview(row.Position);view.AddArrangedSubview(row.Name);
        view.AddArrangedSubview(row.Seen);view.AddArrangedSubview(row.Rank);
        row.Position.WidthAnchor.ConstraintEqualTo(32).Active=true;
        row.Name.WidthAnchor.ConstraintEqualTo(row.Seen.WidthAnchor).Active=true;
        row.Rank.WidthAnchor.ConstraintEqualTo(row.Seen.WidthAnchor).Active=true;
        return row;
    }
    private static UILabel Text(string value,bool heading=false)=>new(){Text=value,Lines=0,
        Font=EoTypography.Body(heading?18:14),TextColor=UIColor.FromRGB(245,222,180)};
    private void Label(string value,bool heading=false)=>content.AddArrangedSubview(Text(value,heading));
    private void Field(string label,string value)=>Label($"{label.TrimEnd()} {value}");
    private void InvalidateContentSize()
    {
        measuredWidth=0;SetNeedsLayout();
    }

    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        var width=Math.Max(1,Bounds.Width-32);
        if(measuredWidth!=width)
        {
            measuredWidth=width;
#if DEBUG
            layoutMeasurements++;
#endif
            var height=content.SystemLayoutSizeFittingSize(new CGSize(width,0),(float)UILayoutPriority.Required,
                (float)UILayoutPriority.FittingSizeLevel).Height;
            content.Frame=new CGRect(16,16,width,height);ContentSize=new CGSize(Bounds.Width,height+32);
        }
        var offset=new CGPoint(0,Math.Clamp(ContentOffset.Y,0,Math.Max(0,ContentSize.Height-Bounds.Height)));
        if(ContentOffset!=offset)ContentOffset=offset;
    }
#if DEBUG
    internal void VerifyProfile()
    {
        if(shown is not {} profile)throw new InvalidOperationException("Missing guild profile.");
        var before=GC.GetAllocatedBytesForCurrentThread();
        for(var i=0;i<10000;i++)Update(profile);
        if(GC.GetAllocatedBytesForCurrentThread()!=before)throw new InvalidOperationException("Unchanged guild profile allocates.");
        var members=Enumerable.Range(1,500).Select(index=>new WorldGuildMember($"Member {index}","recruit",0){RankPosition=8}).ToArray();
        var withRoster=profile with {Members=members};
        Update(withRoster);LayoutIfNeeded();
        var originalRow=memberRows[251];
        var revised=(WorldGuildMember[])members.Clone();revised[251]=revised[251] with {Rank="leader",Activity=1,RankPosition=1};
        var beforeEdit=GC.GetAllocatedBytesForCurrentThread();
        Update(withRoster with {Members=revised});
        var editBytes=GC.GetAllocatedBytesForCurrentThread()-beforeEdit;
        if(!ReferenceEquals(memberRows[251],originalRow) || originalRow.Rank.Text!="leader" || originalRow.Position.Text!="1" ||
            originalRow.Seen.Text!="Today" || memberRows.Count!=500)
            throw new InvalidOperationException("A guild roster update did not reuse its native row.");
        LayoutIfNeeded();
        var measurements=layoutMeasurements;
        ContentOffset=new CGPoint(0,180);
        SetNeedsLayout();LayoutIfNeeded();
        if(layoutMeasurements!=measurements || ContentOffset.Y!=180)
            throw new InvalidOperationException("Scrolling caused an unnecessary guild roster layout measurement.");
        Console.WriteLine($"PASS: Guild member edit reused all 500 native rows ({editBytes} managed bytes). Scrolling reused the measured height.");
        Update(profile);LayoutIfNeeded();
        using var render=new UIGraphicsImageRenderer(Bounds.Size);
        using var image=render.CreateImage(_=>DrawViewHierarchy(Bounds,true));
        using var png=image.AsPNG();File.WriteAllBytes("/tmp/mac-guild-profile-native.png",png!.ToArray());
    }
#endif
}
#endif
