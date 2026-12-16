namespace Endless.Apple.Protocol;

// The 0.4.59 Windows board paints the name and level (4d6a0c).
public sealed record DungeonBoard(string Name,int Level)
{
    internal static DungeonBoard Parse(ReadOnlySpan<byte> body)
    {
        if(body.Length<16)throw new InvalidDataException("Incomplete dungeon board.");
        var fields=body[16..];
        var end=fields.IndexOf((byte)255);
        var name=end<0?fields:fields[..end];
        return new(name.IsEmpty?"":WorldChat.Text(name,160),EoWire.Number(body.Slice(6,2)));
    }
}
public sealed partial class RechargedSession
{
    internal byte[] ReadDungeonBoard(int x,int y)=>Packet(1,53,[..EoWire.Number(1,1),..EoWire.Number(x,1),..EoWire.Number(y,1)]);
}
public sealed partial class RechargedWorldState
{
    public DungeonBoard? DungeonBoard {get;private set;}
    private WorldCommand? dungeonRequest;
    private long dungeonDeadline;
    public bool RequestDungeonBoard(int x,int y)
    {
        if(worldWireVersion!=RechargedWireVersion.Current0459 || !Entered || TransitionPending || CutsceneInputLocked ||
            HumanVerificationRequired || x is <0 or >249 || y is <0 or >249 || dungeonRequest is not null)return false;
        var command=new WorldCommand(CommandKind.DungeonBoard,x,Amount:y,Generation:SceneRevision);
        if(!moves.Writer.TryWrite(command))return false;
        dungeonRequest=command;dungeonDeadline=NowMilliseconds+10000;
        return true;
    }
    private byte[]? DispatchDungeonBoard(WorldCommand cmd,RechargedSession session)
    {
        if(cmd!=dungeonRequest)return null;
        if(cmd.Generation!=SceneRevision || TransitionPending || HumanVerificationRequired){CloseDungeonBoard();return null;}
        return session.ReadDungeonBoard(cmd.Value,cmd.Amount);
    }
    private bool ReceiveDungeonBoard(ReadOnlySpan<byte> body)
    {
        if(dungeonRequest?.Generation!=SceneRevision || TransitionPending)return false;
        dungeonRequest=null;dungeonDeadline=0;
        try{DungeonBoard=Endless.Apple.Protocol.DungeonBoard.Parse(body);}
        catch(InvalidDataException){return false;}
        return true;
    }
    public void CloseDungeonBoard(){DungeonBoard=null;dungeonRequest=null;dungeonDeadline=0;}
    private void ExpireDungeonBoard(){if(dungeonDeadline>0 && NowMilliseconds>=dungeonDeadline)CloseDungeonBoard();}
}
