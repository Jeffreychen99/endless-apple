using CoreGraphics;
using Endless.Apple.Protocol;
using Endless.Apple.World;
using UIKit;

namespace Endless.Apple.iOS;

internal sealed class NearbyPlayersView : UIScrollView
{
    private readonly PlayerRoster roster=new();
    private readonly List<UIButton> rows=[];
    private readonly UILabel empty=new(){Text="No other players nearby.",Font=EoTypography.Body(16.5f),TextColor=UIColor.FromRGB(240,225,180)};
    private readonly UIImage buttonArt;
    public event Action<WorldActor>? Selected;

    public NearbyPlayersView(UIImage buttonArt)
    {
        this.buttonArt=buttonArt;AccessibilityIdentifier="nearby-players";AddSubview(empty);
    }
    public void Update(IEnumerable<WorldActor> snapshot,int? ownId)
    {
        if(!roster.Update(snapshot,ownId))return;
        foreach(var row in rows){row.RemoveFromSuperview();row.Dispose();}rows.Clear();
        foreach(var actor in roster.Ordered)
        {
            var id=actor.Id;
            var row=new HudButton(){IsTextAction=false,AccessibilityIdentifier=$"nearby-player-{id}",AccessibilityLabel=actor.Name+" · View paperdoll"};
            row.SetTitle(actor.Name,UIControlState.Normal);row.SetTitleColor(UIColor.FromRGB(245,226,177),UIControlState.Normal);
            row.TitleLabel!.Font=EoTypography.Body(16.5f);row.SetBackgroundImage(buttonArt,UIControlState.Normal);
            row.TouchUpInside+=(_,_)=>{if(roster.TryGet(id,out var current) && current is not null)Selected?.Invoke(current);};
            rows.Add(row);AddSubview(row);
        }
        empty.Hidden=rows.Count>0;SetNeedsLayout();
    }
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();empty.Frame=new CGRect(2,4,Bounds.Width-4,44);
        for(var i=0;i<rows.Count;i++)rows[i].Frame=new CGRect(0,i*54,Bounds.Width,48);
        ContentSize=new CGSize(Bounds.Width,Math.Max((double)Bounds.Height,rows.Count*54));
    }
}
