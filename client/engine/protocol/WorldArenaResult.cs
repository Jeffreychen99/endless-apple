namespace Endless.Apple.Protocol;

// Raw 3/78 and 36/78 carry the event kind, two player names, and a numeric result.
internal sealed record WorldArenaResult(WorldEventMessage Message,int? First,int? Second,int? Winner,WorldEventMessage? Log=null)
{
    internal static WorldArenaResult? Read(byte action,ReadOnlySpan<byte> body)
    {
        if(action is not (3 or 46))return null;
        var kind=Field(ref body);
        if(kind.Length!=1)return null;
        int game=EoWire.Number(kind);
        if(game is not (11 or 12))return null;
        string player=WorldChat.Text(Field(ref body),32);
        var other=Field(ref body);
        if(body.Length<5)return null;
        if(game==11)
        {
            var removed=WorldChat.Text(other,32);
            var elimination=new WorldEventMessage(314,2,removed+" ",Suffix:player);
            return action==3?new(new(312,4,player),null,null,null,elimination):new(elimination,null,null,null);
        }
        if(body.Length<11)return null;
        int team=Math.Min(1,EoWire.Number(body.Slice(5,1))),outcome=Math.Min(1,EoWire.Number(body.Slice(6,1)));
        int first=EoWire.Number(body.Slice(7,2)),second=EoWire.Number(body.Slice(9,2));
        if(action==3)return new(new(649,4,player,650+team),first,second,team);
        string victim=WorldChat.Text(other,32);
        return new(new(646+outcome,2,victim,Suffix:player),first,second,null);
    }
    private static ReadOnlySpan<byte> Field(ref ReadOnlySpan<byte> body)
    {
        int end=body.IndexOf((byte)255);
        if(end<0)throw new InvalidDataException("Incomplete arena result.");
        var field=body[..end];body=body[(end+1)..];return field;
    }
}
public sealed partial class RechargedWorldState
{
    public Func<int,string?>? EventLabel {private get;set;}
    private bool ReceiveArenaResult(byte action,ReadOnlySpan<byte> body)
    {
        try
        {
            if(WorldArenaResult.Read(action,body) is not {} result)return false;
            if(result.First is {} first && result.Second is {} second)
            {
                var score=scoreboard??new(0,0,false,[],0);
                long now=NowMilliseconds;
                SetScoreboard(score.WithPoints(first,second,now+1600,now) with
                {
                HighlightedTeams=result.Winner is {} team?score.HighlightedTeams|(1<<team):score.HighlightedTeams});
            }
            if(result.Winner.HasValue)Sound(35);
            if(EventLabel is {} label && (result.Log??result.Message) is {} entry)
                AddChat(new(++chatId,WorldChatChannel.System,"Server",entry.Format(label)));
            if(result.Log is not null && EventLabel is {} labels)
                AddChat(new(++chatId,WorldChatChannel.System,"Server",result.Message.Format(labels)));
            return QueueEventMessage(result.Message);
        }
        catch(InvalidDataException){return false;}
    }
}
