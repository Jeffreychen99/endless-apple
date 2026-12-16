namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    public Func<int,WorldQuestRepository,int,bool>? JournalOfferEligible {private get;set;}
    private WorldCommand? lastJournalOffer;

    public bool CanAcceptJournalOffer(int quest,int scene)
    {
        return IsJournalOfferEligible(quest,scene) &&
            !(lastJournalOffer is {} previous && previous.Generation==scene && NowMilliseconds<previous.Expires);
    }

    private bool IsJournalOfferEligible(int quest,int scene) =>
        worldWireVersion==RechargedWireVersion.Current0459 && scene==SceneRevision && Entered && !TransitionPending && !CutsceneInputLocked
        && !HumanVerificationRequired && Player is {Downed:false,Hp:>0}
        && quest is >0 and <=64008 && !UnavailableQuestOffers.Contains(quest)
        && PlayerLevel is {} level && QuestRepository is {} repository
        && JournalOfferEligible?.Invoke(quest,repository,level)==true;

    public bool RequestJournalOffer(int quest,int scene)
    {
        if(!CanAcceptJournalOffer(quest,scene))return false;
        var request=new WorldCommand(CommandKind.JournalOffer,quest,Generation:scene,Expires:NowMilliseconds+10000);
        if(!moves.Writer.TryWrite(request))return false;
        lastJournalOffer=request;return true;
    }

    private void ResolveJournalOffer(WorldQuestRepository? repository)
    {
        if(lastJournalOffer is {} pending &&
            (repository?.Active.ContainsKey(pending.Value)==true ||
             repository?.Completed.Contains(pending.Value)==true ||
             UnavailableQuestOffers.Contains(pending.Value)))
            lastJournalOffer=null;
    }

    private byte[]? DispatchJournalOffer(WorldCommand command,RechargedSession session)
    {
        if(command!=lastJournalOffer)return null;
        if(NowMilliseconds>=command.Expires || !IsJournalOfferEligible(command.Value,command.Generation))
        {
            lastJournalOffer=null;
            return null;
        }
        return session.AcceptJournalOffer(command.Value);
    }
}

public sealed partial class RechargedSession
{
    // Windows mode 35 (4a5b33 -> 500678): raw 13/77, selector zero, quest short.
    internal byte[] AcceptJournalOffer(int quest)=>Packet(16,57,[..EoWire.Number(0,1),..EoWire.Number(quest,2)]);
}
