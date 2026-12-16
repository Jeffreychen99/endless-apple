#if MACCATALYST
using CoreGraphics;
using Endless.Apple.Protocol;
using UIKit;
namespace Endless.Apple.iOS;

internal sealed partial class DesktopClassProgress
{
    private readonly int[] deltas=new int[6];
    private void DrawTraining()
    {
        if(selected!=world.ConfirmedClassId || world.Attributes is not {} attributes || world.Points is not {} points)
        {
            Show(Text("Select your current class to train.",new CGRect(146,75,220,35)));return;
        }
        var available=Show(Text("",new CGRect(148,187,216,21)));
        var bars=new List<(CharacterAttribute Stat,UISlider Slider,UILabel Label)>();
        var apply=Show(Button("Apply",new CGRect(285,211,95,31),Review));
        var reset=Show(Button("Reset",new CGRect(24,211,95,31),()=>{Array.Clear(deltas);Draw();}));
        void Update()
        {
            int remaining=points.StatPoints-deltas.Sum();
            foreach(var (stat,bar,label) in bars)
            {
                int own=deltas[(int)stat],value=WorldStatTraining.Value(attributes,stat);
                bar.MaxValue=Math.Min(64008-value,own+remaining);bar.Value=own;
                bar.Enabled=!world.StatSpendPending && bar.MaxValue>0;
                label.Text=$"{stat.DisplayName()[..3].ToUpperInvariant()}  {value+own}";
            }
            available.Text=world.StatSpendPending?world.StatSpendStatus:$"{remaining:N0} points available";
            apply.Enabled=StatAllocation.From(deltas) is {} allocation && world.CanSpendStatAllocation(allocation);
            reset.Enabled=deltas.Sum()>0;
        }
        int row=0;
        foreach(var stat in WorldStatTraining.WireOrder)
        {
            int y=48+row++*23;
            var label=Show(Text("",new CGRect(147,y,75,24)));
            var bar=Show(new UISlider{Frame=new CGRect(224,y,135,24),AccessibilityLabel=stat.DisplayName()});
            Canvas.AddSubview(bar);bars.Add((stat,bar,label));
            bar.ValueChanged+=(_,_)=>{deltas[(int)stat]=(int)Math.Round(bar.Value);Update();};
        }
        Update();
    }
    private void Review()
    {
        var allocation=StatAllocation.From(deltas);
        if(allocation is null || !world.CanSpendStatAllocation(allocation) || PresentedViewController is not null)return;
        var attrs=world.Attributes;var points=world.Points;
        var list=Enum.GetValues<CharacterAttribute>().Where(s=>allocation[s]>0).Select(s=>$"{s.DisplayName()} +{allocation[s]}");
        new DesktopConfirmation(null,"Apply attribute points?",string.Join("\n",list),"Apply",()=>
        {
            if(attrs==world.Attributes && points==world.Points && world.RequestStatAllocation(allocation))Array.Clear(deltas);
            Refresh();
        },()=>{}).Open(this);
    }
}
#endif
