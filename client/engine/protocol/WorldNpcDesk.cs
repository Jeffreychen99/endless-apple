namespace Endless.Apple.Protocol;

public enum NpcDeskKind { ShadowMaster, Charger }
public sealed record NpcDesk(NpcDeskKind Kind,int NpcId,bool Remote=false);
internal enum DeskAction { ReadLog=10, Logs=38, Guides=51, Rules=20, Open=36, Apply=17, Withdraw=45 }

public sealed partial class RechargedSession
{
    internal byte[] DeskRequest(NpcDesk desk,DeskAction action,int recordId)
    {
        byte family=desk.Kind==NpcDeskKind.ShadowMaster?(byte)201:(byte)234;
        byte[] body=action switch
        {
            DeskAction.Open when desk.Kind==NpcDeskKind.ShadowMaster => [..EoWire.Number(desk.NpcId,2),..EoWire.Number(desk.Remote?1:0,1)],
            DeskAction.Open => EoWire.Number(desk.NpcId,2),
            DeskAction.Logs or DeskAction.Guides when desk.Kind==NpcDeskKind.ShadowMaster => EoWire.Number(1,1),
            DeskAction.ReadLog when desk.Kind==NpcDeskKind.ShadowMaster => [..EoWire.Number(2,1),..EoWire.Number(recordId,2)],
            DeskAction.Rules when desk.Kind==NpcDeskKind.ShadowMaster => [255],
            DeskAction.Apply when desk.Kind==NpcDeskKind.ShadowMaster => EoWire.Number(1,1),
            DeskAction.Withdraw when desk.Kind==NpcDeskKind.ShadowMaster => EoWire.Number(0,1),
            _=>throw new InvalidDataException("Invalid NPC service request.")
        };
        return Packet((byte)action,family,body);
    }
}

public sealed partial class RechargedWorldState
{
    private sealed record DeskVisit(NpcDesk Desk,int Definition,int Scene,int X,int Y);
    private DeskVisit? deskVisit;
    private WorldCommand? deskCommand;
    private long deskDeadline;
    private bool deskSent,deskExpired;
    public Func<int,NpcDeskKind?>? NpcDeskType {private get;set;}
    public NpcDesk? OpenDesk {get;private set;}
    public ShadowRoster? ShadowRoster {get;private set;}
    public ShadowLog? GuideLog {get;private set;}
    public int GuideRulesRevision {get;private set;}
    public string? GuideRulesNote {get;private set;}
    public bool CanBrowseGuides=>OpenDesk?.Kind==NpcDeskKind.ShadowMaster && (GuideRole>=1 || AdministrativeRank>2);
    public bool BrowseGuides(NpcDesk desk,ShadowList list)=>CanBrowseGuides && Enum.IsDefined(list) &&
        DeskPage(desk,list==ShadowList.Logs?DeskAction.Logs:DeskAction.Guides);
    public bool ReadGuideLog(NpcDesk desk,ShadowEntry row)
    {
        if(!CanBrowseGuides || ShadowRoster is not {Kind:ShadowList.Logs} roster || !roster.Rows.Any(entry=>ReferenceEquals(entry,row)))return false;
        return DeskPage(desk,DeskAction.ReadLog,row.Id);
    }
    public bool ReadGuideRules(NpcDesk desk)=>DeskPage(desk,DeskAction.Rules);
    private bool DeskPage(NpcDesk desk,DeskAction action,int recordId=0)
    {
        if(!ReferenceEquals(OpenDesk,desk) || desk.Kind!=NpcDeskKind.ShadowMaster || DeskPending ||
            deskVisit is not {} visit || !DeskContext(visit) || !QueueDesk(action,recordId))return false;
        DeskNotice("Loading…");return true;
    }
    public bool GuideApplied {get;private set;}
    public int GuideRole {get;private set;}
    public int? GuideRequirement {get;private set;}
    public bool DeskPending=>deskCommand is not null;
    public int? DeskDialog {get;private set;}
    public string? DeskStatus {get;private set;}
    public int DeskRevision {get;private set;}
    private void DeskNotice(string? text,int? dialog=null){DeskStatus=text;DeskDialog=dialog;GuideRequirement=null;DeskRevision++;}
    private bool DeskContext(DeskVisit v)=>SceneRevision==v.Scene && !TransitionPending && !HumanVerificationRequired &&
        Player is {Hp:>0,Downed:false,Sitting:false} p && (p.X,p.Y)==(v.X,v.Y) &&
        (v.Desk.Remote || npcs.TryGetValue(v.Desk.NpcId,out var npc) && npc.DiedMilliseconds is null && npc.DefinitionId==v.Definition &&
        NpcDeskType?.Invoke(npc.DefinitionId)==v.Desk.Kind);

    public bool RequestGuideOffice()
    {
        if(worldWireVersion!=RechargedWireVersion.Current0459 || !Entered || CutsceneInputLocked || MovePending || DeskPending || Player is not {} p)return false;
        var visit=new DeskVisit(new(NpcDeskKind.ShadowMaster,0,true),0,SceneRevision,p.X,p.Y);
        return OpenDeskVisit(visit);
    }

    public bool RequestNpcDesk(int id)
    {
        if(worldWireVersion!=RechargedWireVersion.Current0459 || !Entered || CutsceneInputLocked || MovePending || DeskPending || Player is not {} p ||
            !npcs.TryGetValue(id,out var n) || NpcDeskType?.Invoke(n.DefinitionId) is not {} kind)return false;
        return OpenDeskVisit(new(new(kind,id),n.DefinitionId,SceneRevision,p.X,p.Y));
    }
    private bool OpenDeskVisit(DeskVisit visit)
    {
        if(!DeskContext(visit) || !QueueDesk(DeskAction.Open))return false;
        deskVisit=visit;OpenDesk=null;DeskNotice(null);CancelMovementIntent();return true;
    }
    public bool ChangeGuideApplication(NpcDesk desk,bool apply)
    {
        if(!ReferenceEquals(OpenDesk,desk) || desk.Kind!=NpcDeskKind.ShadowMaster || DeskPending ||
            deskVisit is not {} visit || !DeskContext(visit))return false;
        if(apply && (GuideRole>1 || GuideApplied)){DeskNotice(null,GuideRole>1?258:251);return false;}
        if(!apply && !GuideApplied)return false;
        if(!QueueDesk(apply?DeskAction.Apply:DeskAction.Withdraw))return false;
        DeskNotice("Waiting for the Shadow Master…");return true;
    }
    private bool QueueDesk(DeskAction action,int recordId=0)
    {
        var cmd=new WorldCommand(CommandKind.NpcDesk,(int)action,Amount:recordId,Generation:++deskSequence);
        if(!moves.Writer.TryWrite(cmd))return false;
        deskCommand=cmd;deskSent=deskExpired=false;deskDeadline=NowMilliseconds+10000;return true;
    }
    private int deskSequence;
    private byte[]? DispatchDesk(WorldCommand cmd,RechargedSession session)
    {
        if(cmd!=deskCommand || deskSent)return null;
        if(deskVisit is not {} v || !DeskContext(v)){CloseNpcDesk();return null;}
        deskSent=true;deskDeadline=NowMilliseconds+10000;return session.DeskRequest(v.Desk,(DeskAction)cmd.Value,cmd.Amount);
    }
    private bool ReceiveDesk(byte family,byte action,ReadOnlySpan<byte> body)
    {
        if(family==201 && action==7 && deskVisit is {} rulesVisit && DeskContext(rulesVisit) && !deskExpired)
        {
            try{GuideRulesNote=body.IsEmpty?"":WorldChat.Text(body,2048);}
            catch(InvalidDataException){return false;}
            GuideRulesRevision++;
            if(deskCommand?.Value==(int)DeskAction.Rules){deskCommand=null;deskSent=deskExpired=false;DeskNotice(null);}
            return true;
        }
        if(!deskSent || deskCommand is not {} cmd || deskVisit is not {} v ||
            family!=(v.Desk.Kind==NpcDeskKind.ShadowMaster?201:234))return false;
        if(action==31 && family==201 && !body.IsEmpty)
        {
            int code=EoWire.Number(body[..1]);
            int width=code switch{1=>2,2=>4,_=>0};
            if(body.Length<1+width)return false;
            int? requirement=width==0?null:EoWire.Number(body.Slice(1,width));
            DeskNotice(code>2?"The Shadow Master declined the request.":null,code<=2?255+code:null);GuideRequirement=requirement;
        }
        else if(cmd.Value!=action)return false;
        else if(action==(byte)DeskAction.Open)
        {
            if(family==201 && body.Length<13){DeskNotice("Could not read the Shadow Master’s reply.");}
            else if(!deskExpired && DeskContext(v))
            {
                if(family==201){GuideApplied=EoWire.Number(body.Slice(2,1))!=0;GuideRole=EoWire.Number(body.Slice(12,1));}
                OpenDesk=v.Desk;DeskNotice(null);
            }
        }
        else if(family==201 && action is (byte)DeskAction.Logs or (byte)DeskAction.Guides)
        {
            if(!deskExpired && DeskContext(v) && CanBrowseGuides)
            {
                try{ShadowRoster=ShadowRoster.Parse(action==(byte)DeskAction.Guides?ShadowList.Guides:ShadowList.Logs,body);DeskNotice(null);}
                catch(InvalidDataException){DeskNotice("Could not read the guide list.");}
            }
        }
        else if(family==201 && action==(byte)DeskAction.ReadLog)
        {
            if(!deskExpired && DeskContext(v) && CanBrowseGuides)
            {
                try
                {
                    var log=ShadowLog.Parse(body);
                    if(log.Id!=cmd.Amount)return false;
                    GuideLog=log;DeskNotice(null);
                }
                catch(InvalidDataException){DeskNotice("Could not read the guide log.");}
            }
        }
        else if(family==201 && action is (byte)DeskAction.Apply or (byte)DeskAction.Withdraw)
        {
            if(body.Length<3)return false;
            GuideApplied=action==(byte)DeskAction.Apply;DeskNotice(null,GuideApplied?252:254);
        }
        else return false;
        deskCommand=null;deskSent=deskExpired=false;
        if(OpenDesk is null)deskVisit=null;
        return true;
    }
    public void CloseNpcDesk()
    {
        OpenDesk=null;ShadowRoster=null;GuideLog=null;GuideRulesNote=null;
        if(!deskSent){deskVisit=null;deskCommand=null;}
        else deskExpired=true;
    }
    private bool CheckDesk()
    {
        if(deskVisit is {} visit && !deskExpired && !DeskContext(visit)){CloseNpcDesk();return true;}
        if(deskCommand is null || deskExpired || NowMilliseconds<deskDeadline)return false;
        CloseNpcDesk();DeskNotice("NPC reply delayed. Reconnect before opening this service again.");return true;
    }
    private void ResetDesk(){deskSent=deskExpired=GuideApplied=false;GuideRole=0;CloseNpcDesk();DeskNotice(null);}
}
