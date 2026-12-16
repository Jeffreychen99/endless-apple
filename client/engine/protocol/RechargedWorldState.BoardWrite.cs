namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    private WorldBoardDraft? boardDraft;
    private WorldBoardEntry? boardDeleteEntry;
    private bool boardModerationAllowed;
    private WorldBoard? boardWriteBaseline;
    private string? boardWriteAuthor;
    private int boardWriteScene,boardWriteKind,boardWritePostId,boardWriteContext;
    private (int X,int Y)? boardWritePosition;
    private int boardWritePhase;
    private bool boardWriteVerificationDue;
    private long boardWriteDeadline;
    public bool BoardWritePending=>boardDraft is not null || boardDeleteEntry is not null;
    public bool BoardWriteUnconfirmed {get;private set;}
    public string? BoardWriteUnavailableReason=>BoardWriteUnconfirmed?"Notice change unconfirmed. Reconnect before changing notices.":Board?.Permission is >0?"This board is read-only.":ChatMuted?"You cannot post while muted.":Board is {} board && Player is {} player && board.Entries.Count(e=>string.Equals(e.Author,player.Name,StringComparison.OrdinalIgnoreCase))>=2?"You already have two notices on this board.":null;
    public bool CanWriteBoard=>!BoardPending && !boardDismissed && !BoardWriteUnconfirmed && !ChatMuted && QuestObjectReady && NearBoard
        && Board is {Permission:0,Context:>0} board && Player is {Name.Length:>0} player
        && board.Entries.Count(e=>string.Equals(e.Author,player.Name,StringComparison.OrdinalIgnoreCase))<2;
    public bool RequestBoardWrite(WorldBoard board,WorldBoardDraft draft)
    {
        if(!CanWriteBoard || !ReferenceEquals(Board,board) || draft.Validate() is not null)return false;
        var command=new WorldCommand(CommandKind.BoardWrite,board.Context,Generation:SceneRevision);
        if(!moves.Writer.TryWrite(command))return false;
        CancelMovementIntent();Harvest.Cancel();boardDraft=draft;boardWriteBaseline=board;boardWriteAuthor=Player!.Name;
        boardWriteScene=SceneRevision;boardWriteKind=boardLocation!.Value.Kind;boardWritePosition=(Player.X,Player.Y);
        boardWritePhase=0;boardWriteVerificationDue=false;boardWriteDeadline=NowMilliseconds+10000;
        boardCommand=command;boardSent=false;BoardStatus="Posting notice…";return true;
    }
    public bool CanDeleteBoardPost(WorldBoard board,WorldBoardEntry entry)=>boardModerationAllowed && !BoardPending && !boardDismissed && !BoardWriteUnconfirmed
        && QuestObjectReady && NearBoard && ReferenceEquals(Board,board) && board.Context>0 && board.Entries.Any(e=>ReferenceEquals(e,entry));
    public bool RequestBoardDelete(WorldBoard board,WorldBoardEntry entry)
    {
        if(!CanDeleteBoardPost(board,entry))return false;
        var command=new WorldCommand(CommandKind.BoardDelete,board.Context,Generation:SceneRevision,Amount:entry.Id);
        if(!moves.Writer.TryWrite(command))return false;
        CancelMovementIntent();Harvest.Cancel();boardDeleteEntry=entry;boardDraft=null;boardWriteBaseline=board;boardWriteAuthor=Player!.Name;
        boardWriteScene=SceneRevision;boardWriteKind=boardLocation!.Value.Kind;boardWritePosition=(Player.X,Player.Y);
        boardWritePhase=0;boardWriteVerificationDue=false;boardWriteDeadline=NowMilliseconds+10000;
        boardCommand=command;boardSent=false;BoardStatus="Deleting notice…";return true;
    }
    private bool DispatchBoardWrite(WorldCommand command,RechargedSession session,out byte[]? packet)
    {
        packet=null;
        if(boardCommand!=command || !BoardWritePending)return false;
        if(command.Generation!=SceneRevision || !QuestObjectReady || !NearBoard || boardDeleteEntry is null && ChatMuted || boardDismissed
            || !ReferenceEquals(Board,boardWriteBaseline) || boardDeleteEntry is null && Board?.Permission!=0 || boardDeleteEntry is not null && !boardModerationAllowed || Player is not {} p || (p.X,p.Y)!=boardWritePosition || p.Name!=boardWriteAuthor)
        {FinishBoardWrite("Notice changed or unavailable. Open the board again.",false);return false;}
        packet=boardDeleteEntry is {} entry?session.DeleteBoardNotice(command.Value,entry.Id):session.WriteBoardNotice(command.Value,boardDraft!);boardCommand=null;
        boardWritePhase=1;boardWriteVerificationDue=true;boardWriteDeadline=NowMilliseconds+10000;return true;
    }
    private byte[]? TakeBoardWriteVerification(RechargedSession session)
    {
        if(!boardWriteVerificationDue || !BoardWritePending)return null;
        boardWriteVerificationDue=false;
        return boardWritePhase==1?session.OpenBoard(boardWriteKind):session.ReadBoardPost(boardWriteContext,boardWritePostId);
    }
    private bool ApplyBoardWrite(ReadOnlySpan<byte> packet)
    {
        if(!BoardWritePending || boardWritePhase==0 || boardWriteScene!=SceneRevision)return false;
        try
        {
            if(packet[0]==36 && boardWritePhase==1)
            {
                var list=WorldBoard.Parse(packet);
                if(list.Page!=boardWriteBaseline!.Page)throw new InvalidDataException("Board page changed during confirmation.");
                if(boardDeleteEntry is {} removed)
                {
                    if(!boardDismissed){Board=list;BoardPost=null;}
                    FinishBoardWrite(list.Entries.Any(e=>e.Id==removed.Id)?"Deletion not confirmed. Reconnect before changing notices.":"Notice deleted.",list.Entries.Any(e=>e.Id==removed.Id));return true;
                }
                var candidates=list.Entries.Where(e=>!boardWriteBaseline!.Entries.Any(old=>old.Id==e.Id)
                    && string.Equals(e.Author,boardWriteAuthor,StringComparison.OrdinalIgnoreCase) && e.Title==boardDraft!.Title).ToArray();
                if(!boardDismissed){Board=list;BoardPost=null;}
                if(candidates.Length!=1){FinishBoardWrite("Notice not confirmed. Reconnect before posting again.",true);return true;}
                boardWritePostId=candidates[0].Id;boardWriteContext=list.Context;boardWritePhase=2;boardWriteVerificationDue=true;
                BoardStatus="Confirming notice…";return true;
            }
            if(packet[0]==21 && boardWritePhase==2)
            {
                var post=WorldBoardPost.Parse(packet);if(post.Id!=boardWritePostId)return false;
                if(post.Text!=boardDraft!.WireBody){FinishBoardWrite("Notice not confirmed. Reconnect before posting again.",true);return true;}
                FinishBoardWrite("Notice posted.",false);return true;
            }
            return false;
        }
        catch(InvalidDataException){FinishBoardWrite("Notice not confirmed. Reconnect before posting again.",true);return true;}
    }
    private void FinishBoardWrite(string? message,bool unconfirmed)
    {
        boardCommand=null;boardDraft=null;boardDeleteEntry=null;boardWriteBaseline=null;boardWriteAuthor=null;boardWritePosition=null;
        boardWriteDeadline=0;boardWriteVerificationDue=false;boardWritePhase=0;BoardWriteUnconfirmed|=unconfirmed;BoardStatus=message;
    }
    private bool ExpireBoardWrite(long now)
    {
        if(!BoardWritePending || now<boardWriteDeadline)return false;
        var sent=boardWritePhase>0;FinishBoardWrite(sent?"Notice not confirmed. Reconnect before posting again.":"Notice not sent. Open the board again.",sent);return true;
    }
    private void InterruptBoard()
    {if(BoardWritePending)FinishBoardWrite(null,boardWritePhase>0);DismissBoard();}
}
