#if MACCATALYST
using Foundation;
using UIKit;
namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    private readonly List<(UIKeyboardHidUsage Key,int Direction)> hardwareDirections=[];
    private int LastHardwareDirection=>hardwareDirections.Count==0?-1:hardwareDirections[^1].Direction;
    public override bool CanBecomeFirstResponder=>true;
    private static int? Direction(UIPress press)=>press.Key?.KeyCode switch
    {
        UIKeyboardHidUsage.KeyboardDownArrow=>0,UIKeyboardHidUsage.KeyboardLeftArrow=>1,
        UIKeyboardHidUsage.KeyboardUpArrow=>2,UIKeyboardHidUsage.KeyboardRightArrow=>3,
        UIKeyboardHidUsage.KeyboardW when WasdPress(press)=>2,
        UIKeyboardHidUsage.KeyboardA when WasdPress(press)=>1,
        UIKeyboardHidUsage.KeyboardS when WasdPress(press)=>0,
        UIKeyboardHidUsage.KeyboardD when WasdPress(press)=>3,_=>null
    };
    private static bool WasdPress(UIPress press)=>DesktopInputSettings.Wasd && press.Key?.ModifierFlags==0;
    private readonly HashSet<UIKeyboardHidUsage> hardwareActions=[];
    private static bool AttackKey(UIKeyboardHidUsage key) =>
        key is UIKeyboardHidUsage.KeyboardLeftControl or UIKeyboardHidUsage.KeyboardRightControl;

    private bool BeginHardwareAction(UIKey key)
    {
        var code=key.KeyCode;
        var hotkey=DesktopHotkeys.ForKey(code,key.ModifierFlags);
        if((int)code==0x46) // USB HID Print Screen.
        {
            if(!DesktopInputSettings.Read(DesktopInputSettings.PrintScreenKey))return false;
            if(hardwareActions.Add(code))SaveDesktopScreenshot();
            return true;
        }
        if(KeypadEmote(code) is {} emote)
        {
            if(hardwareActions.Add(code))EmoteRequested?.Invoke(emote);
            return true;
        }
        if(!AttackKey(code) && hotkey is null &&
            code is not (UIKeyboardHidUsage.KeyboardF11 or UIKeyboardHidUsage.KeyboardF12 or UIKeyboardHidUsage.KeyboardReturnOrEnter))
            return false;
        if(!hardwareActions.Add(code))return true;
        if(AttackKey(code))
        {
            if(controls.ViewWithTag(10) is UIButton {Enabled:true} attack && !attackHeld)BeginAttack(attack);
        }
        else if(hotkey is {} slot)UseDesktopHotkey(slot);
        else if(code==UIKeyboardHidUsage.KeyboardF11)
        {
            if(sit.Enabled)sit.SendActionForControlEvents(UIControlEvent.TouchUpInside);
        }
        else if(code==UIKeyboardHidUsage.KeyboardF12)RequestManualRefresh();
        else FocusDesktopComposer();
        // Focus changes and action handlers can clear held keys synchronously.
        hardwareActions.Add(code);
        return true;
    }
    private static int? KeypadEmote(UIKeyboardHidUsage key)
    {
        // USB HID keypad 1–9, zero and decimal are consecutive.
        return ((int)key-0x59) switch
        {
            >=0 and <9 => (int)key-0x58,
            9 => 14,
            10 => 10,
            _ => null,
        };
    }

    private void UseDesktopHotkey(int slot)
    {
        if(skills.DesktopItem(slot) is null && skills.QuickCastAt(slot).Id is null)
        {
            UpdateWorldMessage(dialogs?.Label(301)??"No item or skill assigned to this hotkey.",true);
            return;
        }
        QuickCast(slot);
    }
#if DEBUG
    internal void VerifyDesktopHotkeys()
    {
        var slots=new HashSet<int>();
        for(var column=0;column<DesktopHotkeys.Columns;column++)
        {
            var key=(UIKeyboardHidUsage)((int)UIKeyboardHidUsage.KeyboardF1+column);
            var normal=DesktopHotkeys.ForKey(key,0);
            var shift=DesktopHotkeys.ForKey(key,UIKeyModifierFlags.Shift);
            var option=DesktopHotkeys.ForKey(key,UIKeyModifierFlags.Alternate);
            if(normal is not {} n || shift is not {} s || shift!=option || !slots.Add(n) || !slots.Add(s) ||
               DesktopHotkeys.Key(n)!=(column,false) || DesktopHotkeys.Key(s)!=(column,true) ||
               (column<8 && (n!=column || s!=column+8)))
                throw new InvalidOperationException("Desktop hotkeys conflict with another key or saved binding.");
        }
        if(DesktopHotkeys.ForKey(UIKeyboardHidUsage.KeyboardF11,0) is not null || slots.Count!=quickCasts.Length)
            throw new InvalidOperationException("Desktop hotkey grid does not match the function keys.");
        if(KeypadEmote((UIKeyboardHidUsage)0x59)!=1 || KeypadEmote((UIKeyboardHidUsage)0x62)!=14 ||
           KeypadEmote((UIKeyboardHidUsage)0x63)!=10 || KeypadEmote((UIKeyboardHidUsage)0x1e) is not null)
            throw new InvalidOperationException("Keypad emotes do not match the Windows bindings.");
        var previouslyExpanded=expanded;
        UseDesktopHotkey(DesktopHotkeys.Slot(9,true));
        if(expanded!=previouslyExpanded)throw new InvalidOperationException("Empty keyboard hotkey opened a panel.");
        ToggleDesktopHotkeys();LayoutIfNeeded();
        var last=DesktopHotkeys.Slot(9,true);
        if(Math.Abs(quickCasts[last].Frame.Right-floatingHotkeys.Bounds.Right)>.01)
            throw new InvalidOperationException("The last desktop hotkey does not fit inside the bar.");
        hotkeyNotice.Show(null,"Offline hotkey");
        if(hotkeyNotice.Hidden || hotkeyNotice.AccessibilityLabel!="Offline hotkey")
            throw new InvalidOperationException("Hotkey notification is not presented.");
        NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(1000),_=>
        {
            if(!hotkeyNotice.Hidden)throw new InvalidOperationException("Hotkey notification did not expire.");
            Console.WriteLine("PASS: F1–F10 and both modifiers, saved slot IDs, keypad emotes, compact grid, and expiring hotkey feedback.");
        });
    }
#endif

    private bool DesktopInputAvailable => Window?.RootViewController?.PresentedViewController is null && !sceneLocked && !chat.Editing && !desktopComposer.IsFirstResponder && audioOptions is null && !modals.AnyVisible && mapLoading.Hidden;
    private static bool HasEscapePress(NSSet<UIPress> presses)
    {
        foreach(var press in presses)
            if(press.Key?.KeyCode==UIKeyboardHidUsage.KeyboardEscape)return true;
        return false;
    }

    public override void PressesBegan(NSSet<UIPress> presses,UIPressesEvent evt)
    {
        if(HasEscapePress(presses))
        {
            if(desktopComposer.IsFirstResponder){EndDesktopComposition();return;}
            if(social is {Hidden:false}){social.Hide();return;}
            if(desktopManual is {Hidden:false}){if(!desktopManual.CancelRankEditor())desktopManual.Hide();return;}
            if(desktopTargetSpell is not null || choosingTileSkill is not null){CancelTileSkillSelection();return;}
            if(!moreMenu.Hidden){moreMenu.Hide();return;}
            if(Window?.RootViewController?.PresentedViewController is null && DismissDesktopExchange())return;
            if(!modals.AnyVisible && PaperdollOpen){ClosePaperdoll();return;}
            if(!modals.AnyVisible && !mapOverview.Hidden){SetDesktopOverlay(false);return;}
            if(!modals.AnyVisible && expanded){expanded=false;RefreshPanel();return;}
        }
        if(!DesktopInputAvailable)
        {base.PressesBegan(presses,evt);return;}
        List<UIPress>? remaining=null;
        foreach(var press in presses)
        {
            if(Direction(press) is {} direction)
            {
                var keyCode=press.Key!.KeyCode;
                if(hardwareDirections.Any(held=>held.Key==keyCode))continue;
                hardwareDirections.Add((keyCode,direction));
                if(!attackHeld)joystick.BeginDirection(direction);
            }
            else if(press.Key is not {} key || !BeginHardwareAction(key))
            {
                if(press.Key is {} typed && !typed.ModifierFlags.HasFlag(UIKeyModifierFlags.Command)
                    && !typed.ModifierFlags.HasFlag(UIKeyModifierFlags.Control)
                    && !typed.ModifierFlags.HasFlag(UIKeyModifierFlags.Alternate)
                    && typed.Characters is {Length:1} value && (char.IsLetterOrDigit(value[0]) || value[0] is '!' or '~' or '&' or '#' or '$'))
                {
                    FocusDesktopComposer(value);
                }
                else (remaining??=[]).Add(press);
            }
        }
        if(remaining is {Count:>0})
        {
            using var forwarded=new NSSet<UIPress>(remaining.ToArray());
            base.PressesBegan(forwarded,evt);
        }
    }
    public override void PressesEnded(NSSet<UIPress> presses,UIPressesEvent evt)
    {
        List<UIPress>? remaining=null;
        var held=LastHardwareDirection;
        var resumeAfterAttack=false;
        foreach(var press in presses)
        {
            if(press.Key is {} ended && hardwareDirections.RemoveAll(held=>held.Key==ended.KeyCode)>0)continue;
            else if(press.Key is {} key && hardwareActions.Remove(key.KeyCode))
            {
                if(AttackKey(key.KeyCode) && attackHeld && !hardwareActions.Any(AttackKey))
                {StopAttack();resumeAfterAttack=true;}
            }
            else (remaining??=[]).Add(press);
        }
        if(!attackHeld && (resumeAfterAttack || held!=LastHardwareDirection))
        {
            joystick.Stop();
            if(DesktopInputAvailable && LastHardwareDirection>=0)joystick.BeginDirection(LastHardwareDirection);
        }
        if(remaining is {Count:>0})
        {
            using var forwarded=new NSSet<UIPress>(remaining.ToArray());
            base.PressesEnded(forwarded,evt);
        }
    }
    public override void PressesCancelled(NSSet<UIPress> presses,UIPressesEvent evt)
    { StopControls(); base.PressesCancelled(presses,evt); }
}
#endif
