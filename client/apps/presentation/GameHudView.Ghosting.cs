namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    private string GhostingPrompt=>dialogs?.Label(279)??"Keep moving into the player to pass through.";
    // Original current-client EDS label279, shown once per continuous blocked-player hold.
    internal void ShowGhostingPrompt()=>UpdateWorldMessage(GhostingPrompt,true);
#if DEBUG
    // Keep the layout fixture visible across XCTest's variable idle/startup delays.
    internal void ShowGhostingPromptPreview()=>SetWorldNotice(GhostingPrompt,NoticeSource.General,pending:true,repeat:true);
#endif
}
