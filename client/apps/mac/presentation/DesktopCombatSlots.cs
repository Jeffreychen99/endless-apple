#if MACCATALYST
using CoreGraphics;
using Endless.Apple.Protocol;
using Endless.Apple.World;
using UIKit;
namespace Endless.Apple.iOS;

// Windows 78a894 lays out three attack cells at (111,339) and three passive
// cells at (260,339), each 45 pixels wide, over the original GFX002/87 board.
internal sealed class DesktopCombatSlots(string root,RechargedWorldState world,SkillsView skills):
    DesktopBitmapPanel(root,87,new CGRect(100,328,485,119))
{
    protected override bool Draggable=>false;
    private SkillCatalog catalog=>skills.Catalog;
    private UILabel? selectionNotice;
    private string DefaultNotice=>world.CombatSlotStatus??"Drag a learned skill into an attack or passive slot.";
    private void Inspect(UIView view,int id)
    {
        if(catalog.Find(id) is not {} skill)return;
        void Show(){if(selectionNotice is not null)selectionNotice.Text=skill.Name+"\n"+skill.Description;}
        view.AddGestureRecognizer(new UIHoverGestureRecognizer(g=>
        {
            if(g.State==UIGestureRecognizerState.Began)Show();
            else if(g.State is UIGestureRecognizerState.Ended or UIGestureRecognizerState.Cancelled)
            {if(selectionNotice is not null)selectionNotice.Text=DefaultNotice;}
        }));
    }
    private readonly List<UIView> transient=[];
    private readonly List<(UIButton Button,CombatSlotGroup Group,int Index)> targets=[];
    private (CombatSlots?,WorldSkills?,bool,string?) displayed;
#if DEBUG
    private CombatSlots? previewSlots;
    private WorldSkills? previewSkills;
    internal void Preview(CombatSlots slots,WorldSkills roster)
    {previewSlots=slots;previewSkills=roster;}
    private CombatSlots? Slots=>previewSlots??world.EquippedCombatSkills;
    private WorldSkills? Roster=>previewSkills??world.Skills;
#else
    private CombatSlots? Slots=>world.EquippedCombatSkills;
    private WorldSkills? Roster=>world.Skills;
#endif
    private T Track<T>(T view) where T:UIView {transient.Add(view);return view;}
    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        DismissButton("Close",new CGRect(401,91,65,22),()=>DismissViewController(false,null));
        Draw();
    }
    internal void Refresh()
    {
        if(IsViewLoaded && displayed!=(world.EquippedCombatSkills,world.Skills,world.CombatSlotPending,world.CombatSlotStatus))Draw();
    }
    internal bool Drop(int id,CGPoint point)
    {
        if(ViewIfLoaded?.Window is not {} window)return false;
        foreach(var target in targets)
        {
            if(!target.Button.Bounds.Contains(target.Button.ConvertPointFromView(point,window)))continue;
            if(!world.CombatSlotPending)Edit(target.Group,target.Index,id);
            return true;
        }
        return false;
    }
    private void Draw()
    {
        targets.Clear();
        foreach(var view in transient){view.RemoveFromSuperview();view.Dispose();}
        transient.Clear();
        displayed=(world.EquippedCombatSkills,world.Skills,world.CombatSlotPending,world.CombatSlotStatus);
        selectionNotice=Track(Text(DefaultNotice,new CGRect(309,8,151,73)));
        selectionNotice.Lines=4;
        if(Slots is {} snapshot)
        {
            foreach(var group in Enum.GetValues<CombatSlotGroup>())
            for(int index=0;index<3;index++)
            {
                int slot=index,old=snapshot.Row(group)[index];
                var button=Track(Button("",new CGRect((group==CombatSlotGroup.Attack?11:160)+45*index,11,43,38)));
                button.AccessibilityLabel=$"{group} slot {index+1}: {catalog.Find(old)?.Name??"Empty"}";
                button.SetImage(skills.Icon(catalog.Find(old)?.Icon??0),UIControlState.Normal);
                button.ImageView!.ContentMode=UIViewContentMode.ScaleAspectFit;
                button.ImageView.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;
                var choices=new List<UIMenuElement>();
                foreach(var entry in Roster?.Entries??[])
                {
                    if(entry.Id==old || catalog.Find(entry.Id) is not {} skill || skill.CombatGroup!=group)continue;
                    choices.Add(UIAction.Create(skill.Name,null,null,_=>Edit(group,slot,entry.Id)));
                }
                if(old>0)choices.Add(UIAction.Create("Remove skill",null,null,_=>Edit(group,slot,0)));
                button.Enabled=choices.Count>0 && !world.CombatSlotPending;
                button.Menu=UIMenu.Create(choices.ToArray());button.ShowsMenuAsPrimaryAction=true;
                button.AddGestureRecognizer(new UITapGestureRecognizer(()=>
                {if(old>0)Edit(group,slot,0);}){ButtonMaskRequired=UIEventButtonMask.Secondary});
                Inspect(button,old);targets.Add((button,group,slot));
            }
        }
        else selectionNotice.Text="Waiting for the server’s equipped skills.";
        var palette=Track(new UIScrollView{Frame=new CGRect(13,65,284,45),AlwaysBounceHorizontal=true});
        Canvas.AddSubview(palette);int count=0;
        foreach(var entry in Roster?.Entries??[])
        {
            if(catalog.Find(entry.Id) is not {CombatGroup:not null} skill)continue;
            var icon=new UIImageView(skills.Icon(skill.Icon)){Frame=new CGRect(count++*44,0,38,38),
                ContentMode=UIViewContentMode.ScaleAspectFit,AccessibilityLabel=skill.Name};
            icon.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;
            skills.EnableDesktopSpellDrag(icon,entry.Id);Inspect(icon,entry.Id);
            icon.AddGestureRecognizer(new UITapGestureRecognizer(()=>selectionNotice.Text=skill.Name));
            palette.AddSubview(icon);
        }
        palette.ContentSize=new CGSize(count*44,40);
    }
    private void Edit(CombatSlotGroup group,int index,int skill)
    {
        if(!world.RequestCombatSlot(group,index,skill))
        {if(selectionNotice is not null)selectionNotice.Text="This skill cannot be placed in that slot right now.";}
        else Refresh();
    }
}
public sealed partial class GameHudView
{
    private DesktopCombatSlots? combatSlots;
#if DEBUG
    internal void PreviewCombatSlots()
    {
        var ids=Enum.GetValues<CombatSlotGroup>().SelectMany(group=>
            Enumerable.Range(1,skills.Catalog.Count).Where(id=>skills.Catalog.Find(id)?.CombatGroup==group).Take(6)).ToArray();
        var roster=WorldSkills.Parse([241,103,..ids.SelectMany(id=>EoWire.Number(id,2).Concat(EoWire.Number(0,2)))]);
        skills.Update(roster,false,null);
        var attack=ids.First(id=>skills.Catalog.Find(id)?.CombatGroup==CombatSlotGroup.Attack);
        var passive=Enumerable.Range(1,skills.Catalog.Count).FirstOrDefault(id=>skills.Catalog.Find(id)?.CombatGroup==CombatSlotGroup.Passive);
        var world=new RechargedWorldState(1);
        BindCombatSlots(world);
        combatSlots=new(desktopAssetRoot,world,skills){ModalPresentationStyle=UIModalPresentationStyle.OverFullScreen};
        combatSlots.Preview(new([attack,0,0],[passive,0,0]),roster);
        Window?.RootViewController?.PresentViewController(combatSlots,false,()=>
            CaptureDesktopPreview("eo-combat-slots-offline"));

    }
#endif
    internal void BindCombatSlots(RechargedWorldState world)
    {
        skills.DropCombatSkill=(id,point)=>combatSlots?.Drop(id,point)==true;
        world.EventLabel=id=>dialogs?.Label(id);
        world.SkillStatusLookup=id=>skills.Catalog.Find(id)?.Status;
        world.CombatSkillGroup=id=>skills.Catalog.Find(id)?.CombatGroup;
        skills.OpenCombatSlots=()=>
        {
            if(Window?.RootViewController is not {} host || host.PresentedViewController is not null)return;
            if(world.Skills is null)world.RequestSkills();
            StopControls();
            combatSlots=new(desktopAssetRoot,world,skills){ModalPresentationStyle=UIModalPresentationStyle.OverFullScreen,ModalInPresentation=true};
            host.PresentViewController(combatSlots,true,null);
        };
    }
    internal void UpdateCombatSlots()
    {
        if(combatSlots is not {} panel)return;
        if(panel.PresentingViewController is null && panel.ViewIfLoaded?.Window is null){combatSlots=null;panel.Dispose();return;}
        if(sceneLocked){combatSlots=null;panel.DismissViewController(false,panel.Dispose);return;}
        panel.Refresh();
    }
}
#endif
