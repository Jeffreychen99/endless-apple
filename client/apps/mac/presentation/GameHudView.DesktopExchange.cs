#if MACCATALYST
namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    private bool DismissDesktopExchange()
    {
        var front=modals.FrontVisible(this);
        if(front==quantityView && (quantityIsTrade || quantityIsLocker || quantityIsChest))quantityView.Hide();
        else if(front==shopView)shopView.DismissDesktopChoice();
        else if(front==transportView)transportView.DismissDesktopChoice();
        else if(front==bankView)bankView.DismissDesktopChoice();
        else if(front==tradeView)tradeView.DismissDesktopChoice();
        else if(front==boardView)boardView.DismissDesktopChoice();
        else if(front==skillTrainerView)skillTrainerView.DismissDesktopChoice();
        else if(front==lockerView)lockerView.DismissDesktopChoice();
        else if(front==chestView)chestView.DismissDesktopChoice();
        else return false;
        return true;
    }

#if DEBUG
    internal void PreviewDesktopBoard()
    {
        CaptureDesktopPreview("eo-board-list-offline");
        boardView.PreviewDesktopPost();
        Foundation.NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(900),_=>
        {
            if(!boardView.HasDesktopPost(11))throw new InvalidOperationException("Expected the requested board post.");
            CaptureDesktopPreview("eo-board-post-offline");
            if(!DismissDesktopExchange() || boardView.Hidden || boardView.HasDesktopPost(11) ||
                !DismissDesktopExchange() || !boardView.Hidden)
                throw new InvalidOperationException("Board Escape must return to the list before closing.");
            Console.WriteLine("PASS: desktop board list, matching post, and Escape navigation.");
        });
    }

    internal void PreviewDesktopForgetSkill(string name,Func<int> removals)
    {
        skillTrainerView.PreviewDesktopForget();
        Foundation.NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(350),_=>
        {
            if(Window?.RootViewController?.PresentedViewController is not DesktopForgetSkill form)
                throw new InvalidOperationException("Expected the desktop skill-removal form.");
            if(removals()!=0)throw new InvalidOperationException("Opening the form removed a skill.");
            form.PreviewReview(name);
            if(removals()!=0)throw new InvalidOperationException("Review removed a skill.");
            CaptureDesktopPreview("eo-skill-forget-review-offline");
            form.PreviewConfirm();
            if(removals()!=1)throw new InvalidOperationException("Expected one confirmed removal.");
            Console.WriteLine("PASS: desktop skill name, permanent review, and one synthetic removal.");
        });
    }

    internal void PreviewDesktopCraft()=>shopView.PreviewDesktopCraft();
    internal void PreviewDesktopTrainer()
    {
        CaptureDesktopPreview("eo-trainer-menu-offline");
        skillTrainerView.PreviewDesktopOffers();
        CaptureDesktopPreview("eo-trainer-offers-offline");
        skillTrainerView.PreviewDesktopReview();
        CaptureDesktopPreview("eo-trainer-review-offline");
        if(!DismissDesktopExchange() || !DismissDesktopExchange() || skillTrainerView.Hidden)
            throw new InvalidOperationException("Trainer Escape should back out of review and details.");
        if(!DismissDesktopExchange() || skillTrainerView.Hidden || !DismissDesktopExchange() || !skillTrainerView.Hidden)
            throw new InvalidOperationException("Trainer Escape should return to its menu before closing.");
        Console.WriteLine("PASS: trainer offers, reviewed price, and Escape navigation.");
    }

    internal void PreviewDesktopTransport()
    {
        CaptureDesktopPreview("eo-transport-offline");
        transportView.PreviewDesktopDestination();
    }

    internal void MeasureDesktopMerchantSelection()=>shopView.MeasureRowSelection();

    internal void MeasureDesktopExchange()
    {
        const int iterations=2000;
        var trade=new Endless.Apple.Protocol.WorldTradeState(42);
        var bags=new[]{
            new Endless.Apple.Protocol.WorldInventory(10,70,[]),
            new Endless.Apple.Protocol.WorldInventory(11,70,[])
        };
        void Update(int index)
        {
            tradeView.Update(trade,bags[index%2],null,false,false,false,null);
            shopView.Update(null,bags[index%2],null,false);
        }
        for(var i=0;i<32;i++)Update(i);
        var allocated=GC.GetAllocatedBytesForCurrentThread();
        var started=System.Diagnostics.Stopwatch.GetTimestamp();
        for(var i=0;i<iterations;i++)Update(i);
        var duration=System.Diagnostics.Stopwatch.GetElapsedTime(started);
        var bytes=GC.GetAllocatedBytesForCurrentThread()-allocated;
        Console.WriteLine($"Closed exchange benchmark: {iterations} updates, {bytes} allocated bytes, {duration.TotalMilliseconds:F2} ms.");

        for(var i=0;i<32;i++)boardView.Update(null,null,null,false,false);
        allocated=GC.GetAllocatedBytesForCurrentThread();
        started=System.Diagnostics.Stopwatch.GetTimestamp();
        for(var i=0;i<iterations;i++)boardView.Update(null,null,null,false,false);
        duration=System.Diagnostics.Stopwatch.GetElapsedTime(started);
        bytes=GC.GetAllocatedBytesForCurrentThread()-allocated;
        Console.WriteLine($"Closed notice board benchmark: {iterations} updates, {bytes} allocated bytes, {duration.TotalMilliseconds:F2} ms.");
    }

    internal void VerifyDesktopShopEscape()
    {
        if(!DismissDesktopExchange() || shopView.Hidden)
            throw new InvalidOperationException("Escape should return from a sale review to the merchant menu.");
        if(!DismissDesktopExchange() || !shopView.Hidden)
            throw new InvalidOperationException("Escape should close the merchant menu.");
    }
#endif
}
#endif
