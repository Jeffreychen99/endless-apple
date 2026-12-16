using CoreGraphics;
using Foundation;
using UIKit;
using Endless.Apple.Protocol;

namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    private ChatView chat=null!;
    private EmotePickerView? emotePicker;
    private void DismissEmotes(){emotePicker?.Hide();emotePicker=null;}
    private nfloat chatKeyboardTop=nfloat.MaxValue;
    private readonly List<NSObject> chatObservers=[];
    private bool hudDisposed;
    private bool ChatOpen=>expanded && selected=="Chat" && !sceneLocked;
    public event Action? ChatEditingStarted;
    public Func<WorldChatSubmission,bool>? ChatSendRequested {get;set;}
    public Func<bool,bool>? GlobalChatRequested {get;set;}
    private void SetupChat(string root)
    {
        chat=new ChatView(root);drawer.AddSubview(chat);
        chat.LayoutChanged+=SetNeedsLayout;
        chat.SendRequested=value=>ChatSendRequested?.Invoke(value)==true;
        chat.GlobalRequested=open=>
        {
#if MACCATALYST
            const string agreementKey="desktop-agree-global";
            if(open && !NSUserDefaults.StandardUserDefaults.BoolForKey(agreementKey))
            {
                OpenDesktopManual(root);
                desktopManual!.ShowGlobalAgreement(()=>
                {
                    if(hudDisposed || sceneLocked)return;
                    NSUserDefaults.StandardUserDefaults.SetBool(true,agreementKey);
                    GlobalChatRequested?.Invoke(true);
                });
                return false;
            }
#endif
            return GlobalChatRequested?.Invoke(open)==true;
        };
        chat.EmotesRequested+=()=>
        {
            if(sceneLocked || hudDisposed)return;
            DismissEmotes();StopControls();
            var picker=new EmotePickerView(root,kind=>EmoteRequested?.Invoke(kind))
                {Frame=Bounds,AutoresizingMask=UIViewAutoresizing.FlexibleWidth|UIViewAutoresizing.FlexibleHeight};
            emotePicker=picker;picker.Closed+=()=>{if(ReferenceEquals(emotePicker,picker))emotePicker=null;};AddSubview(picker);
        };
        chat.EditingChanged+=typing=>
        {
            if(hudDisposed)return;
            if(typing){StopControls();DismissPlayerOptions();ChatEditingStarted?.Invoke();}
#if MACCATALYST
            if(!typing && Window is not null)BecomeFirstResponder();
#endif
            controls.UserInteractionEnabled=!typing;World.UserInteractionEnabled=!typing && !sceneLocked;
            mapOverview.UserInteractionEnabled=!typing;SetNeedsLayout();
        };
        chatObservers.Add(UIKeyboard.Notifications.ObserveWillChangeFrame((_,args)=>
        {
            if(hudDisposed || Window is null)return;
            var rect=ConvertRectFromView(args.FrameEnd,null);
            chatKeyboardTop=rect.IntersectsWith(Bounds)?rect.Y:nfloat.MaxValue;SetNeedsLayout();LayoutIfNeeded();
        }));
        chatObservers.Add(UIKeyboard.Notifications.ObserveDidChangeFrame((_,_)=>
        {
            if(hudDisposed)return;
            // The accessory has its final window geometry after this notification.
            SetNeedsLayout();LayoutIfNeeded();
        }));
        chatObservers.Add(UIKeyboard.Notifications.ObserveWillHide((_,_)=>{if(hudDisposed)return;chatKeyboardTop=nfloat.MaxValue;SetNeedsLayout();}));
    }
    public void UpdateChat(IReadOnlyList<WorldChatEntry> entries,int revision,bool available,string? status,bool globalAvailable=false,string? globalStatus=null,bool partyAvailable=false,string? partyStatus=null)
        =>chat.Update(entries,revision,available && !sceneLocked,status,globalAvailable,globalStatus,partyAvailable,partyStatus??(partyAvailable?null:"Join a party to chat here."));
    public void UpdateAnnouncementAccess(bool allowed,bool canSend,bool commandsAllowed=false)=>chat.UpdateAnnouncementAccess(allowed,canSend && !sceneLocked,commandsAllowed);
    public void UpdateGuideChatAccess(bool allowed,bool canSend)=>chat.UpdateGuideChatAccess(allowed,canSend && !sceneLocked);
    public void DismissChatKeyboard()
    {
#if MACCATALYST
        desktopComposer.ResignFirstResponder();
#endif
        chat?.DismissKeyboard();
    }
    public void ShowChat(){selected="Chat";expanded=true;RefreshPanel();}
    private void UpdateChatPresentation()
    {
        var open=ChatOpen;
        chat.SetLogVisible(open);
#if MACCATALYST
        SyncDesktopWhisperDraft(open?chat.NamedWhisper:null);
#endif
        // Preserve the world projection and use the released control space.
        controls.Hidden=sceneLocked || open;
        tabs.Hidden=sceneLocked || open && chat.Editing;
        // Keep the normal bottom row while browsing chat. The software keyboard
        // covers this area during composition; restore it when typing finishes.
        footerActions.Hidden=sceneLocked || open && chat.Editing;
        decorativeFooter.Hidden=sceneLocked || open && chat.Editing;
        panelTitle.Hidden=open;
    }
}
