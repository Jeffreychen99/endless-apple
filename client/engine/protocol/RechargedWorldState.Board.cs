namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    public WorldBoard? Board {get;private set;}
    public WorldBoardPost? BoardPost {get;private set;}
    public string? BoardStatus {get;private set;}
    public bool BoardPending=>boardCommand is not null || BoardWritePending;
    public bool BoardVisible=>!boardDismissed;
    private Func<int,int,int?>? boardAt;
    private (int X,int Y,int Kind)? boardLocation;
    private WorldCommand? boardCommand;
    private bool boardSent,boardDismissed=true;
    private long boardDeadline;
    private bool NearBoard=>boardLocation is {} at && boardAt?.Invoke(at.X,at.Y)==at.Kind && Player is {} p && Math.Abs(p.X-at.X)+Math.Abs(p.Y-at.Y)<=1;
    public bool RequestBoard(int x,int y)
    {
        if(!QuestObjectReady || BoardPending || boardAt?.Invoke(x,y) is not {} kind || kind is <0 or >7
            || Player is not {} p || Math.Abs(p.X-x)+Math.Abs(p.Y-y)>1)return false;
        var command=new WorldCommand(CommandKind.BoardOpen,kind,Generation:SceneRevision);
        if(!moves.Writer.TryWrite(command))return false;
        boardLocation=(x,y,kind);Board=null;BoardPost=null;BeginBoard(command);return true;
    }
    public bool RequestBoardPost(int id)
    {
        if(!QuestObjectReady || BoardPending || !NearBoard || Board?.Entries.Any(e=>e.Id==id)!=true)return false;
        var command=new WorldCommand(CommandKind.BoardPost,id,Generation:SceneRevision,Amount:Board.Context);
        if(!moves.Writer.TryWrite(command))return false;
        BoardPost=null;BeginBoard(command);return true;
    }
    private void BeginBoard(WorldCommand command)
    {CancelMovementIntent();Harvest.Cancel();boardCommand=command;boardSent=false;boardDismissed=false;boardDeadline=NowMilliseconds+10000;BoardStatus="Loading…";}
    public void DismissBoard(){if(BoardWritePending && boardWritePhase==0)FinishBoardWrite(null,false);boardCommand=null;boardDeadline=0;boardSent=false;boardDismissed=true;Board=null;BoardPost=null;boardLocation=null;BoardStatus=null;}
    private bool DispatchBoard(WorldCommand command,RechargedSession session,out byte[]? packet)
    {
        if(command.Kind is CommandKind.BoardWrite or CommandKind.BoardDelete)return DispatchBoardWrite(command,session,out packet);
        packet=null;if(boardCommand!=command)return false;
        if(command.Generation!=SceneRevision || !QuestObjectReady || !NearBoard)
        {boardCommand=null;boardDeadline=0;BoardStatus="Notice board is no longer in reach.";return false;}
        packet=command.Kind==CommandKind.BoardOpen?session.OpenBoard(command.Value):session.ReadBoardPost(command.Amount,command.Value);
        boardSent=true;boardDeadline=NowMilliseconds+10000;return true;
    }
    private bool ApplyBoard(ReadOnlySpan<byte> packet)
    {
        if(BoardWritePending)return ApplyBoardWrite(packet);
        if(!boardSent || boardCommand is not {} command || command.Generation!=SceneRevision)return false;
        try
        {
            if(packet[0]==36 && command.Kind==CommandKind.BoardOpen)Board=WorldBoard.Parse(packet);
            else if(packet[0]==21 && command.Kind==CommandKind.BoardPost)
            {var post=WorldBoardPost.Parse(packet);if(post.Id!=command.Value)return false;BoardPost=post;}
            else return false;
            boardCommand=null;boardDeadline=0;boardSent=false;BoardStatus=null;return true;
        }
        catch(InvalidDataException){boardCommand=null;boardDeadline=0;boardSent=false;BoardStatus="Notice board response unavailable. Close and try again.";return true;}
    }
    private bool ExpireBoard(long now)
    {if(boardCommand is null || boardCommand.Value.Kind is CommandKind.BoardWrite or CommandKind.BoardDelete || now<boardDeadline)return false;boardCommand=null;boardDeadline=0;boardSent=false;BoardStatus="No response. Close and try again.";return true;}
}
