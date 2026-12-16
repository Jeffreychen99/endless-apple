#if MACCATALYST
using Endless.Apple.Protocol;
using Foundation;
using UIKit;
namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    private readonly UITextField desktopComposer=new()
    {
        AccessibilityIdentifier="desktop-chat-input",AccessibilityLabel="Chat message",
        Font=EoTypography.Body(15),TextColor=UIColor.FromRGB(246,228,182),
        AutocorrectionType=UITextAutocorrectionType.No,AutocapitalizationType=UITextAutocapitalizationType.None,
        BackgroundColor=UIColor.Clear,BorderStyle=UITextBorderStyle.None
    };
    private readonly Dictionary<string,string> desktopWhisperDrafts=new(StringComparer.OrdinalIgnoreCase);
    private string activeDesktopDraft="";
    private void SyncDesktopWhisperDraft(string? peer)
    {
        var next=peer??"";
        if(string.Equals(activeDesktopDraft,next,StringComparison.OrdinalIgnoreCase))return;
        if(string.IsNullOrEmpty(desktopComposer.Text))desktopWhisperDrafts.Remove(activeDesktopDraft);
        else desktopWhisperDrafts[activeDesktopDraft]=desktopComposer.Text;
        activeDesktopDraft=next;
        desktopComposer.Text=desktopWhisperDrafts.Remove(next,out var draft)?draft:"";
    }
    private void SetupDesktopComposer()
    {
        InsertSubviewAbove(desktopComposer,desktopChrome);
        chat.WhisperToSpeaker=WhisperToDesktopPlayer;
        chat.WhisperTabChanged=name=>SyncDesktopWhisperDraft(ChatOpen?name:null);
        players.WhisperRequested+=WhisperToDesktopPlayer;
        desktopComposer.EditingDidBegin+=(_,_)=>{StopControls();ChatEditingStarted?.Invoke();};
        desktopComposer.ShouldReturn=_=>
        {
            var input=desktopComposer.Text?.Trim()??"";
            if(input.Length==0){EndDesktopComposition();return false;}
            var message=WorldChat.DesktopSubmission(input,ChatOpen?chat.SelectedChannel:WorldChatChannel.Local,
                ChatOpen?chat.WhisperRecipient:null,ChatOpen?chat.NamedWhisper:null);
            if(WorldChat.Validate(message) is {} error){UpdateWorldMessage(error,true);return false;}
            if(ChatSendRequested?.Invoke(message)==true)
            {
                desktopComposer.Text="";
                EndDesktopComposition();
            }
            return false;
        };
    }
#if DEBUG
    internal void VerifyDesktopSystemLog()
    {
        var preferences=NSUserDefaults.StandardUserDefaults;
        var key=DesktopInputSettings.SystemToLocalKey;
        var original=preferences[key];
        try
        {
            preferences.RemoveObject(key);ApplyDesktopChatSettings();
            var timestamp=new DateTime(2000,1,1,15,24,36);
            UpdateChat([new(1,WorldChatChannel.Local,"Fixture","Nearby message"),
                new(2,WorldChatChannel.System,"Server","Fixture system notice"){LocalTime=timestamp}],1,true,null);
            ShowChat();
            if(!chat.PreviewLog.Contains("Nearby message") || chat.PreviewLog.Contains("Fixture system notice"))
                throw new InvalidOperationException("System notice leaked into Local with mirroring disabled.");
            chat.PreviewSystemChannel(true);
            if(!chat.PreviewLog.Contains(timestamp.ToString("T")+": Server: Fixture system notice") ||
                chat.PreviewLog.Contains("Nearby message") || chat.PreviewComposerEnabled)
                throw new InvalidOperationException("System log must show notices and remain read-only.");
            CaptureDesktopPreview("eo-system-chat-offline");
            var option=moreMenu.ActionButton(key)??throw new InvalidOperationException("Missing System to Local option.");
            option.SendActionForControlEvents(UIControlEvent.TouchUpInside);
            chat.PreviewSystemChannel(false);
            if(!chat.PreviewLog.Contains("Nearby message") || !chat.PreviewLog.Contains("Fixture system notice") || !chat.PreviewComposerEnabled)
                throw new InvalidOperationException("Local mirroring did not preserve normal chat.");
            Console.WriteLine("PASS: read-only System log, optional Local mirroring and composer isolation.");
        }
        finally
        {
            if(original is null)preferences.RemoveObject(key);
            else preferences[key]=original;
            ApplyDesktopChatSettings();
        }
    }
    internal void MeasureDesktopClosedChat()
    {
        const int iterations=30;
        var history=Enumerable.Range(1,200).Select(i=>new WorldChatEntry(i,WorldChatChannel.Local,"Fixture",$"Line {i}")).ToArray();
        for(var i=1;i<=3;i++)UpdateChat(history,i,true,null);
        var allocation=GC.GetAllocatedBytesForCurrentThread();
        var started=System.Diagnostics.Stopwatch.GetTimestamp();
        for(var i=1;i<=iterations;i++)UpdateChat(history,i+3,true,null);
        var elapsed=System.Diagnostics.Stopwatch.GetElapsedTime(started);
        var bytes=GC.GetAllocatedBytesForCurrentThread()-allocation;
        ShowChat();
        if(!chat.PreviewLog.Contains("Line 200"))throw new InvalidOperationException("Chat did not present the retained history after opening.");
        Console.WriteLine($"Closed chat benchmark: {iterations} updates, {bytes} allocated bytes, {elapsed.TotalMilliseconds:F2} ms.");
    }
    internal void PreviewWhisperTab(string name)
    {
        chat.SelectWhisperTab(name);
        if(!chat.PreviewLog.Contains("Meet me at the bank?") || chat.PreviewLog.Contains("See you at the docks."))throw new InvalidOperationException("Wrong whisper history.");
        desktopComposer.Text="private draft";
        chat.SelectWhisperTab("Scout");
        if(desktopComposer.Text?.Length>0 || !chat.PreviewLog.Contains("See you at the docks."))throw new InvalidOperationException("Private draft leaked across tabs.");
        chat.SelectWhisperTab(name);
        if(desktopComposer.Text!="private draft")throw new InvalidOperationException("Private draft was lost.");
        expanded=false;RefreshPanel();
        if(desktopComposer.Text?.Length>0)throw new InvalidOperationException("Private draft remained in world chat.");
        ShowChat();
        if(desktopComposer.Text!="private draft")throw new InvalidOperationException("Private draft did not return.");
        desktopComposer.Text="";
    }
#endif
    private void WhisperToDesktopPlayer(string speaker)
    {
        chat.LeaveNamedWhisper();
        desktopComposer.Text=$"!{speaker} ";
        FocusDesktopComposer();
        desktopComposer.SelectedTextRange=desktopComposer.GetTextRange(desktopComposer.EndOfDocument,desktopComposer.EndOfDocument);
    }
    private void FocusDesktopComposer(string initial="")
    {
        if(!desktopComposer.BecomeFirstResponder())return;
        if(initial.Length>0)desktopComposer.InsertText(initial);
    }
    private void EndDesktopComposition()
    {
        desktopComposer.ResignFirstResponder();
        if(!sceneLocked && !modals.AnyVisible)BecomeFirstResponder();
    }
}
#endif
