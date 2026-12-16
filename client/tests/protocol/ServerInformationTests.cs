using System.Text;
using Endless.Apple.Protocol;

internal static class ServerInformationTests
{
    public static int Run()
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception("Server information: "+why);checks++;}
        byte[] Notice(string title="A passage",string text="Explore the cave.",int? presentation=null)=>
            [35,3,..Encoding.Latin1.GetBytes(title),255,..Encoding.Latin1.GetBytes(text),255,..presentation is {} id?EoWire.Number(id,2):Array.Empty<byte>()];
        var world=new RechargedWorldState(42);
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        var packet=Notice(presentation:12);
        var decoded=session.Decode(RechargedSession.Transform([30,3,..packet[2..]],6,true));
        Check(decoded.SequenceEqual(packet),"current wire30/3 normalizes without changing payload");
        Check(world.Apply(decoded) && world.ServerInformation is {Title:"A passage",Text:"Explore the cave.",PresentationId:12},"world path retains both fields and presentation metadata");
        Check(world.ServerInformationScene==world.SceneRevision && world.ServerInformationIssue is null,"information belongs to current scene");
        Check(world.ServerNoticeRevision==0 && world.Inventory is null && world.QuestJournal is null && world.Player is null,"information cannot confirm dialogue, rewards, identity or inventory");
        var previous=world.ServerInformation;
        foreach(var malformed in new byte[][]{[35,3],[35,3,65,255],[..packet,1],[35,3,255,255],Notice(text:"bad\u0001"),Notice(text:new string('A',1025)),[..Notice(),255,254]})
            Check(world.Apply(malformed) && ReferenceEquals(world.ServerInformation,previous) && world.ServerInformationIssue is not null,"malformed message is contained and preserves previous valid information");
        Check(world.Apply(Notice(text:"One\r\nTwo\rThree")) && world.ServerInformation is {Text:"One\nTwo\nThree",PresentationId:0} && world.ServerInformationIssue is null,"valid message clears issue and normalizes line endings");
        previous=world.ServerInformation;world.Apply(Notice(text:"One\r\nTwo\rThree"));
        Check(!ReferenceEquals(previous,world.ServerInformation),"separate identical messages remain independent events");
        Check(world.Apply(Notice(title:"",text:"Body only")) && world.ServerInformation!.Text=="Body only","empty title does not discard content");
        Check(world.Apply(Notice(title:"Title only",text:"")) && world.ServerInformation!.Title=="Title only","empty body does not discard title");
        var actor=Enumerable.Repeat((byte)1,52).ToArray();EoWire.Number(42,2).CopyTo(actor,0);EoWire.Number(100,3).CopyTo(actor,18);
        world.Apply([13,224,.."Preview"u8.ToArray(),255,..actor,255]);world.Apply(Notice(text:"Hello %NAME%."));
        Check(world.ServerInformation!.Text=="Hello Preview.","information reuses confirmed character syntax without a new token parser");
        var unknown=new RechargedWorldState(42);unknown.Apply(Notice(text:"Hello %NAME%."));
        Check(unknown.ServerInformation!.Text=="Hello %NAME%.","missing context does not fabricate a character identity");
        Check(!world.Apply([99,3]),"other information-family messages retain their own handling");
        return checks;
    }
}
