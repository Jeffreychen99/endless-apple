namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    public string? NpcSpeechIssue {get;private set;}
    public bool LogNpcSpeech {get;set;}
    public Func<int,bool>? NpcSpeechAlwaysLogged {private get;set;}
    public Func<int,int>? NpcSpeechMode {private get;set;}
    private bool ApplyNpcSpeech(ReadOnlySpan<byte> packet)
    {
        IReadOnlyList<WorldNpcSpeech> updates;
        try{updates=WorldNpcSpeech.Parse(packet);}
        catch(InvalidDataException){NpcSpeechIssue="An unsupported NPC message was skipped.";return true;}
        if(TransitionPending)return true;
        var now=NowMilliseconds;
        foreach(var update in updates)
        {
            if(!npcs.TryGetValue(update.NpcId,out var npc) || npc.DiedMilliseconds is not null)continue;
            var speechMode=NpcSpeechMode?.Invoke(npc.DefinitionId);
            if(speechMode==1 || speechMode==2 &&
                (Player is not {} listener || Math.Abs(npc.X-listener.X)+Math.Abs(npc.Y-listener.Y)>2))continue;
            // Current5153dd expands character tokens without a quest context.
            var text=WorldQuestText.ForCharacter(update.Message,Player?.Name,Player?.Gender,
                ConfirmedClassId is {} classId?QuestClassName?.Invoke(classId):null);
            if(text.Length>0)TrimWorldSpeech(now,npc.Speech is {} previous && previous.Active(now));
            npcs[npc.Id]=npc with {Speech=text.Length==0?null:new(text,now)};
            if(text.Length>0 && (update.Log || LogNpcSpeech || NpcSpeechAlwaysLogged?.Invoke(npc.DefinitionId)==true))AddChat(new(++chatId,WorldChatChannel.Local,QuestNpcName?.Invoke(npc.DefinitionId)??"NPC",text));
        }
        NpcSpeechIssue=null;return true;
    }
    private void TrimWorldSpeech(long now,bool replacing)
    {
        foreach(var old in actors.Values.Where(a=>a.Speech is {} s && !s.Active(now)).ToArray())actors[old.Id]=old with {Speech=null};
        foreach(var old in npcs.Values.Where(a=>a.Speech is {} s && !s.Active(now)).ToArray())npcs[old.Id]=old with {Speech=null};
        if(replacing || actors.Values.Count(a=>a.Speech is not null)+npcs.Values.Count(a=>a.Speech is not null)<WorldSpeech.SpeakerLimit)return;
        var actor=actors.Values.Where(a=>a.Speech is not null).MinBy(a=>a.Speech!.StartedMilliseconds);
        var npc=npcs.Values.Where(a=>a.Speech is not null).MinBy(a=>a.Speech!.StartedMilliseconds);
        if(actor is not null && (npc is null || actor.Speech!.StartedMilliseconds<=npc.Speech!.StartedMilliseconds))actors[actor.Id]=actor with {Speech=null};
        else if(npc is not null)npcs[npc.Id]=npc with {Speech=null};
    }
}
