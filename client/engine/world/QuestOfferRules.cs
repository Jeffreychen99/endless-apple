using Endless.Apple.Protocol;

namespace Endless.Apple.World;

public enum QuestOfferCategory { Possible, Daily, Weekly }

public static class QuestOfferRules
{
    public static QuestOfferCategory? Category(int kind) => kind switch
    {
        0 => QuestOfferCategory.Daily,
        1 => QuestOfferCategory.Weekly,
        > 2 => QuestOfferCategory.Possible,
        _ => null,
    };

    // Windows 6d9144 builds the three pages from the current publication and
    // confirmed character state. Active daily/weekly quests remain visible.
    public static bool Includes(QuestEligibility rule,WorldQuestRepository repository,int level)
    {
        if(Category(rule.Kind) is not {} category ||
            (category==QuestOfferCategory.Possible && repository.Active.ContainsKey(rule.QuestId)))
            return false;
        if(rule.OfferGroup>0 && (repository.OfferGroups is not {} groups ||
            (groups.First!=rule.OfferGroup && groups.Second!=rule.OfferGroup)))
            return false;
        return level>=rule.MinimumLevel && (rule.MaximumLevel==0 || level<=rule.MaximumLevel)
            && !repository.Completed.Contains(rule.QuestId)
            && (rule.Prerequisite==0 || repository.Completed.Contains(rule.Prerequisite));
    }

    public static bool CanAccept(QuestEligibility rule,WorldQuestRepository repository,int level) =>
        Category(rule.Kind) is QuestOfferCategory.Daily or QuestOfferCategory.Weekly
        && !repository.Active.ContainsKey(rule.QuestId) && Includes(rule,repository,level);
}
