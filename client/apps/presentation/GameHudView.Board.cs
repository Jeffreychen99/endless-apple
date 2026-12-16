using Endless.Apple.Protocol;
namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    private BoardView boardView=null!;
    public Func<WorldBoard,WorldBoardEntry,bool>? CanDeleteBoardPost {get;set;}
    public event Action<WorldBoard,WorldBoardEntry>? BoardDeleteRequested;
    public Func<bool>? CanWriteBoard {get;set;}
    public event Action<WorldBoard,WorldBoardDraft>? BoardWriteRequested;
    public event Action? BoardClosed;
    public event Action<int>? BoardPostRequested;
    private void SetupBoard(string root)
    {
        boardView=new BoardView(root);AddSubview(boardView);
        boardView.CanDelete=(board,entry)=>CanDeleteBoardPost?.Invoke(board,entry)==true;boardView.DeleteRequested+=(board,entry)=>BoardDeleteRequested?.Invoke(board,entry);
        boardView.CanWrite=()=>CanWriteBoard?.Invoke()==true;boardView.WriteRequested+=(board,draft)=>BoardWriteRequested?.Invoke(board,draft);
        boardView.Closed+=()=>BoardClosed?.Invoke();boardView.PostRequested+=id=>BoardPostRequested?.Invoke(id);
    }
    public void UpdateBoard(WorldBoard? board,WorldBoardPost? post,string? status,bool pending,bool visible)
    {
        visible&=!sceneLocked;
        if(boardView.Hidden && visible){DismissChatKeyboard();StopControls();DismissPlayerOptions();TransferOpened?.Invoke();quantityView.Hide();}
        boardView.Update(board,post,status,pending,visible);if(visible)BringSubviewToFront(boardView);
    }
}
