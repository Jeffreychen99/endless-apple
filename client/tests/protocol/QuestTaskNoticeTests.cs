using Endless.Apple.Protocol;
using System.Text;
using System.Text.Json;
internal static class QuestTaskNoticeTests
{
    private static byte[] N(int n,int width)=>EoWire.Number(n,width);
    public static int Run()
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception("Quest task notice: "+why);checks++;}
        byte[] Packet(int count=3,int style=1,string text="Deliver %RITEM_VALNAME%, %NAME%")=>[24,57,..N(85,2),..N(count,2),..N(style,1),..Encoding.Latin1.GetBytes(text)];
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        var normalized=session.Decode(RechargedSession.Transform([20,78,..Packet()[2..]],6,true));
        Check(normalized.SequenceEqual(Packet()),"current raw20/78 normalizes without payload changes");
        var world=new RechargedWorldState(42){QuestItemName=id=>id==5?"Apples":null};
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);
        world.Apply([13,224,.."Preview"u8.ToArray(),255,..actor,255]);
        byte[] journal=[38,57,2,1,1,1,1,1,1,1,1,1,1,..N(85,2),..N(2,2),2,..N(5,2),..N(3,2),.."Objective"u8.ToArray(),255,..N(1,2),..N(0,2),..N(3,2),255];
        world.Apply(journal);var beforeJournal=world.QuestJournal;var player=world.Player;
        Check(beforeJournal?.Entries.Single().RequiredAmount==3,"independent active requirement fixture");
        foreach(var style in Enumerable.Range(0,253))
        {
            Check(world.Apply(Packet(style:style)) && world.LastQuestTaskNotice is {QuestId:85,Count:3} notice && notice.Style==style && notice.Text=="Deliver 3 Apples, Preview","explicit quest context and character syntax");
            var message=world.LastQuestTaskNotice!.Message(_=>"Synthetic quest");
            Check(style switch {0=>message=="Synthetic quest\nDeliver 3 Apples, Preview (failed)",1=>message=="Synthetic quest\nDeliver 3 Apples, Preview   3/3",_=>message=="Synthetic quest\nDeliver 3 Apples, Preview"},"only original style-specific suffixes");
        }
        var last=world.LastQuestTaskNotice;var display=last!.Message();
        Check(display.StartsWith("Quest 85\n") && last.Message(_=>" ")==display,"unknown titles retain explicit ID fallback");
        world.Apply(Packet());Check(!ReferenceEquals(last,world.LastQuestTaskNotice),"separate repeated events retain distinct presentation identities");
        last=world.LastQuestTaskNotice;
        var valid=Packet();
        foreach(var packet in new byte[][]{valid[..2],valid[..3],valid[..4],valid[..5],valid[..6],valid[..7],[24,57,1,254,..valid[4..]],[24,57,255,254,..valid[4..]],[..valid[..6],255,..valid[7..]],Packet(text:"bad\u0001"),Packet(text:"bad\u00ff"),Packet(text:new string('A',1025))})
            Check(world.Apply(packet) && ReferenceEquals(last,world.LastQuestTaskNotice) && world.QuestNotificationIssue is not null,"malformed packet contained without replacing prior notice");
        world.Apply(Packet(count:0));Check(world.LastQuestTaskNotice is {Visible:false} && world.QuestNotificationIssue is null,"zero count follows original invisible guard");
        world.Apply(Packet(count:64008,text:"Maximum"));Check(world.LastQuestTaskNotice!.Message().EndsWith("64008/64008"),"full current short count preserved");
        Check(ReferenceEquals(beforeJournal,world.QuestJournal) && ReferenceEquals(player,world.Player) && world.Inventory is null && world.Experience is null && world.Points is null && world.QuestHistory is null && world.PendingAbandonQuestId is null,"notice cannot remove objectives or fabricate completion, rewards, spending or actors");
        Check(!JsonSerializer.Serialize(last).Contains("Preview") && !last!.ToString().Contains("Preview"),"expanded text excluded from structured and record diagnostics");
        var noticeOnly=WorldQuestTaskNotice.Parse(Packet());
        var other=new WorldQuestEntry(99,2,"",1,0,3,5,8);
        Check(noticeOnly.ForRequirements(other,_=>"Other").Text.Contains("%RITEM_VALNAME%"),"unrelated quest cannot supply requirements");
        Check(noticeOnly.ForCharacter(null).Text.Contains("%NAME%"),"missing character is unknown rather than an invented name");
        // Duplicate active IDs cannot lend ambiguous requirements to the notification.
        world.Apply([..journal,..journal[13..]]);world.Apply(Packet());
        Check(world.LastQuestTaskNotice!.Text=="Deliver %RITEM_VALNAME%, Preview","ambiguous requirement context remains unresolved");
        return checks;
    }
}
