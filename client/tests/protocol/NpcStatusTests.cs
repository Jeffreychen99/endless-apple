using Endless.Apple.Protocol;
using Endless.Apple.World;
using System.Security.Cryptography;
internal static class NpcStatusTests
{
    private sealed class FirstNpcSoundRandom:Random {public override int Next(int maxValue)=>0;}
    private static byte[] N(int value,int width)=>EoWire.Number(value,width);
    private static byte[] Appearance(int packed=40,int definition=2)=>[13,220,..N(0,2),..N(definition,2),..N(3,1),..N(4,1),..N(packed,1),255];
    public static int Run(string? root,string? previews=null)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception("NPC status: "+why);checks++;}
        for(var packed=0;packed<=252;packed++)
        {
            if(packed%10>3){try{WorldNpc.ParseAppearance(Appearance(packed));throw new Exception("Bad direction accepted");}catch(InvalidDataException){checks++;}continue;}
            var npc=WorldNpc.ParseAppearance(Appearance(packed)).Single();
            Check(npc.Id==0 && npc.Direction==packed%10 && npc.StatusMode==packed/10,"opaque instance zero and packed mode/direction remain distinct");
            Check(npc.StatusMode==0?npc.StatusStartedMilliseconds==0:npc.StatusStartedMilliseconds>0,"only an actual status has an animation phase");
        }
        var state=new RechargedWorldState(42);state.Apply(Appearance());var first=state.Npcs.Single();
        state.Apply(Appearance());Check(state.Npcs.Single().StatusStartedMilliseconds==first.StatusStartedMilliseconds,"unchanged appearance refresh does not restart status timing");
        state.Apply(Appearance(2));Check(state.Npcs.Single() is {StatusMode:0,StatusStartedMilliseconds:0,Direction:2},"authoritative plain appearance clears sleeping presentation");
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        var normalized=session.Decode(RechargedSession.Transform([22,45,..N(0,2),..N(4,1)],6,true));
        Check(WorldNpcStatus.Parse(normalized) is {NpcId:0,Mode:4},"current independent mode message normalizes exact short/char");
        state.Apply(normalized);Check(state.Npcs.Single() is {StatusMode:4,Direction:2,X:3,Y:4},"independent status changes no NPC coordinate or facing");
        var current=state.Npcs.Single();state.Apply(normalized);Check(state.Npcs.Single().StatusStartedMilliseconds==current.StatusStartedMilliseconds,"repeated identical mode does not restart indicator");
        foreach(var packet in new byte[][]{normalized[..2],normalized[..3],normalized[..4],[..normalized,1],[25,220,255,1,5],[25,220,1,254,255]})
            Check(state.Apply(packet) && state.Npcs.Single().StatusMode==4 && state.NpcStatusIssue is not null,"malformed status isolated from last good NPC state");
        foreach(var mode in new[]{0,1,2,3,4,25,252})
        {state.Apply([25,220,..N(0,2),..N(mode,1)]);Check(state.Npcs.Single().StatusMode==mode && state.NpcStatusIssue is null,"direct status retains full current char range without guessed semantics");}
        state.Apply([25,220,..N(99,2),..N(4,1)]);Check(state.Npcs.Count==1,"unknown status cannot materialize an NPC");
        state.Apply(Appearance());state.Apply([21,220,..N(0,2),..N(4,1),..N(4,1),..N(13,1)]);
        Check(state.Npcs.Single() is {StatusMode:1,Direction:3,X:4,Y:4},"movement updates packed mode and clears old sleeping status");
        state.Apply([21,220,..N(0,2),..N(4,1),..N(4,1),..N(42,1)]);Check(state.Npcs.Single() is {StatusMode:4,Direction:2},"movement may carry a new sleeping mode independently of appearance");
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        state.Apply([13,224,.."Preview"u8.ToArray(),255,..actor,255]);state.Apply(Appearance());
        byte[] alert=[52,46,..N(0,2),2,21,21,2];
        RechargedIdentifiers0459.NormalizeIncoming(alert);
        state.NpcAlertSoundId=id=>id==2?3:null;
        state.Apply(alert);
        var call=state.TakeWorldEffectSoundCues();
        var marker=state.Npcs.Single().Alert;
        Check(marker is {Kind:1} && call is [{Id:3,Bank:WorldSoundBank.Npc} cue] &&
            Math.Abs(cue.Gain-WorldSoundCue.DistanceGain(7,0,0,0))<.001,"alert uses original sound override and gain floor");
        var firstTick=RechargedWorldState.ActorTickDeadline(marker!.Value.StartedMilliseconds,100);
        Check(marker.Value.FrameAt(firstTick-1) is null && marker.Value.FrameAt(firstTick)==5 &&
            marker.Value.FrameAt(firstTick+100)==4 && marker.Value.FrameAt(firstTick+500) is null,"alert follows the six-tick alternating atlas window");
        state.Apply(Appearance());
        Check(state.Npcs.Single().Alert==marker,"same NPC appearance refresh retains the active alert");
        var idleClock=new ManualTimeProvider();
        var idleAudio=new RechargedWorldState(42,timeProvider:idleClock)
            {NpcIdleSoundId=id=>id==2?1:null,NpcIdleSoundRandom=new FirstNpcSoundRandom()};
        idleAudio.Apply([13,224,.."Preview"u8.ToArray(),255,..actor,255]);idleAudio.Apply(Appearance(0));
        Check(idleAudio.TickNpcIdleSounds() && idleAudio.TakeWorldEffectSoundCues() is [{Id:1,Bank:WorldSoundBank.Npc}],
            "idle sound uses the original bank and queues once");
        Check(!idleAudio.TickNpcIdleSounds(),"extra updates cannot replay an idle tick");
        for(int tick=1;tick<=200;tick++)
        {
            idleClock.AdvanceTo(tick*100);
            Check(!idleAudio.TickNpcIdleSounds(),"shared long cooldown suppresses new idle calls");
        }
        idleClock.AdvanceTo(20100);
        Check(idleAudio.TickNpcIdleSounds(),"idle call can recur after the original shared cooldown");
        idleAudio.NpcIdleSoundsEnabled=()=>false;
        idleClock.AdvanceTo(20200);
        Check(!idleAudio.TickNpcIdleSounds(),"muting NPC sounds skips the idle scheduler");
        byte[] Strike(int animate,int kind=1,int target=42,int health=100)=>[35,220,..N(0,2),..N(0,1),..N(kind,1),..N(target,2),..N(health,1),..N(animate,1),..N(0,4),..N(0,1)];
        state.Apply(Strike(0));Check(state.Npcs.Single().StatusMode==4,"damage without attack animation cannot invent a waking pose");
        state.Apply(Strike(1));Check(state.Npcs.Single() is {StatusMode:2,AttackStartedMilliseconds:not null} && state.Player!.Hp==100,"verified attack animation wakes sleeping NPC without invented damage");
        state.Apply(Strike(1,2,0,0));var dead=state.Npcs.Single();state.Apply(normalized);
        Check(dead.DiedMilliseconds is not null && ReferenceEquals(dead,state.Npcs.Single()),"status update cannot resurrect a dying NPC");
        state.Apply(Appearance());state.Apply([3,216,1]);Check(state.Npcs.Count==0,"map transition removes old NPC status");
        foreach(var (age,frame) in new (long,int)[]{(-1,0),(0,0),(299,0),(300,1),(599,1),(600,2),(899,2),(900,3),(1199,3),(1200,0),(long.MaxValue,(int)(long.MaxValue/300%4))})
            Check(NpcStatusArtwork.FrameAt(age)==frame,"original four-frame three-tick indicator cadence");
        foreach(var (age,alternate) in new (long,bool)[]{(-1,false),(0,false),(100,false),(199,false),(200,true),(499,true),(500,false),(700,true)})
            Check(NpcStatusArtwork.AlternateIdleFrame(1,age)==alternate,"continuous idle keeps original200/300ms frame durations");
        foreach(var style in new[]{0,2,3,4,5,252})Check(!NpcStatusArtwork.AlternateIdleFrame(style,250),"noncontinuous styles cannot use the stateless continuous clock");
        Check(new NpcStatusArtwork(null).SleepingFrame(0) is null && new NpcStatusArtwork(new(1,1,new byte[4])).SleepingFrame(1) is null,"missing/unsupported optional atlas omits status art");
        Check(NpcStatusArtwork.SleepingBodyGraphic(0,0)==0 && NpcStatusArtwork.SleepingBodyGraphic(1,4)==0,"unknown graphic/direction has no invented pose");
        if(root is not null)
        {
            var artwork=new WorldArtwork(root);var sheet=artwork.Archive(3).Bitmap(2);var markers=new NpcStatusArtwork(sheet);var hashes=new HashSet<string>();
            for(var frame=0;frame<4;frame++)
            {
                var art=markers.SleepingFrame(frame)!;Check(art is {Width:24,Height:24} && art.Rgba.Where((_,i)=>i%4==3).Any(a=>a!=0),"all original sleeping frames have visible pixels");
                var cyan=0;for(var pixel=0;pixel<art.Rgba.Length;pixel+=4)if(art.Rgba[pixel]==0 && art.Rgba[pixel+1]==255 && art.Rgba[pixel+2]==255 && art.Rgba[pixel+3]>0)cyan++;
                Check(cyan==0,"index-grid cyan never leaks into world status art");
                hashes.Add(Convert.ToHexString(SHA256.HashData(art.Rgba)));
            }
            Check(hashes.Count==4,"four original phases are distinct");
            var supported=Enumerable.Range(1,artwork.Npcs.Count).Where(id=>artwork.Npcs.HasSleepingPose(id) && artwork.Npcs.Graphic(id)>0 && artwork.Archive(24).HasVisibleBitmap(NpcStatusArtwork.SleepingBodyGraphic(artwork.Npcs.Graphic(id),0)) && artwork.Archive(24).HasVisibleBitmap(NpcStatusArtwork.SleepingBodyGraphic(artwork.Npcs.Graphic(id),2))).ToArray();
            Check(supported.Length>0,"verified ENF flags and current original pack support sleeping bodies");
            Console.WriteLine($"Original sleeping-body coverage: {supported.Length} definitions; preview {supported[0]} ({artwork.Npcs.Name(supported[0])}).");
            var bear=supported[0];var graphic=artwork.Npcs.Graphic(bear);
            foreach(var direction in Enumerable.Range(0,4))
            {
                var body=NpcStatusArtwork.SleepingBodyGraphic(graphic,direction);Check(artwork.Archive(24).HasVisibleBitmap(body),"current original front/rear sleeping body has visible pixels");
                if(previews is not null)
                {Directory.CreateDirectory(previews);File.WriteAllBytes(Path.Combine(previews,$"sleep-body-{direction}.png"),WorldRenderer.Png(artwork.Archive(24).Bitmap(body)));}
            }
            var idleCalls=Enumerable.Range(1,artwork.Npcs.Count).Select(artwork.Npcs.IdleSound).Where(id=>id>0).Distinct().ToArray();
            Check(idleCalls.Length>0 && idleCalls.All(id=>File.Exists(Path.Combine(root,WorldSceneSound.RelativePath(id,WorldSoundBank.Npc)!))),
                "original idle metadata references bundled NPC WAVs");
            var continuous=Enumerable.Range(1,artwork.Npcs.Count).Where(id=>artwork.Npcs.IdleStyle(id)==1).ToArray();
            Check(continuous.Length>0,"current catalog contains continuous idle animation metadata");
            Console.WriteLine($"Continuous idle definitions: {continuous.Length}.");
            var idleDefinition=continuous.First(id=>artwork.Archive(24).HasVisibleBitmap((artwork.Npcs.Graphic(id)-1)*40+2) && artwork.Archive(24).HasVisibleBitmap((artwork.Npcs.Graphic(id)-1)*40+4));
            var layers=Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray();var map=new WorldMap("Fixture",8,8,0,layers);var camera=new WorldCamera(3,4,180,180);
            var ordinary=new WorldNpc(0,bear,3,4,0);var sleeping=ordinary with {StatusMode=4,StatusStartedMilliseconds=Environment.TickCount64};
            var standing=WorldRenderer.Render(map,root,camera:camera,artwork:artwork,npcs:[ordinary]);
            var image=WorldRenderer.Render(map,root,camera:camera,artwork:artwork,npcs:[sleeping]);
            Check(!standing.Rgba.SequenceEqual(image.Rgba),"verified sleeping state changes original body and marker");
            Check(WorldRenderer.Render(map,root,camera:camera,artwork:artwork,npcs:[ordinary with {StatusMode=3}]).Rgba.SequenceEqual(standing.Rgba),"other opaque modes do not become quest markers or sleeping");
            state=new(42);state.Apply(Appearance(40,bear));state.Apply(Appearance(0,bear));
            var cleared=state.Npcs.Single() with {X=3,Y=4,AnimationStartedMilliseconds=ordinary.AnimationStartedMilliseconds};
            Check(WorldRenderer.Render(map,root,camera:camera,artwork:artwork,npcs:[cleared]).Rgba.SequenceEqual(standing.Rgba),"authoritative cleared status restores the ordinary body without a lingering marker");
            foreach(var direction in new[]{0,2})
            {
                var idleNpc=new WorldNpc(1,idleDefinition,3,4,direction){AnimationStartedMilliseconds=Environment.TickCount64};
                var baseIdle=WorldRenderer.Render(map,root,camera:camera,artwork:artwork,npcs:[idleNpc]);
                var alternateIdle=WorldRenderer.Render(map,root,camera:camera,artwork:artwork,npcs:[idleNpc with {AnimationStartedMilliseconds=Environment.TickCount64-250}]);
                Check(!baseIdle.Rgba.SequenceEqual(alternateIdle.Rgba),"original continuous idle front/rear frames visibly differ");
                if(previews is not null){File.WriteAllBytes(Path.Combine(previews,$"idle-{direction}-base.png"),WorldRenderer.Png(baseIdle));File.WriteAllBytes(Path.Combine(previews,$"idle-{direction}-alternate.png"),WorldRenderer.Png(alternateIdle));}
            }
            artwork.DesktopEnvironmentEffects=true;
            var alerted=ordinary with {Alert=new(1,105)};
            Raster Alert(WorldNpc npc,long time)=>WorldRenderer.Render(map,root,camera:camera,artwork:artwork,npcs:[npc],presentationMilliseconds:time);
            var alertBase=Alert(ordinary,200);
            var alertImage=Alert(alerted,200);
            var cropPixels=0;
            var placement=artwork.NpcPlacements.Offset(graphic,ordinary.Direction,false);
            for(var y=0;y<24;y++)for(var x=0;x<24;x++)
            {
                var source=sheet.Rgba.AsSpan(((15+y)*sheet.Width+126+x)*4,4);
                var target=((26+y+placement.Y)*camera.Width+78+x+placement.X)*4;
                if(source[3]!=0)cropPixels++;
                Check(alertImage.Rgba.AsSpan(target,4).SequenceEqual(source[3]!=0?source:alertBase.Rgba.AsSpan(target,4)),
                    "NPC alert uses original atlas cell and foot-relative anchor");
            }
            Check(cropPixels>0 && Alert(alerted,700).Rgba.SequenceEqual(Alert(ordinary,700).Rgba),"alert disappears at the original deadline");
            var empty=WorldRenderer.Render(map,root,camera:camera,artwork:artwork);
            var expired=sleeping with {DiedMilliseconds=Environment.TickCount64-1000};
            Check(WorldRenderer.Render(map,root,camera:camera,artwork:artwork,npcs:[expired]).Rgba.SequenceEqual(empty.Rgba),"expired death cannot retain a sleeping body or status indicator");
            if(previews is not null)File.WriteAllBytes(Path.Combine(previews,"sleeping-npc.png"),WorldRenderer.Png(image));
        }
        Check(state.Inventory is null && state.Experience is null && state.QuestJournal is null,"status has no gameplay or eligibility outcome");
        return checks;
    }
}
