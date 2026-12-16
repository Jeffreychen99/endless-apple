namespace Endless.Apple.Protocol;

public sealed record GuildRecruitmentOffer(int ApplicantId,string Name,int Scene,bool IsInvitation=false);

public sealed partial class RechargedSession
{
    internal byte[] AcceptGuildInvitation(int inviterId)=>Packet(3,WorldGuildWelcome.Family,[..EoWire.Number(0x4eea,4),..EoWire.Number(inviterId,2)]);
    // Windows 4a8d84 -> 5040e0 sends only the applicant's two-byte ID.
    internal byte[] ApproveGuildApplicant(int applicantId)=>Packet(35,WorldGuildWelcome.Family,EoWire.Number(applicantId,2));
}

public sealed partial class RechargedWorldState
{
    private readonly object recruiterLock=new();
    private GuildRecruitmentOffer? recruiterOffer,pendingApproval;
    private bool approvalSent;
    private long approvalDeadline;
    public bool EnableGuildRecruiterPrompts {get;set;}
    public GuildRecruitmentOffer? RecruiterOffer {get{lock(recruiterLock)return recruiterOffer;}}
    public string? RecruiterStatus {get;private set;}
    private bool GuildRecruitmentDecisionActive {get{lock(recruiterLock)return pendingApproval is not null || recruiterOffer is not null;}}
    private bool RecruiterReady=>registration is null && !GuildEditBusy && departure is null && Entered && !TransitionPending && !HumanVerificationRequired && Player is {Hp:>0,Downed:false};

    private bool ReceiveGuildOffer(ReadOnlySpan<byte> body,bool invitation)
    {
        lock(recruiterLock)
        {
            if(!EnableGuildRecruiterPrompts || worldWireVersion!=RechargedWireVersion.Current0459 || !RecruiterReady ||
                body.Length is <3 or >34 || recruiterOffer is not null || pendingApproval is not null || application is not null ||
                invitation && OwnGuildTag is not null)return false;
            try
            {
                var id=EoWire.Number(body[..2]);
                var name=WorldChat.Text(body[2..],32);
                if(id<=0 || id==playerId || !WorldChat.ValidPlayerName(name))return false;
                recruiterOffer=new(id,name,SceneRevision,invitation);RecruiterStatus=null;return true;
            }
            catch(InvalidDataException){return false;}
        }
    }

    private void ResolveInvitationOnAdmission()
    {
        lock(recruiterLock)
        {
            if(recruiterOffer is {IsInvitation:true})recruiterOffer=null;
            if(pendingApproval is not {IsInvitation:true})return;
            pendingApproval=null;approvalSent=false;approvalDeadline=0;RecruiterStatus=GuildApplicationStatus;
        }
    }

    private bool ApplyRecruiterPacket(int code,ReadOnlySpan<byte> body)
    {
        if(code==13)return ReceiveGuildOffer(body,false);
        lock(recruiterLock)
        {
            // Windows status 8 appends the server's text to the forming-guild window.
            if(code==8 && worldWireVersion==RechargedWireVersion.Current0459 && Entered &&
                (approvalSent && pendingApproval is {IsInvitation:true} || GuildWelcome is not null))
            {
                try
                {
                    var message=WorldChat.Text(body,512);
                    GuildApplicationStatus=message;AppendFormationUpdate(message);
                    if(pendingApproval is {IsInvitation:true}){approvalDeadline=0;RecruiterStatus=null;}
                    if(registration is not null)founderDeadline=0;
                    return true;
                }
                catch(InvalidDataException){return false;}
            }
            if(!approvalSent || pendingApproval is not {IsInvitation:false} approved)return false;
            var status=code switch
            {
                14=>"Your guild rank does not allow this approval.",
                15=>"The guild account has insufficient funds.",
                16=>$"{approved.Name} was accepted into the guild.",
                _=>RecruitmentRefusal(code,body)
            };
            if(status is null)return false;
            RecruiterStatus=status;pendingApproval=null;approvalSent=false;approvalDeadline=0;return true;
        }
    }

    public bool DecideRecruitment(GuildRecruitmentOffer offer,bool approve)
    {
        lock(recruiterLock)
        {
            if(!ReferenceEquals(recruiterOffer,offer))return false;
            if(!approve){recruiterOffer=null;return true;}
            if(!RecruiterReady || offer.IsInvitation && OwnGuildTag is not null || offer.Scene!=SceneRevision || pendingApproval is not null)return false;
            pendingApproval=offer;recruiterOffer=null;
            if(moves.Writer.TryWrite(new(CommandKind.GuildApprove,offer.ApplicantId,Generation:offer.Scene)))return true;
            pendingApproval=null;recruiterOffer=offer;return false;
        }
    }

    private byte[]? PrepareGuildApproval(WorldCommand command,RechargedSession session)
    {
        lock(recruiterLock)
        {
            if(pendingApproval is not {} offer || approvalSent || offer.ApplicantId!=command.Value || offer.Scene!=command.Generation)return null;
            if(!RecruiterReady || offer.IsInvitation && OwnGuildTag is not null || SceneRevision!=offer.Scene)
            {pendingApproval=null;RecruiterStatus="Recruitment request expired.";return null;}
            approvalSent=true;approvalDeadline=NowMilliseconds+WorldRequestTimeouts.InteractionMilliseconds;RecruiterStatus=offer.IsInvitation?"Invitation accepted. Awaiting guild membership.":$"Awaiting confirmation for {offer.Name}.";
            return offer.IsInvitation?session.AcceptGuildInvitation(offer.ApplicantId):session.ApproveGuildApplicant(offer.ApplicantId);
        }
    }
    private bool ExpireRecruiterApproval(long now)
    {
        if(approvalDeadline==0 || now<approvalDeadline)return false;
        lock(recruiterLock)
        {
            if(!approvalSent || approvalDeadline==0 || now<approvalDeadline)return false;
            approvalDeadline=0;
            RecruiterStatus=pendingApproval?.IsInvitation==true?"Guild membership remains unconfirmed. Reconnect to refresh it.":"Guild approval remains unconfirmed. Reconnect to refresh before approving another applicant.";
            return true;
        }
    }
    private void InterruptRecruiter(bool sessionEnded)
    {
        lock(recruiterLock)
        {
            recruiterOffer=null;
            if(sessionEnded || !approvalSent)
            {
                if(approvalSent)RecruiterStatus="Guild approval was not confirmed.";
                pendingApproval=null;approvalSent=false;approvalDeadline=0;
            }
        }
    }
}
