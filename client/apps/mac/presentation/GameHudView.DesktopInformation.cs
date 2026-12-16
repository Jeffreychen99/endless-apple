#if MACCATALYST
using Endless.Apple.Protocol;
using UIKit;
namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    internal void DesktopInformation(string title,string message)
    {
        if(Window?.RootViewController is not {} host || host.PresentedViewController is not null)
        {UpdateWorldMessage(message,true);return;}
        var panel=new DesktopMessage(desktopAssetRoot,title,message){ModalPresentationStyle=UIModalPresentationStyle.OverFullScreen};
        StopControls();host.PresentViewController(panel,false,null);
    }
    internal void ShowDesktopMemo(string title,string message)
    {
        if(Window?.RootViewController is not {} host || host.PresentedViewController is not null)
        {UpdateWorldMessage(message,true);return;}
        var memo=new DesktopMemo(desktopAssetRoot,title,message){ModalPresentationStyle=UIModalPresentationStyle.OverFullScreen};
        StopControls();host.PresentViewController(memo,false,null);
    }
#if DEBUG
    internal void PreviewDesktopMemo()
    {
        ShowDesktopMemo("Nearby players",string.Join(Environment.NewLine,Enumerable.Range(1,512).Select(i=>$"{i}. Traveler {i}")));
        if(Window?.RootViewController?.PresentedViewController is not DesktopMemo memo)
            throw new InvalidOperationException("The report window did not open.");
        CaptureDesktopPreview("eo-memo-offline");
        memo.VerifyScroll();
        Foundation.NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(250),_=>
        {
            CaptureDesktopPreview("eo-memo-end-offline");
            Console.WriteLine("PASS: the desktop memo scrolls to the final row.");
        });
    }
#endif
    private void ShowReadme()
    {
        string Label(int id,string fallback)=>dialogs?.Label(id)??fallback;
        var title=WorldQuestText.ForCharacter(Label(628,"Welcome %NAME%"),currentPlayer?.Name,currentPlayer?.Gender,null);
        ShowDesktopMemo(title,string.Join("\n\n",Label(629,"Welcome to Endless Online."),
            Label(630,"Keep your password private."),Label(631,"Be careful of real-money offers.")));
    }
    private void ShowWarmth()
    {
        if(desktopSocialWorld?.Equipment is not {} equipment){UpdateWorldMessage("Waiting for your equipment list.");return;}
        var warmth=equipment.Slots.Concat(equipment.CosmeticSlots).Count(id=>itemCatalog.Find(id)?.Subtype==27);
        DesktopInformation($"{currentPlayer?.Name}’s Warmth",$"Warmth: {warmth}");
    }
}
#endif
