#if MACCATALYST
using CoreGraphics;
using UIKit;
using Endless.Apple.Protocol;
namespace Endless.Apple.iOS;

internal sealed partial class SkillsView
{
    internal Action? OpenCombatSlots;
    internal Func<int,CGPoint,bool>? DropCombatSkill;
    private readonly UIButton combatSlotsButton=new HudButton();
    private QuickCastButton[] desktopSlots=[];
    private UIImageView? draggedSpell;
    private readonly ItemDescriptor?[] desktopItems=new ItemDescriptor?[QuickCastSlots];
    internal ItemDescriptor? DesktopItem(int slot)=>desktopItems[slot];
    internal Func<int,UIImage?>? DesktopItemIcon {get;set;}
    private void SetDesktopBinding(int slot,int? spell,ItemDescriptor? item)
    {
        SetQuickCast(slot,spell);
        desktopItems[slot]=item;
        preferences?.WriteItem(slot,item);
    }
    private int DesktopSlotAt(CGPoint windowPoint)
    {
        return Array.FindIndex(desktopSlots,button=>button.Window is not null &&
            button.Superview is {Hidden:false} parent && !(parent==this && Hidden) &&
            button.Bounds.Contains(button.ConvertPointFromView(windowPoint,Window)));
    }
    internal bool BindDesktopItem(ItemDescriptor item,CGPoint point)
    {
        var slot=DesktopSlotAt(point);
        if(slot<0)return false;
        SetDesktopBinding(slot,null,item);
        QuickCastChanged?.Invoke();
        return true;
    }
    internal void BindDesktopHotkeys(QuickCastButton[] slots)
    {
        desktopSlots=slots;
        combatSlotsButton.SetBackgroundImage(button,UIControlState.Normal);combatSlotsButton.SetTitle("Combat slots",UIControlState.Normal);
        combatSlotsButton.TitleLabel!.Font=EoTypography.Body(14);
        combatSlotsButton.TouchUpInside+=(_,_)=>OpenCombatSlots?.Invoke();AddSubview(combatSlotsButton);
        for(var i=0;i<slots.Length;i++)
        {
            var source=i;var button=slots[i];
            AddSubview(button);
            button.AddGestureRecognizer(new UIPanGestureRecognizer(g=>
                DragSpell(g,quickCastIds[source],source)));
            var clear=new UITapGestureRecognizer(_=>
            {
                SetDesktopBinding(source,null,null);
                QuickCastChanged?.Invoke();
                UpdateCooldowns();
            }){ButtonMaskRequired=UIEventButtonMask.Secondary};
            button.AddGestureRecognizer(clear);
        }
    }
    internal void EnableDesktopSpellDrag(UIImageView icon,int skill)
    {
        icon.UserInteractionEnabled=true;
        icon.AddGestureRecognizer(new UIPanGestureRecognizer(g=>DragSpell(g,skill,null)));
    }
    private void DragSpell(UIPanGestureRecognizer gesture,int? spell,int? source)
    {
        var item=source is {} from?desktopItems[from]:null;
        if(item is null && (spell is not {} id || current?.Entries.Any(s=>s.Id==id)!=true)){EndDrag();return;}
        var window=gesture.View?.Window;
        if(window is null){EndDrag();return;}
        var point=gesture.LocationInView(window);
        if(gesture.State==UIGestureRecognizerState.Began)
        {
            EndDrag();
            draggedSpell=new UIImageView(item is {} held?DesktopItemIcon?.Invoke(held.ItemId):Icon(catalog.Find(spell!.Value)?.Icon??0))
                {UserInteractionEnabled=false,ContentMode=UIViewContentMode.ScaleAspectFit};
            draggedSpell.Layer.MagnificationFilter=CoreAnimation.CALayer.FilterNearest;
            window.AddSubview(draggedSpell);
        }
        if(draggedSpell is null)return;
        draggedSpell.Frame=new CGRect(point.X-16,point.Y-16,32,32);
        if(gesture.State==UIGestureRecognizerState.Ended)
        {
            if(item is null && spell is {} equipped && DropCombatSkill?.Invoke(equipped,point)==true)
            {EndDrag();return;}
            var target=DesktopSlotAt(point);
            if(target>=0 && target!=source && (item is not null || catalog.Find(spell!.Value)?.Use is not null))
            {
                var old=quickCastIds[target];
                var oldItem=desktopItems[target];
                SetDesktopBinding(target,spell,item);
                if(source is {} slot)SetDesktopBinding(slot,old,oldItem);
                QuickCastChanged?.Invoke();
                UpdateCooldowns();
            }
            EndDrag();
        }
        else if(gesture.State is UIGestureRecognizerState.Cancelled or UIGestureRecognizerState.Failed)EndDrag();
    }
    private void EndDrag()
    {draggedSpell?.RemoveFromSuperview();draggedSpell?.Dispose();draggedSpell=null;}
    private void LayoutDesktopSkills()
    {
        var w=Bounds.Width;
        status.Frame=new CGRect(0,0,Math.Max(0,w-185),26);
        combatSlotsButton.Frame=new CGRect(w-180,0,100,26);
        refresh.Frame=new CGRect(w-76,0,76,26);
        var floating=desktopSlots.Length>0 && desktopSlots[0].Superview!=this;
        for(var i=0;!floating && i<desktopSlots.Length;i++)
            desktopSlots[i].Frame=DesktopHotkeys.Frame(i,w,27);
        var listTop=floating?27:27+2*DesktopHotkeys.RowHeight;
        list.Frame=new CGRect(0,listTop,w,Math.Max(0,Bounds.Height-listTop));
    }
}
#endif
