namespace Endless.Apple.Protocol;

public sealed partial class RechargedSession
{

    // Official handler 0x508fab calls 0x5052bc: Login/Syn4 with ASCII "k".
    public byte[] CompleteCutscene(int id) => Packet(160,57,EoWire.Number(id,2));

    public byte[] SpendStatPoint(CharacterAttribute stat)=>SpendStatPoints(StatAllocation.Single(stat));
    internal byte[] SpendStatPoints(StatAllocation allocation)
    {
        if(wireVersion is not (RechargedWireVersion.Current0458 or RechargedWireVersion.Current0459))throw new InvalidOperationException("Stat allocation requires the current protocol.");
        return Packet(17,103,allocation.Payload()); // Current wire16/16, 0x4fcf05.
    }
    // Current 0x4fe7d4 / 0x4fe844: same wire33/78, page char1 / char2.
    public byte[] RequestQuestJournal(int page=1)
    {if(page is not (1 or 2))throw new ArgumentOutOfRangeException(nameof(page));return Packet(38,57,EoWire.Number(page,1));}
    // Official 0.4.58 NPC type 20 click 0x4aecc6 -> 0x50321c.
    public byte[] RequestTransport(int npcId)
    {
        if(!WorldNpc.IsAddressableInstance(npcId,wireVersion))throw new ArgumentOutOfRangeException(nameof(npcId));
        return Packet(36,214,[..EoWire.Number(npcId,2),..EoWire.Number(0,1)]);
    }
    // Official confirmation 0x4a32e5..0x4a3334 -> builder 0x503310.
    public byte[] SelectTransport(WorldTransport listing,int index)
    {
        if(index<0 || index>=listing.Options.Count)throw new ArgumentOutOfRangeException(nameof(index));
        return Packet(34,214,[..EoWire.Number(listing.ServiceId,2),..EoWire.Number(index,1),..EoWire.Number(listing.SessionId,4)]);
    }
    public byte[] AbandonQuest(int questId)
    {
        if(questId is <=0 or >=64009)throw new ArgumentOutOfRangeException(nameof(questId));
        // Official journal cancel confirmation 0x4a4bcb calls 0x50455c: quest short only.
        return Packet(45,57,EoWire.Number(questId,2));
    }

    public byte[] TalkToNpc(int npcId,int questId=0)
    {
        if(!WorldNpc.IsAddressableInstance(npcId,wireVersion) || questId is <0 or >64008)throw new ArgumentOutOfRangeException();
        return Packet(35,57,[..EoWire.Number(npcId,2),..EoWire.Number(questId,2)]);
    }
    // 0x500480 / 0x500790; field order follows 0x6d91d5 and 0x6d94f1.
    public byte[] ReplyToQuest(WorldQuestDialog dialog,int? choice)
    {
        if(choice is {} id && !dialog.Choices.Any(c=>c.Id==id))throw new ArgumentOutOfRangeException(nameof(choice));
        return Packet(3,57,[..EoWire.Number(dialog.SessionId,2),..EoWire.Number(dialog.ContextId,2),
            ..EoWire.Number(dialog.DialogId,2),..EoWire.Number(dialog.NpcDefinitionId,2),..EoWire.Number(dialog.QuestId,2),
            ..EoWire.Number(choice is null?1:2,1),..EoWire.Number(choice??0,1)]);
    }
    public byte[] ChooseQuestClass(WorldQuestDialog offer,int classId)
    {
        if(classId is <1 or >252)throw new ArgumentOutOfRangeException(nameof(classId));
        //710158→500160: identical quest reply tokens, kind2, class char.
        return Packet(3,57,[..EoWire.Number(offer.SessionId,2),..EoWire.Number(offer.ContextId,2),
            ..EoWire.Number(offer.DialogId,2),..EoWire.Number(offer.NpcDefinitionId,2),..EoWire.Number(offer.QuestId,2),
            ..EoWire.Number(2,1),..EoWire.Number(classId,1)]);
    }

    public byte[] InspectPaperdoll(int id)
    {
        if(id is <=0 or >64008)throw new ArgumentOutOfRangeException(nameof(id));
        // Official 0x4fe5c8..0x4fe64b: read-only player ID short.
        return Packet(1,227,EoWire.Number(id,2));
    }
    internal byte[] InspectCompletedQuests(int id)
    {
        if(id is <=0 or >64008)throw new ArgumentOutOfRangeException(nameof(id));
        return Packet(38,227,[..EoWire.Number(id,2),..EoWire.Number(0,1)]);
    }

    public byte[] OpenBoard(int kind)
    {
        if(kind is <0 or >7)throw new ArgumentOutOfRangeException(nameof(kind));
        // Official502dc4: wire31/23, board kind short.
        return Packet(36,140,EoWire.Number(kind,2));
    }
    public byte[] OpenSkillTrainer(int npcId)
    {
        if(!WorldNpc.IsAddressableInstance(npcId,wireVersion))throw new ArgumentOutOfRangeException(nameof(npcId));
        // Official NPC type14 click4aeb11 ->500474: wire31/16, instance short.
        return Packet(36,103,EoWire.Number(npcId,2));
    }
    public byte[] LearnSkill(int context,int skillId)
    {
        if(skillId is <=0 or >64008)throw new ArgumentOutOfRangeException(nameof(skillId));
        // Official4a3eaa ->5005c4: wire17/16, trainer context int + skill short.
        // wire16/16 mode1 is SINGLE STAT allocation, never skill learning.
        if(context is <0 or >64008)throw new ArgumentOutOfRangeException(nameof(context));
        return Packet(20,103,[..EoWire.Number(context,4),..EoWire.Number(skillId,2)]);
    }
    internal byte[] ForgetSkill(int context,int skillId)
    {
        if(wireVersion!=RechargedWireVersion.Current0459)throw new InvalidOperationException("Unsupported skill removal protocol.");
        if(context is <0 or >64008)throw new ArgumentOutOfRangeException(nameof(context));
        if(skillId is <=0 or >64008)throw new ArgumentOutOfRangeException(nameof(skillId));
        // Official 502124: raw21/17, context4 then skill2.
        return Packet(27,103,[..EoWire.Number(context,4),..EoWire.Number(skillId,2)]);
    }
    public byte[] DeleteBoardNotice(int context,int id)
    {
        if(context is <1 or >64008 || id is <1 or >64008)throw new ArgumentOutOfRangeException(nameof(id));
        // Current6b5174 ->502b5c: wire24/23, context short + post short.
        return Packet(27,140,[..EoWire.Number(context,2),..EoWire.Number(id,2)]);
    }
    // Current4fe6e8: wire33/48, one raw FF byte. Not nearby appearances.
    public byte[] RequestOnlinePlayers()=>Packet(38,223,[255]);
    public byte[] WriteBoardNotice(int context,WorldBoardDraft draft)=>Packet(16,140,draft.Payload(context));
    public byte[] ReadBoardPost(int context,int id)
    {
        if(context is <0 or >64008 || id is <=0 or >64008)throw new ArgumentOutOfRangeException(nameof(id));
        // Official6b53c8 ->502f4c: wire17/23, context short + post short.
        return Packet(20,140,[..EoWire.Number(context,2),..EoWire.Number(id,2)]);
    }
    public byte[] InspectQuestObject(int x,int y)
    {
        ValidateChestPosition(x,y);
        // Windows 0.4.59 4b17ea -> 505a04: raw 48/77 (0.4.58 raw 51/78).
        return Packet(90,57,[..EoWire.Number(x,1),..EoWire.Number(y,1)]);
    }
    public byte[] OpenWaterSource(int x,int y)
    {
        ValidateChestPosition(x,y);
        // Current4e8650 requires tile64;506694 writes coordinate chars, raw31/60.
        return Packet(36,237,[..EoWire.Number(x,1),..EoWire.Number(y,1)]);
    }
    public byte[] FillWaterContainer(int mode,int challenge,int sourceItemId,bool complete)
    {
        if(mode is <1 or >3 || challenge<0 || sourceItemId is <1 or >64000)throw new ArgumentOutOfRangeException(nameof(sourceItemId));
        // Current506760 /506874: mode char, context/challenge int, source item ID short.
        // 711ac0 resolves the selected ID through the item catalog;711c02 retains
        // that same ID, not its bag position, for506760 and506874.
        return Packet(complete?(byte)42:(byte)17,237,[..EoWire.Number(mode,1),..EoWire.Number(challenge,4),..EoWire.Number(sourceItemId,2)]);
    }
    public byte[] ExitQuestObject(int x,int y)
    {
        ValidateChestPosition(x,y);
        // Windows 0.4.59 confirmation 40 at 4a6245 -> 505824: raw 23/77 (0.4.58 raw 26/78).
        return Packet(31,57,[..EoWire.Number(x,1),..EoWire.Number(y,1)]);
    }

}
