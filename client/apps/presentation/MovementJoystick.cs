using CoreGraphics;
using Foundation;
using UIKit;
namespace Endless.Apple.iOS;

/// <summary>Isometric X-pad. Screen diagonals match the four world axes.</summary>
public sealed class MovementJoystick : UIView
{
    private const int TurnGraceMilliseconds=180;
    // Used only when no engine readiness provider is installed (isolated UI previews).
    private const int FallbackRepeatMilliseconds=250;
    private readonly HudButton[] buttons=new HudButton[4];
    private readonly Action<int> move;
    public event Action? HoldChanged;
    public event Action<int>? HeldSampled;
    private bool holdHasMoved;
    private int? direction;
    public bool IsHeld => direction is not null;
    private int submittedSteps;
    private long walkAfter;
    public int? Facing {get;set;}
    public Func<int?>? CurrentFacing {get;set;}
    public event Action<int>? FaceRequested;
    public event Action? Released;
    public event Action? MovementUnavailable;
    private long lastStep=long.MinValue/2;
    private bool canMove;
    public Func<bool>? MovementReady {get;set;}
    private bool Ready=>MovementReady?.Invoke()??CanMove;
    public bool CanMove
    {
        get=>canMove;
        // Server callbacks only update readiness. The HUD input sampler owns repeats,
        // so a burst of buffered replies cannot walk ahead of a pending touch-up.
        set=>canMove=value;
    }
    public MovementJoystick(UIColor wood, UIImage panel, Action<int> move)
    {
        this.move=move; AccessibilityLabel="Movement pad";
        for(int i=0;i<4;i++)
        {
            int d=i;
            var b=new HudButton { BackgroundColor=wood, ExclusiveTouch=false };
            b.SetBackgroundImage(panel,UIControlState.Normal);
            var arrow=new DirectionArrow(i){ContentMode=UIViewContentMode.Redraw,UserInteractionEnabled=false,Opaque=false,BackgroundColor=UIColor.Clear,Tag=601};
            b.AddSubview(arrow);
            b.SetTitleColor(UIColor.FromRGB(245,226,177),UIControlState.Normal);
            b.TitleLabel!.Font=UIFont.BoldSystemFontOfSize(30)!;
            b.Layer.BorderWidth=0; // Shared plaque supplies the thin black outline.
            b.Layer.CornerRadius=0;b.ClipsToBounds=true;
            b.AccessibilityLabel=new[]{"Move southwest","Move northwest","Move northeast","Move southeast"}[i];
            b.TouchDown+=(_,_)=>BeginDirection(d);
            void Release(){if(direction==d)Stop();}
            b.TouchUpInside+=(_,_)=>Release();b.TouchUpOutside+=(_,_)=>Release();b.TouchCancel+=(_,_)=>Release();b.TouchDragExit+=(_,_)=>Release();
            buttons[i]=b;AddSubview(b);
        }
    }
    internal void BeginDirection(int d)
    {
        if(d is <0 or >3)throw new ArgumentOutOfRangeException(nameof(d));
        Stop();direction=d;holdHasMoved=false;
        if(!Ready)MovementUnavailable?.Invoke();
        // A changed direction is a turn first. Only a sustained press walks.
        var turning=(CurrentFacing?.Invoke()??Facing)!=d;
        if(turning)FaceRequested?.Invoke(d);
        // Facing may synchronously refresh the HUD. Start the hold window
        // afterward, and let UIKit process release before a turn can walk.
        walkAfter=Environment.TickCount64+(turning?TurnGraceMilliseconds:0);
        if(!turning)Step();HoldChanged?.Invoke();
    }
    // The HUD samples held keys once per display update, like the desktop input loop.
    internal void SampleInput(){Step();if(holdHasMoved && direction is {} held)HeldSampled?.Invoke(held);}
    private void Step()
    {
        var now=Environment.TickCount64;
        if(Ready && direction is {} value && now>=walkAfter && (MovementReady is not null || now-lastStep>=FallbackRepeatMilliseconds))
        {lastStep=now;submittedSteps++;holdHasMoved=true;
#if DEBUG
            buttons[value].AccessibilityValue=submittedSteps.ToString();
#endif
            move(value);}
    }
    public void Stop(){var wasHeld=direction is not null;direction=null;holdHasMoved=false;if(wasHeld){Released?.Invoke();HoldChanged?.Invoke();}}
    public override void LayoutSubviews()
    {
        base.LayoutSubviews();var size=(Bounds.Width-8)/2;
        for(int i=0;i<4;i++)
        {
            buttons[i].Frame=new CGRect(i>=2?size+8:0,i is 0 or 3?size+8:0,size,size);
            buttons[i].ViewWithTag(601)!.Frame=new CGRect(8,8,size-16,size-16);
        }
    }
#if DEBUG
    internal void PreviewHold(int? held){Stop();if(held is {} d)buttons[d].SendActionForControlEvents(UIControlEvent.TouchDown);}
    internal void VerifyConcurrentAction(Action action)
    {
        if(buttons.Any(b=>b.ExclusiveTouch))throw new InvalidOperationException("Direction keys must allow concurrent skill input.");
        buttons[3].SendActionForControlEvents(UIControlEvent.TouchDown);
        try{action();if(!IsHeld)throw new InvalidOperationException("Skill input discarded the held direction.");}
        finally{buttons[3].SendActionForControlEvents(UIControlEvent.TouchUpInside);}
    }
    public async Task VerifyHoldAsync()
    {
        Stop();CanMove=true;
        Facing=2;
        var tapped=submittedSteps;
        buttons[0].SendActionForControlEvents(UIControlEvent.TouchDown);
        await Task.Delay(70);
        buttons[0].SendActionForControlEvents(UIControlEvent.TouchUpInside);
        await Task.Delay(300);
        if(submittedSteps!=tapped)throw new InvalidOperationException("Direction tap walked instead of turning.");
        var before=submittedSteps;
        buttons[0].SendActionForControlEvents(UIControlEvent.TouchDown);
        await Task.Delay(230);
        if(submittedSteps==before)throw new InvalidOperationException("Held direction did not start walking promptly.");
        await Task.Delay(980);
        var count=submittedSteps-before;
        if(count<2 || count>5)throw new InvalidOperationException("Movement hold cadence out of bounds.");
        CanMove=false;
        var pending=submittedSteps;
        await Task.Delay(300);
        if(submittedSteps!=pending)throw new InvalidOperationException("Movement bypassed pending confirmation.");
        buttons[0].SendActionForControlEvents(UIControlEvent.TouchUpInside);
        CanMove=true;
        await Task.Delay(300);
        if(submittedSteps!=pending)throw new InvalidOperationException("Movement continued after release.");
        Stop();
        Console.WriteLine("Movement hold checks passed: bounded repeat, confirmation gate, release cancellation.");
    }
#endif
    public override void WillMoveToWindow(UIWindow? window){if(window==null)Stop();base.WillMoveToWindow(window);}
    protected override void Dispose(bool disposing){if(disposing)Stop();base.Dispose(disposing);}
}
