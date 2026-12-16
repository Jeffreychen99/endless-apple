using System.Text;
namespace Endless.Apple.Protocol;

public enum WeddingStep { Priest, Options, Invitation, Vows }
public sealed record WeddingPrompt(WeddingStep Step,int Ticket,string Partner)
{
    internal const byte Family=101;
    internal static bool ValidPartner(string name)=>name.Length is >=4 and <=14 && WorldChat.ValidPlayerName(name);
}

public sealed partial class RechargedSession
{
    internal byte[] OpenPriest(int npc)=>Packet(36,WeddingPrompt.Family,EoWire.Number(npc,2));
    internal byte[] WeddingRequest(WeddingPrompt prompt,string partner,int choices)
    {
        const byte family=WeddingPrompt.Family;
        if(prompt.Step is WeddingStep.Priest or WeddingStep.Options && !WeddingPrompt.ValidPartner(partner))
            throw new InvalidDataException("Invalid wedding partner.");
        return prompt.Step switch
        {
            WeddingStep.Priest=>Packet(7,family,[..EoWire.Number(prompt.Ticket,4),255,..Encoding.Latin1.GetBytes(partner)]),
            WeddingStep.Options when WeddingOptions.Valid(choices)=>Packet(1,family,
                [..EoWire.Number(prompt.Ticket,4),..Enumerable.Range(0,WeddingOptions.Choices.Count).Select(i=>(byte)(1+((choices>>i)&1))),255,..Encoding.Latin1.GetBytes(partner)]),
            WeddingStep.Invitation=>Packet(3,family,EoWire.Number(prompt.Ticket,2)),
            WeddingStep.Vows=>Packet(35,family,EoWire.Number(prompt.Ticket,4)),
            _=>throw new InvalidDataException("Unsupported wedding action.")
        };
    }
}

public sealed partial class RechargedWorldState
{
    private sealed record WeddingAction(WorldCommand Command,WeddingPrompt? Prompt,string Partner,int Choices);
    private WeddingAction? weddingAction;
    private (int Id,int Definition,int Scene,int X,int Y)? priestVisit;
    private int? ceremonyTicket;
    private string ceremonyPartner="";
    private int weddingGeneration;
    private long weddingDeadline;
    private bool weddingSent,weddingLate;
    public Func<int,bool>? IsWeddingPriest {private get;set;}
    public WeddingPrompt? Wedding {get;private set;}
    public bool WeddingPending=>weddingAction is not null;
    private bool WeddingSpending=>weddingAction?.Prompt?.Step==WeddingStep.Options && !weddingLate;
    public bool CanSubmitWeddingOptions(WeddingPrompt prompt,int flags)=>ReferenceEquals(Wedding,prompt) &&
        prompt.Step==WeddingStep.Options && PriestContext && !WeddingPending && TransferBaseReady &&
        !InventoryTransferBusy && CanAffordWedding(flags);
    private bool CanAffordWedding(int flags)=>WeddingOptions.Valid(flags) && !InventoryUnsupported && Inventory is {} bag &&
        (bag.Entries.FirstOrDefault(i=>i.ItemId==1)?.Amount??0)>=WeddingOptions.Price(flags);
    public string? WeddingNotice {get;private set;}
    public int? WeddingDialog {get;private set;}
    public int WeddingRevision {get;private set;}
    private bool WeddingReady=>worldWireVersion==RechargedWireVersion.Current0459 && Entered && !TransitionPending &&
        !HumanVerificationRequired && Player is {Hp:>0,Downed:false};
    private bool PriestContext=>WeddingReady && priestVisit is {} v && v.Scene==SceneRevision && Player is {} p &&
        (p.X,p.Y)==(v.X,v.Y) && npcs.TryGetValue(v.Id,out var n) && n.DefinitionId==v.Definition &&
        n.DiedMilliseconds is null && IsWeddingPriest?.Invoke(n.DefinitionId)==true;
    private void WeddingMessage(string? text,int? dialog=null)
    {WeddingNotice=text;WeddingDialog=dialog;WeddingRevision++;}
    private bool QueueWedding(int id,WeddingPrompt? prompt,string partner,int choices)
    {
        if(WeddingPending)return false;
        var cmd=new WorldCommand(CommandKind.Wedding,id,Generation:++weddingGeneration);
        weddingAction=new(cmd,prompt,partner,choices);weddingSent=weddingLate=false;weddingDeadline=NowMilliseconds+10000;
        if(moves.Writer.TryWrite(cmd))return true;
        weddingAction=null;return false;
    }
    public bool RequestPriest(int id)
    {
        if(!WeddingReady || WeddingPending || Player is not {} p || !npcs.TryGetValue(id,out var n) || IsWeddingPriest?.Invoke(n.DefinitionId)!=true)return false;
        priestVisit=(id,n.DefinitionId,SceneRevision,p.X,p.Y);
        if(!PriestContext || !QueueWedding(id,null,"",0)){priestVisit=null;return false;}
        Wedding=null;ceremonyTicket=null;ceremonyPartner="";CancelMovementIntent();WeddingMessage("Speaking to the priest…");return true;
    }
    public bool SubmitWedding(WeddingPrompt prompt,string partner="",int choices=0)
    {
        if(!ReferenceEquals(prompt,Wedding) || !WeddingReady || WeddingPending)return false;
        if(prompt.Step==WeddingStep.Options)partner=prompt.Partner;
        if(prompt.Step is WeddingStep.Priest or WeddingStep.Options &&
            (!PriestContext || !WeddingPrompt.ValidPartner(partner) || string.Equals(partner,Player?.Name,StringComparison.OrdinalIgnoreCase)))return false;
        if(prompt.Step==WeddingStep.Options && !CanSubmitWeddingOptions(prompt,choices))return false;
        if(!QueueWedding(priestVisit?.Id??0,prompt,partner,choices))return false;
        if(prompt.Step is WeddingStep.Priest or WeddingStep.Options)ceremonyPartner=partner;
        WeddingMessage("Waiting for the ceremony…");return true;
    }
    public void CloseWedding()
    {
        Wedding=null;priestVisit=null;
        if(!weddingSent)weddingAction=null;
    }
    private byte[]? DispatchWedding(WorldCommand cmd,RechargedSession session)
    {
        if(weddingAction is not {} action || action.Command!=cmd || weddingSent)return null;
        if(!WeddingReady || action.Prompt?.Step is null or WeddingStep.Priest or WeddingStep.Options && !PriestContext ||
           !ReferenceEquals(action.Prompt,Wedding) || action.Prompt?.Step==WeddingStep.Options &&
           (!TransferBaseReady || !CanAffordWedding(action.Choices))){CloseWedding();return null;}
        weddingSent=true;weddingDeadline=NowMilliseconds+10000;
        return action.Prompt is {} prompt?session.WeddingRequest(prompt,action.Partner,action.Choices):session.OpenPriest(cmd.Value);
    }
    private void FinishWeddingAction()
    {weddingAction=null;weddingSent=weddingLate=false;}
    private static string WeddingName(ReadOnlySpan<byte> body)
    {
        var name=Encoding.Latin1.GetString(body).TrimEnd((char)255);
        return WeddingPrompt.ValidPartner(name)?name:"";
    }
    private bool ReceiveWedding(byte action,ReadOnlySpan<byte> body)
    {
        if(action==36 && body.Length==4 && weddingSent && weddingAction?.Prompt is null)
        {
            if(PriestContext && !weddingLate)
            {
                ceremonyTicket=EoWire.Number(body);
                Wedding=new(WeddingStep.Priest,ceremonyTicket.Value,"");WeddingMessage(null);
            }
            FinishWeddingAction();return true;
        }
        if(action==7 && weddingAction?.Prompt?.Step==WeddingStep.Priest && weddingSent)
        {
            var partner=WeddingName(body);
            if(!weddingLate && PriestContext && ceremonyTicket is {} ticket && string.Equals(partner,ceremonyPartner,StringComparison.OrdinalIgnoreCase))
            {Wedding=new(WeddingStep.Options,ticket,partner);WeddingMessage(null);}
            else{Wedding=null;WeddingMessage("Wedding options did not match the request.");}
            FinishWeddingAction();return true;
        }
        if(action==1 && body.Length>2 && WeddingReady && WeddingName(body[2..]) is {Length:>0} name)
        {
            FinishWeddingAction();ceremonyPartner=name;ceremonyTicket=EoWire.Number(body[..2]);priestVisit=null;
            Wedding=new(WeddingStep.Invitation,ceremonyTicket.Value,name);WeddingMessage(null);return true;
        }
        if(action==2 && body.Length>=2)
        {
            int code=EoWire.Number(body[..2]);
            int dialog=code switch{1=>110,2=>111,3=>114,4=>113,5=>115,6=>116,7=>117,8=>125,_=>0};
            if(dialog==0)return false;
            FinishWeddingAction();Wedding=code==6 && WeddingReady && ceremonyTicket is {} ticket?new(WeddingStep.Vows,ticket,ceremonyPartner):null;
            WeddingMessage(null,dialog);return true;
        }
        if(action is 5 or 9 && body.Length>=7)
        {
            int wallet=EoWire.Number(body[..4]),cost=EoWire.Number(body.Slice(4,3));
            Inventory=Inventory?.WithEons(wallet);FinishWeddingAction();Wedding=null;
            WeddingMessage(action==5?$"Wedding costs paid: {cost:N0} eons.":$"Wedding costs refunded: {cost:N0} eons.");return true;
        }
        return false;
    }
    private bool CheckWedding()
    {
        if(priestVisit is not null && !PriestContext){CloseWedding();return true;}
        if(!WeddingPending || weddingLate || NowMilliseconds<weddingDeadline)return false;
        weddingLate=true;CloseWedding();WeddingMessage("The priest has not replied. Your request will not be repeated.");return true;
    }
    private void ResetWedding()
    {
        FinishWeddingAction();CloseWedding();ceremonyTicket=null;ceremonyPartner="";WeddingMessage(null);
    }
}
