using System.Text.Json;
using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class SpeechTests
{
    private static byte[] N(int n,int width)=>EoWire.Number(n,width);
    private static byte[] Actor(int id,int hp=100)
    {
        var data=Enumerable.Repeat((byte)1,52).ToArray();N(id,2).CopyTo(data,0);N(4,1).CopyTo(data,2);N(5,1).CopyTo(data,3);
        N(hp,3).CopyTo(data,18);N(100,3).CopyTo(data,21);
        return [13,224,..System.Text.Encoding.ASCII.GetBytes($"Offline{id}"),255,..data,255];
    }
    private static byte[] Say(int id,string message)=>[21,200,..N(id,2),..System.Text.Encoding.Latin1.GetBytes(message)];
    public static int Run(string root,string? previewPath=null)
    {
        var count=0;void Check(bool ok,string why){if(!ok)throw new Exception("Speech: "+why);count++;}
        var world=new RechargedWorldState(42);world.Apply(Actor(42));world.Apply(Actor(43));
        world.Apply(Say(43,"Hello there!"));var speech=world.Actors.Single(a=>a.Id==43).Speech!;
        Check(speech.Message=="Hello there!","visible local speaker not attached");
        Check(!JsonSerializer.Serialize(world.Actors.Single(a=>a.Id==43)).Contains("Hello there!"),"world diagnostics exposed message text");
        Check(!JsonSerializer.Serialize(speech).Contains("Hello there!") && !world.Actors.Single(a=>a.Id==43).ToString().Contains("Hello there!"),"record diagnostics exposed message text");
        world.Apply([21,204,..N(43,2),..N(2,1)]);world.Apply(Actor(43));
        Check(ReferenceEquals(speech,world.Actors.Single(a=>a.Id==43).Speech),"appearance/facing restarted speech lifetime");
        foreach(var channel in new byte[]{1,51,70})world.Apply([channel,200,.."Visitor"u8.ToArray(),255,.."Private or distant"u8.ToArray()]);
        world.Apply([22,200,.."A server notice"u8.ToArray()]);
        Check(ReferenceEquals(speech,world.Actors.Single(a=>a.Id==43).Speech),"nonlocal channel replaced world speech");
        world.Apply([21,200,..N(43,2),255]);
        Check(ReferenceEquals(speech,world.Actors.Single(a=>a.Id==43).Speech),"malformed message altered speech");
        world.Apply(Say(43,"A new message"));Check(world.Actors.Single(a=>a.Id==43).Speech!.Message=="A new message","speaker did not replace prior balloon");
        world.Apply(Say(99,"Unknown speaker"));world.Apply(Actor(99));
        Check(world.Actors.Single(a=>a.Id==99).Speech is null,"late actor replayed old message");
        world.Apply([2,206,..N(4,1),..N(5,1),..N(1,1),255,255]);world.Apply(Actor(43));
        Check(world.Actors.Single(a=>a.Id==43).Speech is null,"removed/reappearing actor inherited speech");
        world.Apply(Actor(43,0));world.Apply(Say(43,"Dead"));
        Check(world.Actors.Single(a=>a.Id==43).Speech is null,"known dead actor spoke");
        for(var id=1;id<=40;id++){world.Apply(Actor(id));world.Apply(Say(id,$"Message {id}"));}
        Check(world.Actors.Count(a=>a.Speech is not null)==WorldSpeech.SpeakerLimit,"unbounded world speech");
        Check(world.Actors.Single(a=>a.Id==40).Speech is not null,"newest speaker lost");
        world.Apply([3,216,..N(0,1)]);Check(world.Actors.Count==0,"old map retained speech actors");world.Apply(Actor(43));
        Check(world.Actors.Single(a=>a.Id==43).Speech is null,"new map inherited speech");
        var timed=new WorldSpeech("Hello",1000);
        Check(!timed.Active(999) && timed.Active(1000) && !timed.Active(1000+timed.DurationMilliseconds),"monotonic lifetime boundaries");
        Check(new WorldSpeech(new string('x',2048),0).DurationMilliseconds<=10000,"long text lifetime unbounded");

        var overlay=new SpeechOverlay();var message=new WorldSpeech("A short message.",0);
        Raster Blank(int w=320,int h=240)=>new(w,h,Enumerable.Repeat((byte)255,w*h*4).ToArray());
        var image=Blank();overlay.Draw(image,message,100,120);var builds=overlay.RasterBuilds;
        var warm=Blank();overlay.Draw(warm,message,100,120);
        var start=GC.GetAllocatedBytesForCurrentThread();for(var i=0;i<30;i++)overlay.Draw(warm,message,100+i,120);
        var allocated=GC.GetAllocatedBytesForCurrentThread()-start;
        Check(allocated==0,$"moving cached speech allocated {allocated} bytes per 30 frames");
        Check(builds==1 && overlay.RasterBuilds==1,"moving speaker rebuilt text/art");
        var named=overlay.Layout(320,240,message,100,120,speakerName:"Visitor")!.Value;
        var namedBuilds=overlay.RasterBuilds;
        Check(!named.Body.Rgba.SequenceEqual(overlay.Layout(320,240,message,100,120)!.Value.Body.Rgba),"speaker name did not change lettering");
        Check(ReferenceEquals(named.Body,overlay.Layout(320,240,message,150,120,speakerName:"Visitor")!.Value.Body)
            && overlay.RasterBuilds==namedBuilds,"named balloon rebuilt on movement or toggle");
        var desktop=overlay.Layout(624,480,message,150,160,pixelDensity:1,speakerName:"Visitor",desktopName:DesktopSpeechName.Npc)!.Value;
        var party=overlay.Layout(624,480,message,150,160,pixelDensity:1,speakerName:"Visitor",desktopName:DesktopSpeechName.Party)!.Value;
        var unnamed=overlay.Layout(624,480,message,150,160,pixelDensity:1,desktopName:DesktopSpeechName.Npc)!.Value;
        Check(desktop.Body.Height==unnamed.Body.Height+13 && desktop.Tail.Width==5,"desktop balloon lays name on its own row");
        Check(desktop.Body.Rgba.Where((_,i)=>i%4==3).Contains((byte)160),"desktop balloon retains translucent surface");
        Check(!desktop.Body.Rgba.SequenceEqual(party.Body.Rgba) && ReferenceEquals(desktop.Tail,party.Tail),"NPC and party names differ while tail art is shared");
        Check(ReferenceEquals(desktop.Body,overlay.Layout(624,480,message,160,160,pixelDensity:1,speakerName:"Visitor",desktopName:DesktopSpeechName.Npc)!.Value.Body),"desktop balloon reuses cached text during movement");
        Check(ReferenceEquals(unnamed.Body,overlay.Layout(624,480,message,150,160,pixelDensity:1,desktopName:DesktopSpeechName.Red)!.Value.Body),
            "changing a hidden name color reuses the same desktop raster");
        foreach(var (color,red,green,blue) in new[]{(DesktopSpeechName.Dark,0x61,0x45,0x21),
            (DesktopSpeechName.Red,0x96,0x10,0x10),(DesktopSpeechName.Blue,0x10,0x10,0x96),(DesktopSpeechName.Gold,0xff,0xf0,0x46)})
        {
            var pixels=overlay.Layout(624,480,message,150,160,pixelDensity:1,speakerName:"Visitor",desktopName:color)!.Value.Body.Rgba;
            var matched=false;
            for(var at=0;at<pixels.Length;at+=4)
                if(pixels[at]==red && pixels[at+1]==green && pixels[at+2]==blue && pixels[at+3]==255){matched=true;break;}
            Check(matched,$"original COLORREF for {color}");
        }
        var shifted=Blank();overlay.Draw(shifted,message,150,120);
        Check(!image.Rgba.SequenceEqual(shifted.Rgba),"speech failed to move with its anchor");
        for(var i=0;i<80;i++)overlay.Draw(warm,new("Message "+i,i),120,120);
        Check(overlay.CachedCount==SpeechOverlay.CacheLimit,"raster cache unbounded");
        overlay.Draw(Blank(1,1),message,0,0);
        foreach(var width in new[]{128,160,320,640})
        {
            var small=Blank(width,300);overlay.Draw(small,new(new string('W',2048),10),0,150);overlay.Draw(small,message,width-1,150);
            Check(small.Rgba.Any(p=>p!=255),$"edge/zoom balloon absent at {width}");
        }
        var compact=overlay.Layout(320,600,message,160,300,pixelDensity:1)!.Value;
        foreach(var width in new[]{800,1600,2048})
        {
            var wide=overlay.Layout(width,600,message,width/2,300,pixelDensity:1)!.Value;
            Check(wide.Body.Width==compact.Body.Width && wide.Body.Height==compact.Body.Height
                && wide.Tail.Width==compact.Tail.Width && wide.Tail.Height==compact.Tail.Height,"spectator speech grows with browser width");
            Check(wide.Body.Rgba.SequenceEqual(compact.Body.Rgba),"spectator lettering/art changed at larger viewport");
            Check(wide.Top==compact.Top && Math.Abs(wide.TailLeft+wide.Tail.Width/2-width/2)<=1,"compact speech lost its head anchor");
        }
        var mobile=overlay.Layout(1600,600,message,800,300)!.Value;
        Check(mobile.Body.Height==compact.Body.Height*5,"explicit spectator density changed default mobile scaling");
        var densityBuilds=overlay.RasterBuilds;
        overlay.Layout(1600,600,message,810,300,pixelDensity:1);
        Check(overlay.RasterBuilds==densityBuilds,"density-specific cached bubble rebuilt on movement");
        foreach(var text in new[]{new string('W',2048),"i "+new string('W',150),string.Join(" ",Enumerable.Repeat("i WWWWWWWWWWWWWWW",20))})
            Check(overlay.Layout(320,300,new(text,0),100,120)!.Value.Body.Height<=60,"long word overflow exceeded four-line cap");
        var map=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data","maps","00001.emf")));
        var art=new WorldArtwork(root);var actor=new WorldActor(1,"Offline",map.Width/2,map.Height/2,0,0,0,1,0,100,100,new int[9]);
        var camera=new WorldCamera(actor.X,actor.Y,320,300);var normalPicking=new WorldPicking();var speechPicking=new WorldPicking();
        var baseline=WorldRenderer.Render(map,root,[actor],camera,art,picking:normalPicking);
        var spoken=WorldRenderer.Render(map,root,[actor with {Speech=new("Hello world!",Environment.TickCount64)}],camera,art,picking:speechPicking);
        Check(!baseline.Rgba.SequenceEqual(spoken.Rgba),"world speech not drawn");
        var placements=new List<WorldSpeechPlacement>();
        var sourceSpeech=new WorldSpeech("Native overlay",Environment.TickCount64);
        var deferred=WorldRenderer.Render(map,root,[actor with {Speech=sourceSpeech}],camera,art,speechPlacements:placements);
        Check(baseline.Rgba.SequenceEqual(deferred.Rgba) && placements.Count==1,"native speech collection changed the scene framebuffer");
        Check(placements[0].SpeakerName==actor.Name && placements[0].SpeakerId==actor.Id && ReferenceEquals(placements[0].Speech,sourceSpeech) && placements[0].ViewportWidth==320,"native anchor identity/viewport lost");
        var pickingSame=true;for(var y=0;y<300;y++)for(var x=0;x<320;x++)pickingSame &= normalPicking.ActorAt(x,y)==speechPicking.ActorAt(x,y);
        Check(pickingSame,"balloon swallowed world picking");
        var expired=WorldRenderer.Render(map,root,[actor with {Speech=new("Expired",Environment.TickCount64-20000)}],camera,art);
        Check(baseline.Rgba.SequenceEqual(expired.Rgba),"expired balloon remained visible");
        var hidden=WorldRenderer.Render(map,root,[actor with {Hp=0,Speech=new("Dead",Environment.TickCount64)}],camera,art);
        var deadBaseline=WorldRenderer.Render(map,root,[actor with {Hp=0}],camera,art);
        Check(deadBaseline.Rgba.SequenceEqual(hidden.Rgba),"dead player balloon remained visible");
        var scene=new CutscenePresentation(1,"Playing","Caption",null,[],[],null,100,true);
        var duringScene=WorldRenderer.Render(map,root,[actor with {Speech=new("Hidden",Environment.TickCount64)}],camera,art,cutscene:scene);
        Check(baseline.Rgba.SequenceEqual(duringScene.Rgba),"local speech intruded into cutscene captions");
        var sceneNpc=new WorldNpc(7,2,actor.X,actor.Y,0);
        var sceneSpeech=new WorldSpeech("Spoken during the scene",Environment.TickCount64);
        var speakingScene=scene with {SpeakerDefinition=2,Speech=sceneSpeech};
        var scenePlacements=new List<WorldSpeechPlacement>();
        WorldRenderer.Render(map,root,[actor with {Speech=sourceSpeech}],camera,art,npcs:[sceneNpc],cutscene:speakingScene,speechPlacements:scenePlacements);
        Check(scenePlacements.Count==1 && scenePlacements[0].IsNpc && scenePlacements[0].SpeakerId==7 && ReferenceEquals(scenePlacements[0].Speech,sceneSpeech),"cutscene NPC speech uses native bubble anchors and hides ordinary player speech");
        scenePlacements.Clear();
        WorldRenderer.Render(map,root,[actor],camera,art,npcs:[sceneNpc],cutscene:speakingScene with {Speech=sceneSpeech with {StartedMilliseconds=Environment.TickCount64-20000}},speechPlacements:scenePlacements);
        Check(scenePlacements.Count==0,"expired cutscene bubble does not restart");
        scenePlacements.Clear();
        WorldRenderer.Render(map,root,[actor],camera,art,npcs:[sceneNpc],cutscene:scene,speechPlacements:scenePlacements);
        Check(scenePlacements.Count==0,"narration never invents a speaking NPC");
        if(previewPath is not null)
        {
            File.WriteAllBytes(previewPath,WorldRenderer.Png(spoken));
            var widePlacements=new List<WorldSpeechPlacement>();
            var wideScene=WorldRenderer.Render(map,root,[actor with {Speech=new("Hello world!",Environment.TickCount64)}],
                new WorldCamera(actor.X,actor.Y,1200,600),art,npcs:[new WorldNpc(7,2,actor.X+2,actor.Y,0){Speech=new("A compact NPC bubble.",Environment.TickCount64)}],speechPlacements:widePlacements);
            foreach(var placement in widePlacements)art.Speech.Draw(wideScene,placement.Speech,placement.X,placement.HeadY-placement.Gap,pixelDensity:1);
            File.WriteAllBytes(Path.ChangeExtension(previewPath,"spectator.png"),WorldRenderer.Png(wideScene));
        }
        return count;
    }
}
