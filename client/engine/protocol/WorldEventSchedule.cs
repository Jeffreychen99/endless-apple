namespace Endless.Apple.Protocol;

public sealed record ScheduledEvent(string Name,int StartsIn,int Kind,bool Reshuffles,int Map,int Detail)
{
    internal static IReadOnlyList<ScheduledEvent> Read(ReadOnlySpan<byte> body)
    {
        var rows=new List<ScheduledEvent>();
        while(!body.IsEmpty)
        {
            int split=body.IndexOf((byte)255);
            var entry=split<0?body:body[..split];
            if(entry.IsEmpty)break;
            if(rows.Count>=512 || entry.Length<10)throw new InvalidDataException("Invalid schedule row.");
            var r=new EoSpanReader(entry[..10]);
            int minutes=r.ReadNumber(2),kind=r.ReadNumber(1),flag=r.ReadNumber(1),map=r.ReadNumber(2),detail=r.ReadNumber(4);
            string name=WorldChat.Text(entry[10..],256);
            rows.Add(new(name,minutes,kind,flag==1,map,detail));
            body=split<0?[]:body[(split+1)..];
        }
        return rows.AsReadOnly();
    }
    public static string Time(int minutes)
    {
        int days=minutes/1440;
        return (days>0?$"{days}d ":"")+$"{minutes%1440/60:00}h {minutes%60:00}m";
    }
}
public sealed partial class RechargedWorldState
{
    public IReadOnlyList<ScheduledEvent>? UpcomingEvents {get;private set;}
    public void CloseUpcomingEvents()=>UpcomingEvents=null;
    private bool ReceiveScheduledEvent(byte action,ReadOnlySpan<byte> body)
    {
        try
        {
            if(action==7)
            {
                if(body.IsEmpty)return false;
                UpcomingEvents=ScheduledEvent.Read(body);return true;
            }
            string announcement;
            if(action==5)announcement="You are eligible for the reward of "+WorldChat.Text(body,256);
            else
            {
                int split=body.IndexOf((byte)255);
                if(split<3)return false;
                var reader=new EoSpanReader(body[..split]);
                int code=reader.ReadNumber(1),requirement=reader.ReadNumber(2);
                string eventName=WorldChat.Text(body[(split+1)..],256);
                var reason=code switch
                {
                    1=>$"minimum level {requirement}",2=>$"maximum level {requirement}",
                    3=>"you were absent at the start",4=>$"not enough NPCs hit ({reader.ReadNumber(3)}/{requirement})",
                    _=>null
                };
                announcement=$"You are not receiving a reward for {eventName}"+(reason is null?".":$" · {reason}.");
            }
            AddChat(new(++chatId,WorldChatChannel.System,"Events",announcement));
            ChatStatus=announcement;return true;
        }
        catch(InvalidDataException){return false;}
    }
}
