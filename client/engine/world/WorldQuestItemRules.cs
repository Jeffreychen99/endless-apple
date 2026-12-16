using Endless.Apple.Protocol;
namespace Endless.Apple.World;

/// <summary>Current6d3874 eligibility for a quest-starting inventory item.</summary>
public static class WorldQuestItemRules
{
    public static bool CanUse(int questId,QuestCatalog catalog,int? level,WorldQuestJournal? journal,WorldQuestHistory? history)
    {
        var rule=catalog.Rule(questId);
        return rule is not null && journal is not null && history is not null && level is {} confirmed
            && !journal.Entries.Any(q=>q.QuestId==questId)
            && (rule.MinimumLevel<=0 || confirmed>=rule.MinimumLevel) && (rule.MaximumLevel<=0 || confirmed<=rule.MaximumLevel)
            && (rule.Prerequisite<=0 || history.QuestIds.Contains(rule.Prerequisite));
    }
}
