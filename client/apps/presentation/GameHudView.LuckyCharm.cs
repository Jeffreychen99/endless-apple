using Endless.Apple.Protocol;
namespace Endless.Apple.iOS;
public sealed partial class GameHudView
{
    private LuckyCharmView luckyCharmView=null!;
    public event Action<int,WorldLuckyCharm?>? LuckyCharmSelectionRequested;
    public event Action? LuckyCharmClosed;
    private void SetupLuckyCharm(string root)
    {
        luckyCharmView=new(root);AddSubview(luckyCharmView);
        luckyCharmView.Selected+=(id,reviewed)=>LuckyCharmSelectionRequested?.Invoke(id,reviewed);
        luckyCharmView.Closed+=()=>LuckyCharmClosed?.Invoke();
    }
    public void UpdateLuckyCharm(WorldLuckyCharm? value,bool visible,bool pending,string? status)
    {
        var opening=visible && luckyCharmView.Hidden && !sceneLocked;
        if(opening){DismissChatKeyboard();StopControls();TransferOpened?.Invoke();CancelItemChoices();}
        luckyCharmView.Update(value,visible && !sceneLocked,pending,status);
        if(opening)BringSubviewToFront(luckyCharmView);
    }
#if MACCATALYST && DEBUG
    internal Task VerifyDesktopLuckyCharm()=>luckyCharmView.VerifyPreview();
#endif
}
