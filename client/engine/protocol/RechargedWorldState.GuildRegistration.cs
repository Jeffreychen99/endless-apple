using System.Text;

namespace Endless.Apple.Protocol;

public sealed record GuildFormationWait(string Name,int RequiredMembers,IReadOnlyList<string> Updates);

public sealed record GuildRegistration(WorldGuildWelcome Master,string Tag,string Name,string Description)
{
    public string? ConfirmationText {get;init;}
}

public sealed partial class RechargedSession
{
    internal byte[] RegisterGuild(GuildRegistration registration,bool confirm)
    {
        var name=confirm?char.ToUpperInvariant(registration.Name[0])+registration.Name[1..]:registration.Name;
        var text=$"ÿ{registration.Tag}ÿ{name}ÿ"+(confirm?registration.Description+"ÿ":"");
        return Packet(confirm?(byte)16:(byte)1,WorldGuildWelcome.Family,
            [..EoWire.Number(registration.Master.Ticket,4),..Encoding.Latin1.GetBytes(text)]);
    }
}

public sealed partial class RechargedWorldState
{
    private enum FounderStep { Request, Waiting, Review, Confirm, Submitted }
    private GuildRegistration? registration;
    private FounderStep founderStep;
    private long founderDeadline;
    private GuildFormationWait? formationWait;
    public GuildFormationWait? FormationWait=>registration is not null && ReferenceEquals(GuildWelcome,registration.Master)?formationWait:null;

    private bool StartFormationWait()
    {
        if(formationWait is not null || founderStep!=FounderStep.Waiting || registration is not {} draft ||
            !ReferenceEquals(draft.Master,GuildWelcome) || !FounderContext)return false;
        formationWait=new(draft.Name,draft.Master.RequiredMembers,Player?.Name is {} name?[name]:[]);
        founderDeadline=0;
        GuildApplicationStatus="Waiting for founding members.";return true;
    }
    private void AppendFormationUpdate(string text)
    {
        if(FormationWait is not {} wait || founderStep!=FounderStep.Waiting)return;
        // Keep the founder visible as newer server messages arrive.
        var rows=wait.Updates.Take(1).Concat(wait.Updates.Skip(1).TakeLast(251)).Append(text).ToArray();
        formationWait=wait with {Updates=Array.AsReadOnly(rows)};
    }
    public GuildRegistration? RegistrationQuote=>founderStep==FounderStep.Review?registration:null;
    private bool FounderContext=>worldWireVersion==RechargedWireVersion.Current0459 && OwnGuildTag is null && application is null &&
        !GuildEditBusy && !GuildRecruitmentDecisionActive && !HumanVerificationRequired && guildVisit is {} visit && GuildContext(visit) &&
        GuildWelcome is not null && guildOpen.Command is null && !discardMemberReply && !untaggedGuildStatusAmbiguous;
    public bool CanRegisterGuild=>registration is null && FounderContext;
    public static bool ValidRegistration(string tag,string name,string description)=>tag.Length is 2 or 3 && WorldGuildInformation.ValidTag(tag) &&
        name.Length is >=4 and <=24 && char.ToUpperInvariant(name[0])==char.ToUpperInvariant(tag[0]) &&
        ValidGuildDescription(name) && ValidGuildDescription(description);

    public bool BeginRegistration(GuildRegistration draft)
    {
        if(!CanRegisterGuild || !ReferenceEquals(GuildWelcome,draft.Master) || !ValidRegistration(draft.Tag,draft.Name,draft.Description))return false;
        if(!CheckFounderFunds(draft))return false;
        formationWait=null;registration=draft;founderStep=FounderStep.Request;
        return QueueFounder("Registering the guild with the Guild Master…");
    }
    public bool DecideRegistration(GuildRegistration draft,bool confirm)
    {
        if(!ReferenceEquals(RegistrationQuote,draft))return false;
        if(!confirm){registration=null;GuildApplicationStatus="Guild registration canceled.";return true;}
        if(!FounderContext || !ReferenceEquals(GuildWelcome,draft.Master))return false;
        if(!CheckFounderFunds(draft)){registration=null;return false;}
        founderStep=FounderStep.Confirm;
        return QueueFounder("Submitting the reviewed guild registration…");
    }
    private bool CheckFounderFunds(GuildRegistration draft)
    {
        if(Inventory is null || InventoryUnsupported){GuildApplicationStatus="Refresh your inventory before registering.";return false;}
        int balance=Inventory.Entries.FirstOrDefault(e=>e.ItemId==1)?.Amount??0;
        if(balance>=draft.Master.RegistrationFee)return true;
        GuildApplicationStatus=$"Registration requires {draft.Master.RegistrationFee:N0} Eons. You have {balance:N0}.";return false;
    }
    private bool QueueFounder(string message)
    {
        GuildApplicationStatus=message;
        if(moves.Writer.TryWrite(guildVisit!.Value with {Kind=CommandKind.GuildRegister}))return true;
        registration=null;GuildApplicationStatus="Guild session unavailable.";return false;
    }
    private byte[]? PrepareRegistration(WorldCommand command,RechargedSession session)
    {
        if(registration is not {} draft || founderStep is not (FounderStep.Request or FounderStep.Confirm))return null;
        if(!FounderContext || !GuildContext(command) || !ReferenceEquals(GuildWelcome,draft.Master))
        {registration=null;GuildApplicationStatus="Guild registration context changed.";return null;}
        if(!CheckFounderFunds(draft)){registration=null;return null;}
        bool confirm=founderStep==FounderStep.Confirm;
        founderDeadline=NowMilliseconds+WorldRequestTimeouts.InteractionMilliseconds;
        founderStep=confirm?FounderStep.Submitted:FounderStep.Waiting;
        GuildApplicationStatus=confirm?"Waiting for guild formation.":"Waiting for the Guild Master and founding members.";
        return session.RegisterGuild(draft,confirm);
    }
    private bool ApplyFounderStatus(int code,ReadOnlySpan<byte> body)
    {
        if(registration is not {} draft || founderStep is FounderStep.Request or FounderStep.Confirm)return false;
        if(code==7)
        {
            if(founderStep!=FounderStep.Waiting)return false;
            if(!FounderContext || !ReferenceEquals(draft.Master,GuildWelcome))
            {registration=null;GuildApplicationStatus="Registration expired. Start again at the Guild Master.";return true;}
            try
            {
                var message=body.IsEmpty?null:WorldGuildInformation.ReadText(body);
                registration=draft with {ConfirmationText=message};
            }
            catch(InvalidDataException){registration=null;GuildApplicationStatus="The fee review could not be read. No payment was sent.";return true;}
            founderStep=FounderStep.Review;GuildApplicationStatus="Review the guild registration fee.";return true;
        }
        string? refusal=code switch {1=>"The Guild Master is busy.",2=>"The guild name was not approved.",3=>"You already belong to a guild.",
            4=>"A founding member left the building.",5=>"That guild name or tag already exists.",_=>null};
        if(refusal is null)return false;
        registration=null;GuildApplicationStatus=refusal;return true;
    }
    private bool ExpireRegistration()
    {
        if(registration is null || founderStep is not (FounderStep.Waiting or FounderStep.Submitted) ||
            founderDeadline==0 || NowMilliseconds<founderDeadline)return false;
        founderDeadline=0;GuildApplicationStatus="No registration reply yet. Reconnect to refresh before trying again.";
        return true;
    }
    private void InterruptRegistration()
    {
        if(registration is null)return;
        if(founderStep is FounderStep.Waiting or FounderStep.Submitted)
            GuildApplicationStatus="Registration is unconfirmed. Reconnect before making another request.";
        else {registration=null;GuildApplicationStatus="Guild registration canceled.";}
    }
}
