namespace Endless.Apple.Protocol;

public enum QuestNotificationKind { Started,AlreadyStarted,AlreadyCompleted,Completed }
public sealed record WorldQuestNotification(int QuestId,QuestNotificationKind Kind)
{
    public string Notification(Func<int,string?>? questName=null)
    {
        var title=questName?.Invoke(QuestId);
        if(string.IsNullOrWhiteSpace(title))title=$"Quest {QuestId}";
        return (Kind switch {QuestNotificationKind.Started=>"Quest started: ",QuestNotificationKind.AlreadyStarted=>"Quest already started: ",QuestNotificationKind.Completed=>"Quest completed: ",_=>"Quest already completed: "})+title;
    }
    public static WorldQuestNotification Parse(ReadOnlySpan<byte> packet)
    {
        // Current58eecf /591aa3 /591c31: quest short; original EDS846–848.
        if(packet.Length!=4 || packet[1]!=57 || packet[0] is not (16 or 242 or 243))throw new InvalidDataException("Unsupported quest notification.");
        var id=EoWire.Number(packet.Slice(2,2));if(id<=0)throw new InvalidDataException("Invalid quest notification identity.");
        return new(id,packet[0] switch {16=>QuestNotificationKind.Started,242=>QuestNotificationKind.AlreadyStarted,_=>QuestNotificationKind.AlreadyCompleted});
    }
}
