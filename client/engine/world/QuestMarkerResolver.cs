using System.Collections.Frozen;
using Endless.Apple.Protocol;
namespace Endless.Apple.World;

/// <summary>Current6d346c available-quest branch, restricted to known eligible offers.</summary>
public sealed class QuestMarkerResolver(QuestCatalog quests,NpcCatalog npcs)
{
    private WorldQuestRepository? previous;
    private int? previousLevel;
    private IReadOnlySet<int>? previousUnavailable;
    private IReadOnlySet<int> result=FrozenSet<int>.Empty;
    public IReadOnlySet<int> AvailableDefinitions(WorldQuestRepository? repository,int? level,IReadOnlySet<int>? unavailable=null)
    {
        if(ReferenceEquals(repository,previous) && level==previousLevel && ReferenceEquals(unavailable,previousUnavailable))return result;
        previous=repository;previousLevel=level;previousUnavailable=unavailable;
        if(repository is null || level is null){result=FrozenSet<int>.Empty;return result;}
        var completed=repository.Completed.ToHashSet();var references=new HashSet<int>();
        foreach(var q in quests.Eligibility)
        {
            if(unavailable?.Contains(q.QuestId)==true || repository.Active.ContainsKey(q.QuestId) || completed.Contains(q.QuestId)
                || q.MaximumLevel>0 && level>q.MaximumLevel || level<q.MinimumLevel
                || q.Prerequisite>0 && !completed.Contains(q.Prerequisite))continue;
            if(q.StartNpc>0)references.Add(q.StartNpc);if(q.EndNpc>0)references.Add(q.EndNpc);
        }
        result=Enumerable.Range(1,npcs.Count).Where(id=>npcs.LinkedQuest(id) is {} reference && references.Contains(reference)).ToFrozenSet();
        return result;
    }
}
