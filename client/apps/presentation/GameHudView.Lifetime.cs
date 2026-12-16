using UIKit;
namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    public override void WillMoveToWindow(UIWindow? window)
    {
        if(window is null && !hudDisposed){DismissAudio();DismissEmotes();DismissChatKeyboard();StopControls();CancelItemChoices();SetStatPointPulse(false);}
#if MACCATALYST
        if(window is null){RemoveDesktopWeather();StopDesktopCounters();StopDesktopStatusClock();CloseRecruiterReview();hotkeyNotice.Clear();}
#endif
        base.WillMoveToWindow(window);
    }
    public override void MovedToWindow(){base.MovedToWindow();RefreshStatPointPulse();
#if MACCATALYST
        if(Window is not null)
        {
            BecomeFirstResponder();
            ApplyDesktopCounters();
            RefreshDesktopStatusWidget();
        }
#endif
    }

    protected override void Dispose(bool disposing)
    {
        if(disposing && !hudDisposed)
        {
            hudDisposed=true;
            // Callbacks may still use child views while stopping, so stop before releasing them.
            StopControls();DismissAudio();DismissEmotes();SetStatPointPulse(false);
            var image=World.Image;World.Image=null;image?.Dispose();
            foreach(var observer in chatObservers)observer.Dispose();chatObservers.Clear();
            foreach(var observer in presentationObservers)observer.Dispose();presentationObservers.Clear();
            mapNameTimer?.Invalidate();mapNameTimer?.Dispose();
            messageTimer?.Invalidate();messageTimer?.Dispose();
            drawerClose.Dispose();moreMenu.Dispose();serverInformation.Dispose();worldSpeech.Dispose();chat.Dispose();players.Dispose();skills.Dispose();journal.Dispose();mapOverview.Dispose();
            worldConfirmation.Dispose();questClasses.Dispose();bankView.Dispose();skillTrainerView.Dispose();classResetView.Dispose();textItemView.Dispose();
            partyInvitationView.Dispose();partyControlReview.Dispose();luckyCharmView.Dispose();documentView.Dispose();documentReview.Dispose();lookupView.Dispose();auctionView.Dispose();auctionReview.Dispose();
            boardView.Dispose();chestView.Dispose();lockerView.Dispose();tradeView.Dispose();quantityView.Dispose();
#if MACCATALYST
            CloseDesktopChatTranscript();DisposeDesktopBagTip();RemoveDesktopWeather();StopDesktopCounters();counterLabel.Dispose();StopDesktopStatusClock();desktopStatusWidget.Dispose();desktopPaperdoll.Dispose();characterDetails.Dispose();paperdollTitle.Dispose();paperdollClose.Dispose();
            ClearAreaBanner();eventScore?.Dispose();desktopItemArt?.Dispose();floatingHotkeys.Dispose();desktopManual?.Dispose();social?.Dispose();pointerLabel.Dispose();desktopGridCursor.Dispose();desktopComposer.Dispose();
            foreach(var target in desktopTargets)target.Button.Dispose();
            hotkeyNotice.Dispose();channelGlyph?.Dispose();channelShortcut?.Dispose();desktopChrome.Dispose();
#endif
#if !MACCATALYST
            DisposePhoneCore();
#endif
            DisposeWorldFeedback();bars.Dispose();foreach(var action in quickCasts)action.Dispose();playerSkillTargets.Dispose();npcSkillTargets.Dispose();frontItemReview.Dispose();tileSkillReview.Dispose();
            foreach(var nativeImage in images)nativeImage.Dispose();
        }
        base.Dispose(disposing);
    }
}
