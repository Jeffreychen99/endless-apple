using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class QuestLimitTests
{
    public static int Run(string? root)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception("Quest limits: "+why);checks++;}
        byte[] N(int n,int w)=>EoWire.Number(n,w);
        byte[] Notice(int mode,int quest=85)=>[46,57,..N(mode,1),..(mode is 1 or 3?N(quest,2):[])];
        var state=new RechargedWorldState(42);
        for(var mode=0;mode<=4;mode++)
        {
            var valid=Notice(mode);Check(state.Apply(valid) && state.LastQuestLimit?.Kind==(QuestLimitKind)mode,"verified refusal schema");
            var before=state.LastQuestLimit!;
            Check(before.QuestId==(mode is 1 or 3?85:null),"only per-quest refusal carries a quest identity");
            for(var length=2;length<valid.Length;length++)
            {state.Apply(valid[..length]);Check(ReferenceEquals(before,state.LastQuestLimit) && state.QuestNotificationIssue is not null,"truncated refusal preserves previous notice");}
            state.Apply([..valid,1]);Check(ReferenceEquals(before,state.LastQuestLimit),"extra fields do not silently change refusal schema");
            state.Apply(valid);Check(!ReferenceEquals(before,state.LastQuestLimit) && state.QuestNotificationIssue is null,"separate valid refusal has fresh presentation identity");
            Check(state.Inventory is null && state.Points is null && state.Experience is null && state.QuestJournal is null && state.QuestHistory is null,"refusal grants no reward, removal, completion or membership");
        }
        var last=state.LastQuestLimit;
        foreach(var bad in new byte[][]{Notice(5),[46,57,255],[46,57,0],Notice(1,0),Notice(3,0),[46,57,2,254,1]})
        {state.Apply(bad);Check(ReferenceEquals(last,state.LastQuestLimit) && state.QuestNotificationIssue is not null,"unknown/invalid refusals remain isolated");}
        Check(new WorldQuestLimit(QuestLimitKind.QuestDaily,85).Message(questName:_=>"Fixture",repeatLimit:_=>3)=="Fixture: repeat limit 3x / day. Wait for the daily reset.","exact confirmed catalog limit and daily period");
        Check(new WorldQuestLimit(QuestLimitKind.QuestWeekly,85).Message(questName:_=>"Fixture",repeatLimit:_=>2).Contains("2x / week"),"weekly period is independent");
        Check(new WorldQuestLimit(QuestLimitKind.QuestDaily,999).Message().Contains("Quest 999: repeat limit reached") && !new WorldQuestLimit(QuestLimitKind.QuestDaily,999).Message().Contains("1x"),"unknown catalog limit is not guessed as one");
        Check(new WorldQuestLimit(QuestLimitKind.QuestDaily,85).Message(repeatLimit:_=>0).Contains("0x"),"confirmed zero is distinct from unknown");
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        var wire=session.Decode(RechargedSession.Transform([39,78,..N(3,1),..N(85,2)],6,true));
        Check(wire[0]==46 && WorldQuestLimit.Parse(wire) is {Kind:QuestLimitKind.QuestWeekly,QuestId:85},"current wire normalization");
        wire=session.Decode(RechargedSession.Transform([26,78,..N(2,1)],6,true));
        Check(wire.SequenceEqual<byte>([31,57,..N(2,1)]) && state.Apply(wire)
            && state.LastQuestLimit is {Kind:QuestLimitKind.UnavailableToday,QuestId:null,DialogId:194},"current raw26 mode2 is the original selected-quest refusal");
        last=state.LastQuestLimit;
        Check(last!.Message()=="The selected quest is unavailable today. Please try again tomorrow.","unavailable is not misreported as a daily completion limit");
        foreach(var bad in new byte[][]{[31,57],[31,57,1],[31,57,2],[31,57,4],[31,57,255],[..wire,1],[..wire,..N(85,2)]})
            Check(state.Apply(bad) && ReferenceEquals(last,state.LastQuestLimit) && state.QuestNotificationIssue is not null,"other modes, truncation, suffixes and inferred IDs are not assigned this refusal");
        state.Apply(wire);Check(state.QuestNotificationIssue is null && !ReferenceEquals(last,state.LastQuestLimit),"valid selected-quest refusal recovers after malformed input");
        Check(state.Inventory is null && state.Points is null && state.Experience is null && state.QuestJournal is null && state.QuestHistory is null,"unavailable notice changes no balance, membership or history");
        if(root is not null)
        {
            var dialogs=DialogCatalog.Load(root);var quests=QuestCatalog.Load(root);
            foreach(var (kind,id) in new[]{(QuestLimitKind.Daily,183),(QuestLimitKind.Weekly,184),(QuestLimitKind.Overall,152),(QuestLimitKind.UnavailableToday,194)})
            {
                var notice=new WorldQuestLimit(kind);
                Check(notice.DialogId==id && notice.Message(x=>dialogs.Find(x)?.Text)==dialogs.Find(id)!.Text,"original current EDS text");
                Check(notice.Message()==dialogs.Find(id)!.Text,"missing optional EDS uses verified English fallback");
            }
            Check(quests.RepeatLimit(85) is not null && quests.RepeatLimit(64008) is null,"real quest limit exists, unknown remains absent");
            Check(quests.RepeatLimit(3100)==3 && quests.RepeatLimit(3208)==2 && quests.RepeatLimit(85)==0,"independently audited current repeat limits");
        }
        return checks;
    }
}
