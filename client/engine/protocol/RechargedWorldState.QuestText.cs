namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    // An inspected player's profile must never become the local character's class.
    public int? ConfirmedClassId {get;private set;}
    public Func<int,string?>? QuestClassName {private get;set;}
    public Func<int,string?>? QuestItemName {private get;set;}
    public Func<int,string?>? QuestNpcName {private get;set;}
    private WorldQuestDialog? questDialogueTemplate,questDialogueRendered;
    private (string? Name,int? Gender,string? Class,int? RequirementId,int? RequirementAmount,string? ItemName,string? NpcName) questTextContext;
    private WorldQuestJournal? questTextJournal;
    private int questRequirementQuestId=-1;
    private WorldQuestEntry? questRequirement;
    public WorldQuestDialog? QuestDialogue
    {
        get
        {
            if(questDialogueTemplate is null)return null;
            if(!ReferenceEquals(questTextJournal,QuestJournal) || questRequirementQuestId!=questDialogueTemplate.QuestId)
            {
                questTextJournal=QuestJournal;questRequirementQuestId=questDialogueTemplate.QuestId;questRequirement=null;
                if(QuestJournal is {} journal)foreach(var entry in journal.Entries)
                {if(entry.QuestId!=questRequirementQuestId)continue;if(questRequirement is not null){questRequirement=null;break;}questRequirement=entry;}
            }
            var requirement=questRequirement;
            var context=(Player?.Name,Player?.Gender,ConfirmedClassId is {} id?QuestClassName?.Invoke(id):null,requirement?.RequiredItemId,requirement?.RequiredAmount,
                requirement is {RequiredItemId:>0}?QuestItemName?.Invoke(requirement.RequiredItemId):null,requirement is {RequiredItemId:>0}?QuestNpcName?.Invoke(requirement.RequiredItemId):null);
            if(questDialogueRendered is null || context!=questTextContext)
            {
                questDialogueRendered=questDialogueTemplate.ForCharacter(context.Item1,context.Item2,context.Item3).ForRequirements(requirement,_=>context.Item6,_=>context.Item7);
                questTextContext=context;
            }
            return questDialogueRendered;
        }
        private set {questDialogueTemplate=value;questDialogueRendered=null;}
    }
}
