using Endless.Apple.Protocol;
using Endless.Apple.World;
internal static class QuestNotificationTests
{
    private static byte[] N(int n,int width)=>EoWire.Number(n,width);
    public static int Run(string? root)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        var state=new RechargedWorldState(42);
        foreach(var (action,kind,prefix) in new[]{(16,QuestNotificationKind.Started,"Quest started: "),(242,QuestNotificationKind.AlreadyStarted,"Quest already started: "),(243,QuestNotificationKind.AlreadyCompleted,"Quest already completed: ")})
        {
            byte[] valid=[(byte)action,57,..N(85,2)];
            Check(state.Apply(valid) && state.LastQuestNotification is {QuestId:85} notice && notice.Kind==kind && notice.Notification(_=>"Example quest")==prefix+"Example quest","verified named quest event");
            var before=state.LastQuestNotification;
            Check(before!.Notification()==prefix+"Quest 85" && before.Notification(_=>" ")==prefix+"Quest 85","unknown quest title never borrows another quest");
            foreach(var packet in new byte[][]{valid[..2],valid[..3],[..valid,1],[(byte)action,57,1,254],[(byte)action,57,255,254],[(byte)action,57,254,1]})
            {Check(state.Apply(packet) && ReferenceEquals(before,state.LastQuestNotification) && state.QuestNotificationIssue is not null,"malformed notices contained without replacing known notice");}
            state.Apply(valid);Check(!ReferenceEquals(before,state.LastQuestNotification) && state.QuestNotificationIssue is null,"separate identical events can notify again; ordinary snapshots reuse the same object");
            Check(state.Inventory is null && state.Experience is null && state.Points is null && state.QuestJournal is null && state.QuestHistory is null,"notification never awards items, points, XP or predicts journal membership");
        }
        Check(state.LastQuestStateUpdate==85,"refusal notices preserve last authoritative quest-start identity");
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        foreach(var (wire,domain) in new[]{(15,16),(62,242),(63,243)})
        {var packet=session.Decode(RechargedSession.Transform([(byte)wire,78,..N(85,2)],6,true));Check(packet[0]==domain && WorldQuestNotification.Parse(packet).QuestId==85,"current wire normalization retains quest ID");}
        byte[] Appearance(int id)=>[13,220,..N(id,2),..N(2,2),..N(4,1),..N(5,1),1,255];
        state.Apply(Appearance(0));state.Apply(Appearance(42));var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);
        state.Apply([13,224,.."Preview"u8.ToArray(),255,..actor,255]);
        byte[] Speech(string text,int id=0,bool final=false)=>[53,57,..N(id,2),255,..System.Text.Encoding.Latin1.GetBytes(text),..(final?new byte[]{255}:[])];
        foreach(var final in new[]{false,true})
        {
            var packet=Speech("Hello %NAME%",final:final);Check(WorldNpcSpeech.Parse(packet).Single() is {NpcId:0,Log:false},"quest NPC message has separate exact delimiter schema");
            state.Apply(packet);Check(state.Npcs.Single(n=>n.Id==0).Speech?.Message=="Hello Preview" && state.Player!.Speech is null && state.ChatEntries.Count==0,"quest tokens expand only on NPC balloon without a synthetic chat log");
        }
        var previous=state.Npcs.Single(n=>n.Id==0).Speech;
        foreach(var packet in new byte[][]{[53,57],[53,57,1],[53,57,1,254],[53,57,1,254,1],[53,57,255,254,255,65],Speech("bad\u0001"),Speech("bad\u00fftext"),Speech(new string('A',2049))})
        {state.Apply(packet);Check(ReferenceEquals(previous,state.Npcs.Single(n=>n.Id==0).Speech) && state.NpcSpeechIssue is not null,"malformed quest speech preserves prior balloon");}
        state.Apply(Speech("Unknown",99));state.Apply(Appearance(99));Check(state.Npcs.Single(n=>n.Id==99).Speech is null,"unknown NPC identity is not queued for replay");
        state.Apply(Speech(""));Check(state.Npcs.Single(n=>n.Id==0).Speech is null && state.NpcSpeechIssue is null,"empty quest NPC speech clears balloon");
        var normalized=session.Decode(RechargedSession.Transform([45,78,..N(42,2),255,.."Quest speech"u8.ToArray()],6,true));
        Check(normalized[0]==53 && WorldNpcSpeech.Parse(normalized).Single().NpcId==42,"current quest NPC wire normalization");
        state.Apply([3,216,1]);state.Apply(Speech("Old scene"));Check(state.Npcs.Count==0,"transition cannot resurrect old quest NPC speech");
        if(root is not null)
        {var dialogs=DialogCatalog.Load(root);Check(dialogs.Label(846)=="Quest started: " && dialogs.Label(847)=="Quest already started: " && dialogs.Label(848)=="Quest already completed: ","wording agrees with current original English labels");}
        return checks+Updates();
    }
    private static int Updates()
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception("Quest updates: "+why);checks++;}
        byte[] Header(int page)=>[38,57,..N(page,1),1,1,1,1,1,1,1,1,255,255];
        byte[] active=[..Header(1),..N(85,2),..N(3,2),1,.."Talk to Billy Broke."u8.ToArray(),255,..N(0,2),..N(0,2),..N(0,2),255];
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        foreach(var (wire,domain,kind) in new[]{(19,22,QuestUpdateKind.State),(24,27,QuestUpdateKind.Removed),(32,37,QuestUpdateKind.Completed)})
        foreach(var extended in new[]{false,true})
        {
            if(kind==QuestUpdateKind.State && extended)continue;
            var state=new RechargedWorldState(42);state.Apply(active);state.Apply([..Header(2),..N(7,2)]);
            var journal=state.QuestJournal;var history=state.QuestHistory;
            Check(journal?.Entries.Single().QuestId==85 && history?.QuestIds.Single()==7,"independent active/history fixtures");
            byte[] payload=[..N(85,2),..(kind==QuestUpdateKind.State?N(64008,2):extended?[..N(25000,4),..N(100,4)]:Array.Empty<byte>())];
            var packet=session.Decode(RechargedSession.Transform([(byte)wire,78,..payload],6,true));
            Check(packet.SequenceEqual<byte>([(byte)domain,57,..payload]),"current incoming-only event identity");
            Check(state.Apply(packet) && state.LastQuestUpdate is {QuestId:85} update && update.Kind==kind && update.StateId==(kind==QuestUpdateKind.State?64008:null),"complete current event validated");
            Check(extended?state.VisibleQuestReward==new WorldQuestReward(85,25000,100):state.VisibleQuestReward is null,
                "reward banner uses the server display amounts independently of the ledger");
            var previous=state.LastQuestUpdate;var notice=state.LastQuestNotification;
            Check(state.LastQuestStateUpdate==85 && state.QuestNotificationIssue is null,"valid event requests journal reconciliation");
            Check(kind==QuestUpdateKind.Completed?notice?.Kind==QuestNotificationKind.Completed && notice.Notification(_=>"Example errand")=="Quest completed: Example errand":notice is null,"only explicit completion reports completion; removal is not called failure or completion");
            Check(kind==QuestUpdateKind.Completed?state.QuestHistoryStatus=="Refresh for recent completions.":state.QuestHistoryStatus is null,"only completion invalidates cached history presentation");
            var invalid=new List<byte[]>();
            for(var length=2;length<packet.Length;length++)
                if(!(extended && length==4))invalid.Add(packet[..length]); // Short form is independently valid.
            invalid.Add([..packet,1]);invalid.Add([(byte)domain,57,..N(0,2),..payload[2..]]);
            for(var offset=2;offset<packet.Length;offset++)
            {var malformed=packet.ToArray();malformed[offset]=255;invalid.Add(malformed);}
            if(extended)invalid.Add([(byte)domain,57,..N(85,2),253,253,253,253,..N(1,4)]);
            foreach(var bad in invalid)
            {
                Check(state.Apply(bad) && ReferenceEquals(previous,state.LastQuestUpdate) && ReferenceEquals(notice,state.LastQuestNotification)
                    && state.QuestNotificationIssue is not null,"truncated, overflowing or malformed event preserves prior good state/notice");
            }
            Check(ReferenceEquals(journal,state.QuestJournal) && ReferenceEquals(history,state.QuestHistory) && state.Inventory is null && state.Experience is null && state.Points is null && state.PendingAbandonQuestId is null,"events never predict objective removal, history membership, rewards or abandonment settlement");
            state.Apply(packet);Check(!ReferenceEquals(previous,state.LastQuestUpdate) && state.QuestNotificationIssue is null,"distinct equal events are not mistaken for snapshot replay");
            if(kind==QuestUpdateKind.Completed)
                Check(state.LastQuestNotification!.Notification()=="Quest completed: Quest 85","unknown completed title retains explicit ID");
            state.Apply(Header(1));Check(state.QuestJournal?.Entries.Count==0,"only authoritative journal refresh removes objective");
        }
        return checks;
    }
}
