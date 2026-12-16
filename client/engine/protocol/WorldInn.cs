using System.Text;

namespace Endless.Apple.Protocol;

public sealed record WorldInn(int Id,int Service,int Ticket,IReadOnlyList<string> Questions)
{
    internal const byte Family=221;
    internal static WorldInn Parse(ReadOnlySpan<byte> data)
    {
        int separator=data.IndexOf((byte)255);
        if(separator!=6)throw new InvalidDataException("Invalid inn header.");
        var r=new EoSpanReader(data[..6]);
        int id=r.ReadNumber(3),service=r.ReadNumber(1),ticket=r.ReadNumber(2);
        if(id>=253*253)throw new InvalidDataException("Inn identity exceeds request width.");
        data=data[(separator+1)..];
        var questions=new string[3];
        for(int i=0;i<3;i++)
        {
            int end=data.IndexOf((byte)255);
            var value=end<0?data:data[..end];
            if(value.Length>1024)throw new InvalidDataException("Invalid town question.");
            questions[i]=Encoding.Latin1.GetString(value);
            if(questions[i].Any(char.IsControl))throw new InvalidDataException("Invalid town question.");
            data=end<0?[]:data[(end+1)..];
        }
        return new(id,service,ticket,Array.AsReadOnly(questions));
    }
    internal static bool ValidAnswers(IReadOnlyList<string> answers)=>answers.Count==3 && answers.All(
        a=>a.Length<=253 && a.All(c=>c is >= ' ' and < (char)255 && !char.IsControl(c)));
}
public enum InnAction { Open, RequestPrice, Pay, Register, Resign }

public sealed partial class RechargedSession
{
    internal byte[] OpenInn(int npc)=>Packet(36,WorldInn.Family,EoWire.Number(npc,2));
    internal byte[] InnRequest(InnAction what,WorldInn inn,IReadOnlyList<string>? answers=null)
    {
        var id=EoWire.Number(inn.Id,2);var ticket=EoWire.Number(inn.Ticket,2);
        return what switch
        {
            InnAction.RequestPrice=>Packet(1,WorldInn.Family,[..ticket,..id]),
            InnAction.Pay=>Packet(3,WorldInn.Family,[..ticket,..id]),
            InnAction.Resign=>Packet(27,WorldInn.Family,id),
            InnAction.Register when answers is not null && WorldInn.ValidAnswers(answers)=>Packet(2,WorldInn.Family,
                [..ticket,255,..id,255,..Encoding.Latin1.GetBytes(answers[0]),255,..Encoding.Latin1.GetBytes(answers[1]),255,..Encoding.Latin1.GetBytes(answers[2])]),
            _=>throw new InvalidOperationException("Invalid inn request.")
        };
    }
}

public sealed partial class RechargedWorldState
{
    private sealed record InnRequestData(WorldCommand Command,InnAction Action,WorldInn? Offer,string[]? Answers);
    private InnRequestData? innRequest;
    private (int Npc,int Definition,int Scene,int X,int Y)? innVisit;
    private bool innSent,innLate;
    private long innDeadline;
    public Func<int,bool>? IsInnkeeper {private get;set;}
    public WorldInn? Inn {get;private set;}
    public int? InnPrice {get;private set;}
    public string? InnNotice {get;private set;}
    public bool InnPending=>innRequest is not null;
    private bool InnContext=>innVisit is {} v && v.Scene==SceneRevision && !HumanVerificationRequired && !TransitionPending &&
        Player is {Hp:>0,Downed:false,Sitting:false} p && p.X==v.X && p.Y==v.Y && npcs.TryGetValue(v.Npc,out var npc) &&
        npc.DiedMilliseconds is null && npc.DefinitionId==v.Definition && IsInnkeeper?.Invoke(npc.DefinitionId)==true;

    public bool RequestInn(int npcId)
    {
        if(worldWireVersion!=RechargedWireVersion.Current0459 || !TransferBaseReady || InventoryTransferBusy || InnPending ||
            Player is not {} p || !npcs.TryGetValue(npcId,out var n) || IsInnkeeper?.Invoke(n.DefinitionId)!=true)return false;
        innVisit=(npcId,n.DefinitionId,SceneRevision,p.X,p.Y);
        if(!InnContext || !QueueInn(InnAction.Open,npcId,null,null)){innVisit=null;return false;}
        Inn=null;InnPrice=null;InnNotice="Opening inn…";CancelMovementIntent();return true;
    }
    private bool QueueInn(InnAction action,int id,WorldInn? offer,string[]? answers)
    {
        var cmd=new WorldCommand(CommandKind.Inn,id);innRequest=new(cmd,action,offer,answers);
        innSent=innLate=false;innDeadline=NowMilliseconds+10000;
        if(moves.Writer.TryWrite(cmd))return true;
        innRequest=null;return false;
    }
    public bool CanPayInn=>InnPrice is {} price && !InventoryUnsupported && Inventory is {} bag &&
        (bag.Entries.FirstOrDefault(i=>i.ItemId==1)?.Amount??0)>=price;
    public bool RequestInnService(WorldInn offer,InnAction action,IReadOnlyList<string>? answers=null)
    {
        if(!ReferenceEquals(offer,Inn) || !InnContext || InnPending || !TransferBaseReady || InventoryTransferBusy ||
            action is not (InnAction.RequestPrice or InnAction.Pay or InnAction.Register or InnAction.Resign) ||
            action==InnAction.Pay && !CanPayInn || action==InnAction.Register &&
            (answers is null || !WorldInn.ValidAnswers(answers) || offer.Questions.Any(string.IsNullOrWhiteSpace)))return false;
        if(!QueueInn(action,offer.Id,offer,answers?.ToArray()))return false;
        if(action!=InnAction.Pay)InnPrice=null;
        InnNotice="Waiting for the innkeeper…";return true;
    }
    private byte[]? DispatchInn(WorldCommand cmd,RechargedSession session)
    {
        if(innRequest is not {} request || request.Command!=cmd || innSent)return null;
        if(!InnContext || request.Action!=InnAction.Open && !ReferenceEquals(request.Offer,Inn) ||
            request.Action==InnAction.Pay && !CanPayInn){CloseInn();return null;}
        innSent=true;innDeadline=NowMilliseconds+10000;
        return request.Action==InnAction.Open?session.OpenInn(cmd.Value):session.InnRequest(request.Action,request.Offer!,request.Answers);
    }
    private bool ReceiveInn(byte action,ReadOnlySpan<byte> data)
    {
        if(!innSent || innRequest is not {} request)return false;
        try
        {
            switch(request.Action,action)
            {
                case (InnAction.Open,36):
                    if(InnContext && !innLate){Inn=WorldInn.Parse(data);InnNotice=null;}break;
                case (InnAction.RequestPrice,1) when data.Length>=4:
                    if(InnContext && !innLate){InnPrice=EoWire.Number(data[..4]);InnNotice=null;}break;
                case (InnAction.Pay,3) when data.Length>=4:
                    CompleteInnRest(EoWire.Number(data[..4]));break;
                case (InnAction.Resign,27) when data.Length>=1:
                    InnNotice=EoWire.Number(data[..1])==1?"You are no longer a citizen of this town.":"You are not a citizen of this town.";break;
                case (InnAction.Register,2) when data.Length>=1:
                    var incorrect=EoWire.Number(data[..1]);
                    InnNotice=incorrect switch
                    {
                        0=>"Town citizenship granted.",
                        1=>"One answer was incorrect. The citizenship test was unsuccessful.",
                        _=>$"{incorrect} answers were incorrect. The citizenship test was unsuccessful."
                    };
                    if(incorrect==0 && InnContext)Sound(59);
                    break;
                default:return false;
            }
        }
        catch(InvalidDataException){Inn=null;InnNotice="Could not read the innkeeper’s reply.";}
        innRequest=null;innSent=innLate=false;return true;
    }
    private void CompleteInnRest(int wallet)
    {
        Inventory=Inventory?.WithEons(wallet);
        InnPrice=null;InnNotice="Your stay at the inn is complete.";
        // Current 53e43c–53e4c1 restores the confirmed local HP and TP maxima.
        // A receipt arriving after a scene change or defeat must not revive an actor.
        if(TransitionPending || Player is not {Hp:>0,Dead:false} actor)return;
        actors[playerId]=actor with
        {
            Hp=actor.MaxHp>0?actor.MaxHp:actor.Hp,
            Tp=actor.MaxTp is >0?actor.MaxTp:actor.Tp,
            HealthPercent=actor.MaxHp>0?100:actor.HealthPercent
        };
        Sound(23);
    }
    public void CloseInn(){Inn=null;InnPrice=null;innVisit=null;if(!innSent)innRequest=null;}
    private void ResetInn(){innSent=innLate=false;CloseInn();InnNotice=null;}
    private bool CheckInn()
    {
        if(innVisit is not null && !InnContext){CloseInn();return true;}
        if(!InnPending || innLate || NowMilliseconds<innDeadline)return false;
        innLate=true;CloseInn();InnNotice=innSent?"Innkeeper reply delayed. Reconnect before trying again.":"Innkeeper unavailable.";return true;
    }
}
