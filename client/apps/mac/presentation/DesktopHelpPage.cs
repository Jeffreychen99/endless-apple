#if MACCATALYST
using System.Text;
using CoreGraphics;
using UIKit;

namespace Endless.Apple.iOS;

internal sealed class DesktopHelpPage:UIScrollView
{
    private enum Kind { Body, Heading, Title, Space, Link }
    private readonly record struct Line(Kind Kind,string Text,string? Target=null);
    private readonly string directory;
    private readonly UIStackView page=new(){Axis=UILayoutConstraintAxis.Vertical,Spacing=3};
    private readonly Dictionary<string,Line[]> topics=new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string,UIButton> links=new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string,string>? files;
    private const int InsetX=16,InsetY=14;
    private bool pageChanged=true;
    private nfloat measuredWidth;
    private static readonly UIColor Ink=UIColor.FromRGB(243,225,183);
    internal string? Topic {get;private set;}
    internal DesktopHelpPage(string root)
    {
        directory=Path.Combine(root,"data","help");
        BackgroundColor=UIColor.FromRGB(55,43,29);
        AddSubview(page);
    }
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();
        if(!pageChanged && measuredWidth==Bounds.Width)return;
        pageChanged=false;measuredWidth=Bounds.Width;
        var width=Math.Max(1,Bounds.Width-2*InsetX);
        var size=page.SystemLayoutSizeFittingSize(new CGSize(width,0),
            (float)UILayoutPriority.Required,(float)UILayoutPriority.FittingSizeLevel);
        page.Frame=new CGRect(InsetX,InsetY,width,size.Height);page.LayoutIfNeeded();
        ContentSize=new CGSize(Bounds.Width,size.Height+2*InsetY);
    }

    private Dictionary<string,string> Files=>files??=(Directory.Exists(directory)?Directory.EnumerateFiles(directory,"*.ehf"):
        Enumerable.Empty<string>()).ToDictionary(path=>Path.GetFileNameWithoutExtension(path)!,StringComparer.OrdinalIgnoreCase);
    private Line[] ReadTopic(string topic)
    {
        if(topics.TryGetValue(topic,out var rows))return rows;
        if(!Files.TryGetValue(topic,out var path))return [new(Kind.Body,"This help topic is unavailable.")];
        return topics[topic]=File.ReadLines(path,Encoding.Latin1).Select(Parse).OfType<Line>().ToArray();
    }
    private static Line? Parse(string raw)
    {
        if(string.IsNullOrWhiteSpace(raw))return null;
        var end=raw.StartsWith('<')?raw.IndexOf('>'):-1;
        if(end<1)return new(Kind.Body,raw);
        var tag=raw[1..end];var text=raw[(end+1)..];
        if(tag.Equals("newline",StringComparison.OrdinalIgnoreCase))return new(Kind.Space,"");
        if(text.Length==0)return null;
        if(tag.StartsWith("link ",StringComparison.OrdinalIgnoreCase))return new(Kind.Link,text,tag[5..]);
        return new(tag.ToLowerInvariant() switch {"bold"=>Kind.Heading,"title"=>Kind.Title,_=>Kind.Body},text);
    }
    internal void ShowTopic(string topic,string? heading=null,string? intro=null)
    {
        Reset(topic);
        if(heading is not null)Add(new(Kind.Title,heading));
        if(!string.IsNullOrEmpty(intro))Add(new(Kind.Body,intro));
        foreach(var row in ReadTopic(topic))Add(row);
    }
    internal void ShowText(string heading,string text)
    {
        Reset(null);Add(new(Kind.Title,heading));Add(new(Kind.Body,text));
    }
    private void Reset(string? topic)
    {
        Topic=topic;links.Clear();pageChanged=true;SetNeedsLayout();
        foreach(var child in page.ArrangedSubviews)
        {page.RemoveArrangedSubview(child);child.RemoveFromSuperview();child.Dispose();}
        ContentOffset=CoreGraphics.CGPoint.Empty;
    }
    private void Add(Line row)
    {
        if(row.Kind==Kind.Space)
        {
            var gap=new UIView();gap.HeightAnchor.ConstraintEqualTo(6).Active=true;page.AddArrangedSubview(gap);
            return;
        }
        if(row.Kind==Kind.Link && row.Target is {} target)
        {
            // The separate agreement button owns consent. File content can only navigate.
            if(target.Equals("globaltosagreed",StringComparison.OrdinalIgnoreCase))return;
            if(Files.ContainsKey(target))
            {
                var link=new HudButton{HorizontalAlignment=UIControlContentHorizontalAlignment.Left};
                link.TitleLabel!.Font=EoTypography.Body(15);
                link.SetTitle(row.Text,UIControlState.Normal);link.SetTitleColor(UIColor.FromRGB(255,207,112),UIControlState.Normal);
                link.HeightAnchor.ConstraintGreaterThanOrEqualTo(24).Active=true;
                link.TouchUpInside+=(_,_)=>ShowTopic(target);
                page.AddArrangedSubview(link);links.TryAdd(target,link);return;
            }
        }
        var label=new UILabel{Text=row.Text,Lines=0,TextColor=Ink,Font=EoTypography.Body(row.Kind switch {Kind.Title=>20,Kind.Heading=>17,_=>15})};
        page.AddArrangedSubview(label);
    }
#if DEBUG
    internal int LoadedTopics=>topics.Count;
    internal bool HasLink(string topic)=>links.ContainsKey(topic);
    internal bool FollowLink(string topic)
    {
        if(!links.TryGetValue(topic,out var button))return false;
        button.SendActionForControlEvents(UIControlEvent.TouchUpInside);return true;
    }
#endif
}
#endif
