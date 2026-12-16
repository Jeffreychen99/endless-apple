"""Bind an offered quest, including verified repeat-quest header aliases."""

def matches_quest(dialogue,task):
    if dialogue.get('QuestId')==task['questId']:return True
    titles=dialogue.get('Titles') or []
    return (dialogue.get('QuestId')==task.get('dialogueHeaderQuestId') and len(titles)==1
            and titles[0].get('Id')==task['questId'])
