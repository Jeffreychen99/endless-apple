using Endless.Apple.Protocol;
namespace Endless.Apple.World;

public static class WorldSkillRules
{
    public static string? Unmet(WorldSkillOffer offer,WorldSkills? skills,WorldAttributes? attributes,int? level,
        int? classId,ClassCatalog classes,WorldQuestHistory? history)
    {
        if(skills is null)return "Your learned skills are unavailable.";
        bool Learned(int id){for(var i=0;i<skills.Entries.Count;i++)if(skills.Entries[i].Id==id)return true;return false;}
        if(Learned(offer.SkillId))return "Already learned.";
        if(offer.RequiredQuest>0 && history?.QuestIds.Contains(offer.RequiredQuest)!=true)return "Requires completed quest progress.";
        if(offer.MinimumLevel>0 && !(level>=offer.MinimumLevel))return $"Requires level {offer.MinimumLevel}.";
        if(!classes.Matches(classId,offer.ClassId))return $"Requires {classes.Find(offer.ClassId)??"another class"}.";
        var minimum=offer.MinimumAttributes;
        if((minimum.Strength|minimum.Intelligence|minimum.Wisdom|minimum.Agility|minimum.Constitution|minimum.Charisma)>0
            && (attributes is null || attributes.Strength<minimum.Strength || attributes.Intelligence<minimum.Intelligence
                || attributes.Wisdom<minimum.Wisdom || attributes.Agility<minimum.Agility
                || attributes.Constitution<minimum.Constitution || attributes.Charisma<minimum.Charisma))return "Attribute requirements are not met.";
        for(var i=0;i<offer.RequiredSkills.Count;i++)if(offer.RequiredSkills[i]>0 && !Learned(offer.RequiredSkills[i]))return "Learn the required skills first.";
        return null;
    }
}
