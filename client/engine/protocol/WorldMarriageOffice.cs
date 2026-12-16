using System.Text;
namespace Endless.Apple.Protocol;

public enum MarriageService { Approval=1, Divorce=2 }
public sealed record MarriageOffice(int Ticket)
{
    internal const byte Family=240;
}

public sealed partial class RechargedSession
{
    internal byte[] OpenMarriageOffice(int npcId)=>Packet(36,MarriageOffice.Family,EoWire.Number(npcId,2));
    internal byte[] SubmitMarriageRequest(MarriageOffice office,MarriageService service,string partner)
    {
        if(service is not (MarriageService.Approval or MarriageService.Divorce) || !WeddingPrompt.ValidPartner(partner))
            throw new InvalidDataException("Invalid marriage registration.");
        return Packet(1,MarriageOffice.Family,[..EoWire.Number((int)service,1),..EoWire.Number(office.Ticket,4),255,..Encoding.Latin1.GetBytes(partner)]);
    }
}

public sealed partial class RechargedWorldState
{
    private sealed record MarriageVisit(int Npc,int Definition,int Scene,int X,int Y);
    private MarriageVisit? lawVisit;
    private WorldCommand? lawCommand;
    private (MarriageOffice Office,MarriageService Service,string Partner)? lawSubmission;
    private bool lawSent,lawLate;
    private long lawDeadline;
    public Func<int,bool>? IsMarriageLawyer {private get;set;}
    public MarriageOffice? Lawyer {get;private set;}
    public int? MarriageDialogId {get;private set;}
    public string? MarriageNotice {get;private set;}
    public int MarriageNoticeRevision {get;private set;}
    public bool LawyerPending=>lawCommand is not null;
    private bool LawContext=>lawVisit is {} v && v.Scene==SceneRevision && !TransitionPending && !HumanVerificationRequired &&
        Player is {Hp:>0,Downed:false,Sitting:false} p && (p.X,p.Y)==(v.X,v.Y) && npcs.TryGetValue(v.Npc,out var n) &&
        n.DiedMilliseconds is null && n.DefinitionId==v.Definition && IsMarriageLawyer?.Invoke(n.DefinitionId)==true;
    private void SetLawNotice(string? text,int? dialog=null){MarriageNotice=text;MarriageDialogId=dialog;MarriageNoticeRevision++;}
    public bool RequestLawyer(int id)
    {
        if(worldWireVersion!=RechargedWireVersion.Current0459 || Player is not {} p || !TransferBaseReady || InventoryTransferBusy ||
            LawyerPending || !npcs.TryGetValue(id,out var n) || IsMarriageLawyer?.Invoke(n.DefinitionId)!=true)return false;
        lawVisit=new(id,n.DefinitionId,SceneRevision,p.X,p.Y);
        if(!LawContext || !QueueLaw(id)){lawVisit=null;return false;}
        CancelMovementIntent();Lawyer=null;SetLawNotice(null);return true;
    }
    private bool QueueLaw(int id)
    {
        var cmd=new WorldCommand(CommandKind.Lawyer,id);
        lawSent=lawLate=false;lawCommand=cmd;lawDeadline=NowMilliseconds+10000;
        if(moves.Writer.TryWrite(cmd))return true;
        lawCommand=null;return false;
    }
    public bool RequestMarriageRegistration(MarriageOffice office,MarriageService service,string name)
    {
        if(!ReferenceEquals(office,Lawyer) || LawyerPending || !LawContext || !TransferBaseReady || InventoryTransferBusy ||
            service is not (MarriageService.Approval or MarriageService.Divorce) || !WeddingPrompt.ValidPartner(name) ||
            string.Equals(name,Player?.Name,StringComparison.OrdinalIgnoreCase))return false;
        lawSubmission=(office,service,name);
        if(!QueueLaw(lawVisit!.Npc)){lawSubmission=null;return false;}
        SetLawNotice("Waiting for registration…");return true;
    }
    private byte[]? DispatchLawyer(WorldCommand cmd,RechargedSession session)
    {
        if(lawCommand!=cmd || lawSent)return null;
        if(!LawContext || lawSubmission is {} s && !ReferenceEquals(s.Office,Lawyer)){CloseLawyer();return null;}
        lawSent=true;lawDeadline=NowMilliseconds+10000;
        return lawSubmission is {} request?session.SubmitMarriageRequest(request.Office,request.Service,request.Partner):session.OpenMarriageOffice(cmd.Value);
    }
    private bool ReceiveLawyer(byte action,ReadOnlySpan<byte> body)
    {
        if(action==2 && body.Length>=2 && EoWire.Number(body[..2])==7)
        {
            SetLawNotice(null,124);
            if(Paperdoll?.PlayerId==playerId)RequestPaperdoll(playerId);
            return true;
        }
        if(!lawSent || lawCommand is null)return false;
        if(action==36 && lawSubmission is null && body.Length==3)
        {
            if(LawContext && !lawLate){Lawyer=new(EoWire.Number(body));SetLawNotice(null);}
        }
        else if(action==2 && lawSubmission is not null && body.Length>=2)
        {
            int code=EoWire.Number(body[..2]);
            int dialog=code switch{1=>119,2=>120,3=>121,4=>56,5=>122,6=>123,_=>0};
            if(dialog==0 || code==3 && body.Length<5)return false;
            if(code==3)
            {
                int balance=EoWire.Number(body.Slice(2,3));
                Inventory=Inventory?.WithEons(balance);
                if(Paperdoll?.PlayerId==playerId)RequestPaperdoll(playerId);
            }
            SetLawNotice(code==4?"You do not have enough eons for this service.":null,dialog);
        }
        else return false;
        lawCommand=null;lawSubmission=null;lawSent=lawLate=false;return true;
    }
    public void CloseLawyer(){lawVisit=null;Lawyer=null;if(!lawSent){lawCommand=null;lawSubmission=null;}}
    private bool CheckLawyer()
    {
        if(lawVisit is not null && !LawContext){CloseLawyer();return true;}
        if(lawCommand is null || lawLate || NowMilliseconds<lawDeadline)return false;
        lawLate=true;CloseLawyer();SetLawNotice("Registration reply delayed. Reconnect before trying again.");return true;
    }
    private void ResetLawyer(){lawSent=lawLate=false;CloseLawyer();SetLawNotice(null);}
}
