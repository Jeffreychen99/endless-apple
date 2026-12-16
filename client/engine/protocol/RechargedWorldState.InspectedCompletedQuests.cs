namespace Endless.Apple.Protocol;

public sealed record InspectedCompletedQuests(int PlayerId,IReadOnlyList<int> QuestIds);

public sealed partial class RechargedWorldState
{
    public InspectedCompletedQuests? InspectedQuestHistory {get;private set;}
    public string? InspectedQuestHistoryStatus {get;private set;}
    public bool InspectedQuestHistoryPending=>inspectedCompletedPending!=0;
    public int InspectedQuestHistoryTargetId {get;private set;}
    private int inspectedCompletedPending;
    private bool inspectedCompletedSent;
    private long inspectedCompletedDeadline;

    public bool RequestInspectedCompletedQuests(int id)
    {
        if(worldWireVersion!=RechargedWireVersion.Current0459 || !Entered || TransitionPending ||
            CutsceneInputLocked || HumanVerificationRequired || id<=0 || Paperdoll?.PlayerId!=id || inspectedCompletedPending==id)return false;
        if(!moves.Writer.TryWrite(new(CommandKind.InspectCompletedQuests,id,Generation:SceneRevision)))return false;
        inspectedCompletedSent=false;InspectedQuestHistoryTargetId=id;
        inspectedCompletedPending=id;inspectedCompletedDeadline=NowMilliseconds+10000;
        InspectedQuestHistoryStatus="Loading completed quests…";
        return true;
    }

    private void ClearInspectedCompletedQuests()
    {
        FinishInspectedCompletedQuests(null);
        InspectedQuestHistory=null;InspectedQuestHistoryTargetId=0;
    }

    private void FinishInspectedCompletedQuests(string? status)
    {
        inspectedCompletedPending=0;inspectedCompletedSent=false;inspectedCompletedDeadline=0;
        InspectedQuestHistoryStatus=status;
    }

    private bool ExpireInspectedCompletedQuests(long now)
    {
        if(inspectedCompletedPending==0 || now<inspectedCompletedDeadline)return false;
        FinishInspectedCompletedQuests("Completed quests did not respond. Retry to refresh.");
        return true;
    }

    private bool ApplyInspectedCompletedQuests(ReadOnlySpan<byte> payload)
    {
        if(!inspectedCompletedSent || payload.Length<2)return false;
        try
        {
            var id=EoWire.Number(payload[..2]);
            if(id!=inspectedCompletedPending || Paperdoll?.PlayerId!=id)return false;
            if(payload.Length is <3 or >4099 || payload.Length%2==0)
                throw new InvalidDataException("Invalid completed quests layout.");
            var quests=new int[(payload.Length-3)/2];
            for(var i=0;i<quests.Length;i++)
            {
                quests[i]=EoWire.Number(payload.Slice(3+i*2,2));
                if(quests[i]==0)throw new InvalidDataException("Invalid quest ID.");
            }
            InspectedQuestHistory=new(id,Array.AsReadOnly(quests));
            FinishInspectedCompletedQuests(null);
        }
        catch(InvalidDataException){FinishInspectedCompletedQuests("Completed quests unavailable. Retry to refresh.");}
        return true;
    }
}
