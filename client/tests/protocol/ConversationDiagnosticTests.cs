using Endless.Apple.Protocol;

internal static class ConversationDiagnosticTests
{
    public static int Run()
    {
        var checks=0;
        void Check(bool value,string message){if(!value)throw new Exception(message);checks++;}
        var attempt=new ConversationDiagnostic(15,5,2,0,1000);
        Check(attempt.Snapshot(1005) is {Outcome:"queued",WriteStartedMilliseconds:null,IncomingPackets:0},"queued is distinct from an actual socket write");
        attempt.WriteStarted(1010);attempt.WriteCompleted(1025);
        attempt.Packet(99,78,7,1030);attempt.Packet(99,78,7,1040);
        attempt.GenericNotice();attempt.Dialogue("npc-mismatch");
        var pending=attempt.Snapshot(1050);
        Check(pending is {Outcome:"waiting",WriteStartedMilliseconds:10,WriteCompletedMilliseconds:25,IncomingPackets:2,GenericNotices:1,DialoguePackets:1},"relative queue/write and incoming activity survive a generic notice and unmatched dialogue");
        Check(pending.Headers.Single() is {Action:99,Family:78,Count:2,FirstMilliseconds:30,LastMilliseconds:40},"unknown raw identifiers and repeated packet counts remain diagnostic");
        Check(attempt.Finish("timeout",6000),"first terminal outcome is retained");
        attempt.Packet(42,78,20,6010);attempt.WriteCompleted(6020);
        Check(!attempt.Finish("dismissed",6030),"cleanup cannot overwrite the timeout evidence");
        var final=attempt.Snapshot(9000);
        Check(final is {Outcome:"timeout",ElapsedMilliseconds:5000,IncomingPackets:2,LastDialogueDisposition:"npc-mismatch"},"finished diagnostics freeze time and headers across late traffic");
        var bounded=new ConversationDiagnostic(1,1,1,0,0);
        for(var i=0;i<80;i++)bounded.Packet((byte)i,78,12,i);
        Check(bounded.Snapshot(80) is {IncomingPackets:80,UnrecordedHeaderPackets:48,Headers.Count:32},"many different headers cannot grow retained storage without bound");
        Check(new ConversationDiagnostic(1,1,1,0,0).Snapshot(50).IncomingPackets==0,"no incoming traffic is distinguishable from a different response");
        var history=new WorldQuestHistory([26,38]);var empty=new WorldQuestJournal([]);
        Check(WorldConversationFeedback.CompletedQuest(26,empty,history,id=>"Training")=="Completed: Training","confirmed inactive completion supplies factual feedback");
        Check(WorldConversationFeedback.CompletedQuest(26,null,history,_=>"Training") is null,"unknown active state cannot be treated as empty");
        Check(WorldConversationFeedback.CompletedQuest(26,empty,null,_=>"Training") is null,"unknown completion cannot be invented");
        Check(WorldConversationFeedback.CompletedQuest(null,empty,history,_=>"Training") is null,"unknown NPC quest association cannot imply completion");
        Check(WorldConversationFeedback.CompletedQuest(27,empty,history,_=>"Training") is null,"another quest's completion is irrelevant");
        var active=new WorldQuestJournal([new(38,1,"Return to Crow Girl",0,0,0,0,0)]);
        Check(WorldConversationFeedback.CompletedQuest(38,active,history,_=>"Crow Hat") is null,"active repeatable quest overrides historical completion");
        Check(WorldConversationFeedback.CompletedQuest(26,empty,history,null)=="This quest is completed.","missing display name has a factual nontechnical fallback");
        return checks;
    }
}
