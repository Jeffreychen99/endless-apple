#if MACCATALYST
using Foundation;
using UIKit;
using Endless.Apple.Protocol;
using Endless.Apple.World;
namespace Endless.Apple.iOS;

internal sealed class DesktopRosterTable(ClassCatalog classes,Action<string> whisper):UITableViewSource
{
    internal WorldOnlinePlayer[] Players {get;set;}=[];
    internal string? Owner {get;set;}
    public override nint RowsInSection(UITableView table,nint section)=>Players.Length;
    public override UITableViewCell GetCell(UITableView table,NSIndexPath index)
    {
        var cell=table.DequeueReusableCell("online-player") as RosterCell??new RosterCell();
        var player=Players[index.Row];
        cell.BackgroundColor=table.BackgroundColor;
        cell.SetPlayer(player.Name,player.Title,player.Guild,classes.Find(player.ClassId)??"");
        bool self=string.Equals(player.Name,Owner,StringComparison.OrdinalIgnoreCase);
        cell.SelectionStyle=self?UITableViewCellSelectionStyle.None:UITableViewCellSelectionStyle.Default;
        cell.AccessibilityTraits=self?UIAccessibilityTrait.StaticText:UIAccessibilityTrait.Button;
        cell.AccessibilityLabel=self?player.Name:$"Whisper to {player.Name}";
        cell.AccessibilityIdentifier=$"online-player-{index.Row}";
        return cell;
    }
    public override void RowSelected(UITableView table,NSIndexPath index)
    {
        table.DeselectRow(index,false);
        var player=Players[index.Row];
        if(!string.Equals(player.Name,Owner,StringComparison.OrdinalIgnoreCase))whisper(player.Name);
    }
    private sealed class RosterCell:UITableViewCell
    {
        private readonly UILabel[] columns=Enumerable.Range(0,4).Select(_=>new UILabel
        {
            Font=EoTypography.Body(13),TextColor=UIColor.FromRGB(246,226,175),
            AdjustsFontSizeToFitWidth=true,MinimumScaleFactor=.7f,LineBreakMode=UILineBreakMode.TailTruncation
        }).ToArray();
        public RosterCell():base(UITableViewCellStyle.Default,"online-player"){ContentView.AddSubviews(columns);}
        internal void SetPlayer(string name,string title,string guild,string job)
        {
            string[] values=[name,title,guild,job];
            for(int i=0;i<columns.Length;i++)columns[i].Text=values[i];
            SetNeedsLayout();
        }
        public override void LayoutSubviews()
        {
            base.LayoutSubviews();
            var scale=ContentView.Bounds.Width/437;
            int[] starts=[0,135,287,335],widths=[129,145,42,96];
            for(int i=0;i<columns.Length;i++)
            {
                columns[i].Font=EoTypography.Body(11*scale);
                columns[i].Frame=new CoreGraphics.CGRect(starts[i]*scale,0,widths[i]*scale,ContentView.Bounds.Height);
            }
        }
    }
}
#endif
