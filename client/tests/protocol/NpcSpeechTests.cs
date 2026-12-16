using Endless.Apple.Protocol;
using Endless.Apple.World;
using System.Text.Json;
internal static class NpcSpeechTests
{
    private static byte[] N(int n,int width)=>EoWire.Number(n,width);
    private static byte[] Row(int id,string text,int log=0)=>[..N(id,2),..N(log,1),..N(text.Length,1),..System.Text.Encoding.Latin1.GetBytes(text)];
    private static byte[] Appearance(int id,int definition=2)=>[13,220,..N(id,2),..N(definition,2),..N(4,1),..N(5,1),..N(0,1),255];
    public static int Run(string? root=null)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        var world=new RechargedWorldState(42){QuestNpcName=id=>id==2?"Guide":null};
        var player=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(player,0);N(100,3).CopyTo(player,18);N(100,3).CopyTo(player,21);
        world.Apply([13,224,.."Preview"u8.ToArray(),255,..player,255]);world.Apply(Appearance(42));world.Apply(Appearance(0));
        world.Apply([21,200,..N(42,2),.."Player words"u8.ToArray()]);var playerSpeech=world.Player!.Speech;
        world.Apply([7,220,..Row(42,"Welcome %NAME%!",1),..Row(0,"Another NPC",2)]);
        Check(world.Npcs.Single(n=>n.Id==42).Speech!.Message=="Welcome Preview!" && ReferenceEquals(world.Player.Speech,playerSpeech),"NPC and player keys remain separate; character token expands");
        Check(world.Npcs.Single(n=>n.Id==0).Speech!.Message=="Another NPC","zero opaque NPC key speaks");
        Check(world.ChatEntries.Last().Channel==WorldChatChannel.Local && world.ChatEntries.Last().Speaker=="Guide" && world.ChatEntries.Last().PlayerId is null,"nonzero log flag resolves NPC catalog name without a player identity");
        world.Apply([50,220,..N(42,2),1,.."Single NPC message"u8.ToArray()]);
        Check(world.Npcs.Single(n=>n.Id==42).Speech!.Message=="Single NPC message","single speech uses text remainder rather than a length or delimiter");
        var beforeSingle=world.ChatEntries;world.Apply([50,220,..N(42,2),2,.."Logged message"u8.ToArray()]);
        Check(world.ChatEntries.Count==beforeSingle.Count+1 && world.ChatEntries.Last().Message=="Logged message","single log flag preserves same NPC semantics");
        foreach(var packet in new byte[][]{[50,220,1],[50,220,..N(42,2),255,65],[50,220,..N(42,2),1,255],[50,220,..N(42,2),1,..Enumerable.Repeat((byte)65,2049)]})
        {var before=world.Npcs.Single(n=>n.Id==42);var log=world.ChatEntries;world.Apply(packet);Check(ReferenceEquals(before,world.Npcs.Single(n=>n.Id==42)) && ReferenceEquals(log,world.ChatEntries),"invalid single speech preserves both snapshots");}
        var speech=world.Npcs.Single(n=>n.Id==42).Speech;var history=world.ChatEntries;
        Check(!JsonSerializer.Serialize(world.Npcs.Single(n=>n.Id==42)).Contains("Welcome") && !world.Npcs.Single(n=>n.Id==42).ToString().Contains("Welcome"),"NPC diagnostics omit ephemeral speech");
        var parsed=WorldNpcSpeech.Parse([7,220,..Row(42,"Sensitive")]).Single();Check(!JsonSerializer.Serialize(parsed).Contains("Sensitive") && !parsed.ToString().Contains("Sensitive"),"message model omits text from diagnostics");
        world.Apply(Appearance(42));world.Apply([21,220,..N(42,2),..N(5,1),..N(6,1),..N(2,1)]);
        Check(ReferenceEquals(speech,world.Npcs.Single(n=>n.Id==42).Speech),"ordinary appearance and movement preserve message lifetime");
        byte[][] malformed=[[7,220,1],[7,220,..Row(0,"valid",1),..Row(42,"bad")[..^1]],[7,220,..N(42,2),1,0],[7,220,..N(42,2),255,1],[7,220,..N(42,2),1,2,0],[7,220,..N(42,2),1,2,255]];
        foreach(var packet in malformed)
        {world.Apply(packet);Check(ReferenceEquals(speech,world.Npcs.Single(n=>n.Id==42).Speech) && ReferenceEquals(history,world.ChatEntries) && world.NpcSpeechIssue is not null,"malformed later row retains entire prior snapshot and log");}
        world.Apply([7,220,..Row(42,"Balloon only")]);Check(ReferenceEquals(history,world.ChatEntries) && world.NpcSpeechIssue is null,"zero log flag leaves log alone");
        world.Apply([7,220,..Row(42,"")]);Check(world.Npcs.Single(n=>n.Id==42).Speech is null,"empty message clears previous balloon");
        world.Apply([7,220,..Row(99,"Unknown",1)]);world.Apply(Appearance(99));Check(world.Npcs.Single(n=>n.Id==99).Speech is null && ReferenceEquals(history,world.ChatEntries),"unknown NPC message does not fabricate or replay later");
        world.Apply([7,220,..Row(42,"Old definition")]);world.Apply(Appearance(42,3));Check(world.Npcs.Single(n=>n.Id==42).Speech is null,"reused instance ID with new definition drops prior speech");
        world.Apply([7,220,..Row(0,"Before removal")]);world.Apply([27,220,..N(0,2)]);world.Apply(Appearance(0));Check(world.Npcs.Single(n=>n.Id==0).Speech is null,"removed instance never inherits speech on respawn");
        for(var id=1;id<=40;id++){world.Apply(Appearance(id));world.Apply([7,220,..Row(id,"Bounded")]);}
        Check(world.Npcs.Count(n=>n.Speech is not null)+world.Actors.Count(a=>a.Speech is not null)==WorldSpeech.SpeakerLimit,"one shared speaker bound across players and NPCs");
        world.Apply([21,200,..N(42,2),.."Player replaces oldest NPC"u8.ToArray()]);Check(world.Npcs.Count(n=>n.Speech is not null)+world.Actors.Count(a=>a.Speech is not null)==WorldSpeech.SpeakerLimit,"player speech shares NPC limit");
        world.Apply([3,216,..N(0,1)]);world.Apply([7,220,..Row(0,"Old scene",1)]);Check(world.Npcs.Count==0 && world.NpcSpeechIssue is null,"travel clears and ignores old-world NPC speech");
        var desktop=new RechargedWorldState(42){NpcSpeechAlwaysLogged=id=>id==12};
        desktop.Apply(Appearance(1,12));desktop.Apply(Appearance(2));
        desktop.Apply([7,220,..Row(1,"Ceremony notice"),..Row(2,"Balloon only")]);
        Check(desktop.ChatEntries.Single() is {Message:"Ceremony notice",LocalTime:null},"priest logs with NPC mirroring and timestamps off");
        desktop.LogNpcSpeech=desktop.TimestampChat=true;
        desktop.Apply([7,220,..Row(2,"Optional NPC chat")]);
        Check(desktop.ChatEntries is [{LocalTime:null},{Message:"Optional NPC chat",LocalTime:not null}],"new mirrored chat receives a timestamp without changing old entries");
        var restricted=new RechargedWorldState(42){NpcSpeechMode=id=>id};
        restricted.Apply([13,224,.."Preview"u8.ToArray(),255,..player,255]);
        restricted.Apply(Appearance(1,1));restricted.Apply(Appearance(2,2));
        restricted.Apply([7,220,..Row(1,"Muted NPC",1),..Row(2,"Too far",1)]);
        Check(restricted.Npcs.All(n=>n.Speech is null) && restricted.ChatEntries.Count==0,
            "Windows speech restrictions apply before balloons and forced chat logging");
        restricted.Apply([21,220,..N(2,2),..N(1,1),..N(1,1),..N(0,1)]);
        restricted.Apply([7,220,..Row(2,"Nearby NPC",1)]);
        Check(restricted.Npcs.Single(n=>n.Id==2).Speech is {Message:"Nearby NPC"} &&
            restricted.ChatEntries is [{Message:"Nearby NPC"}],"range-limited speech admits an NPC exactly two tiles away");
        if(root is not null)
        {
            var art=new WorldArtwork(root);var map=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data","maps","00001.emf")));
            var definition=Enumerable.Range(1,art.Npcs.Count).First(id=>art.Npcs.Name(id)=="Goat");
            var npc=new WorldNpc(42,definition,map.Width/2,map.Height/2,0);var camera=new WorldCamera(npc.X,npc.Y,320,300);
            var actor=new WorldActor(42,"Preview",npc.X-1,npc.Y,0,0,0,1,0,100,100,new int[9]){Speech=new("Player",Environment.TickCount64)};
            var message=new WorldSpeech("Welcome to Aeven!",Environment.TickCount64);var spoken=npc with {Speech=message};
            var normal=WorldRenderer.Render(map,root,[actor],camera,art,[npc]);var image=WorldRenderer.Render(map,root,[actor],camera,art,[spoken]);
            Check(!normal.Rgba.SequenceEqual(image.Rgba),"NPC balloon draws over original scene");
            var placements=new List<WorldSpeechPlacement>();var deferred=WorldRenderer.Render(map,root,[actor],camera,art,[spoken],speechPlacements:placements);
            Check(placements.Count==2 && placements.Any(p=>p.IsNpc && p.SpeakerId==42 && ReferenceEquals(p.Speech,message)) && placements.Any(p=>!p.IsNpc && p.SpeakerId==42),"native overlay preserves both identity namespaces");
            var empty=WorldRenderer.Render(map,root,[actor with {Speech=null}],camera,art,[npc]);Check(deferred.Rgba.SequenceEqual(empty.Rgba),"native collection does not draw duplicate balloons in framebuffer");
            var dead=WorldRenderer.Render(map,root,[actor],camera,art,[spoken with {DiedMilliseconds=Environment.TickCount64}],speechPlacements:placements=[]);Check(!placements.Any(p=>p.IsNpc),"dead NPC cannot display a balloon");
            var scene=new CutscenePresentation(1,"Playing","Caption",null,[],[],null,100,true);
            WorldRenderer.Render(map,root,[actor],camera,art,[spoken],cutscene:scene,speechPlacements:placements=[]);Check(placements.Count==0,"cutscene suppresses both kinds of ordinary speech");
        }
        return checks;
    }
}
