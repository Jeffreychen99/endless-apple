namespace Endless.Apple.Protocol;

public sealed record WorldEventMessage(int Label,int Seconds,string Prefix="",int SuffixLabel=0,string Suffix="",string Insert="")
{
    public string Format(Func<int,string?> label)=>Prefix+label(Label)+Insert+(SuffixLabel==0?"":label(SuffixLabel))+Suffix;
}
public sealed record MapHazard(int Kind,long Started);
public sealed record WorldDefeat(int Kind,int Source,int Value);

public sealed partial class RechargedWorldState
{
    internal const byte MinigameActivityAction=251;
    private long nextMinigameActivity;
    public long MinigameActivityRevision {get;private set;}
    private bool ReceiveMinigameActivity(ReadOnlySpan<byte> body)
    {
        if(body.Length<2)return false;
        try{_=EoWire.Number(body[..2]);}
        catch(InvalidDataException){return false;}
        if(NowMilliseconds<nextMinigameActivity)return false;
        nextMinigameActivity=NowMilliseconds+1000;MinigameActivityRevision++;return true;
    }

    private readonly Queue<WorldEventMessage> waitingMessages=[];
    private long eventMessageUntil;
    private MapHazard? hazard;
    public MapHazard? Hazard=>hazard is {} shown && NowMilliseconds-shown.Started<2500?shown:null;
    private bool ReceiveHazard(ReadOnlySpan<byte> body)
    {
        if(body.Length!=1)return false;
        try{hazard=new(EoWire.Number(body),NowMilliseconds);return true;}
        catch(InvalidDataException){return false;}
    }
    public WorldEventMessage? EventMessage {get;private set;}
    public WorldDefeat? Defeat {get;private set;}

    private void ClearEventMessages()
    {
        arenaLayout=0;nextMinigameActivity=0;hazard=null;EventMessage=null;eventMessageUntil=0;waitingMessages.Clear();
    }

    private bool AdvanceEventMessage()
    {
        if(EventMessage is null || NowMilliseconds<eventMessageUntil)return false;
        EventMessage=null;
        if(waitingMessages.TryDequeue(out var next))StartEventMessage(next);
        return true;
    }

    private void StartEventMessage(WorldEventMessage message)
    {
        EventMessage=message;eventMessageUntil=NowMilliseconds+message.Seconds*1000L;
    }

    private bool ReceiveEventMessage(byte action,ReadOnlySpan<byte> body)
    {
        WorldEventMessage? message;
        try
        {
            if(action==44)
            {
                if(body.Length!=1 || EoWire.Number(body)!=11)return false;
                message=new(311,4);Sound(34);
            }
            else if(action==31)
            {
                // Windows 53921c..539455 reads the kind and remaining player count,
                // then combines EDS 657/658 for four seconds.
                if(body.Length!=2)return false;
                _=EoWire.Number(body[..1]);
                message=new(657,4,SuffixLabel:658,Insert:EoWire.Number(body[1..]).ToString());
            }
            else if(action==70)message=new(739,5,WorldChat.Text(body,32));
            else if(action==35)
            {
                if(body.Length!=2)return false;
                int kind=EoWire.Number(body[..1]),players=EoWire.Number(body[1..]);
                message=kind switch
                {
                    1=>new(656,4,players.ToString()),11 or 12 or 13 or 14=>new(313,4,players.ToString()),
                    21=>new(737,4),_=>null
                };
                if(kind is 11 or 12 or 13 or 21)Sound(5);
                else if(kind==14)Sound(117);
            }
            else
            {
                if(body.Length!=1)return false;
                message=EoWire.Number(body) switch
                {
                    1=>new(653,5),2=>new(648,4),3=>new(654,4),4 or 14=>new(655,4),
                    5=>new(661,4),6=>new(662,4),7=>new(663,4),11=>new(703,5),
                    12=>new(704,5),13=>new(705,4),15=>new(706,2),21=>new(736,5),
                    23=>new(738,5),25=>new(820,5),26=>new(821,5),27=>new(822,4),_=>null
                };
            }
        }
        catch(InvalidDataException){return false;}
        if(message is null)return false;
        return QueueEventMessage(message);
    }
    internal static WorldEventMessage? ReadFlagEvent(ReadOnlySpan<byte> body)
    {
        int split=body.IndexOf((byte)255);
        if(split!=3 || EoWire.Number(body[..1])!=13)return null;
        int action=EoWire.Number(body.Slice(1,1)),team=EoWire.Number(body.Slice(2,1));
        if(action>3 || team>3)return null;
        var name=body[(split+1)..];int end=name.IndexOf((byte)255);
        string actor=WorldChat.Text(end<0?name:name[..end],32);
        return action==3?new(707,4,actor,650+team):new(708+action,4,actor,711+team);
    }

    private bool ReceiveFlagEvent(ReadOnlySpan<byte> body)
    {
        try
        {
            if(ReadFlagEvent(body) is not {} flag)return false;
            if(flag.Label==709)Sound(16);
            else if(flag.Label==707)Sound(17);
            return QueueEventMessage(flag);
        }
        catch(InvalidDataException){return false;}
    }

    private bool QueueEventMessage(WorldEventMessage message)
    {
        if(EventMessage is null)StartEventMessage(message);
        else if(waitingMessages.Count<5)waitingMessages.Enqueue(message);
        return true;
    }
}
