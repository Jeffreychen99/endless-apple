using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class ExtendedPresentationTests
{
    public static int Run(string? root)
    {
        var checks=0;void Check(bool value,string why){if(!value)throw new Exception("Extended presentation: "+why);checks++;}
        var actor=new WorldActor(42,"Offline",5,5,0,0,0,1,0,100,100,[]){Emote=new(1,1000)};
        var enemy=new WorldNpc(1,1,10,5,0);
        foreach(int subtype in new[]{1,2,3})
        {
            Check(NpcInteraction.MouseAttackFacing(actor,enemy,subtype)==3,"ranged click at five tiles");
            Check(NpcInteraction.MouseAttackFacing(actor,enemy with {X=0},subtype)==1,"ranged click west");
            Check(NpcInteraction.MouseAttackFacing(actor,enemy with {X=5,Y=10},subtype)==0,"ranged click south");
            Check(NpcInteraction.MouseAttackFacing(actor,enemy with {X=5,Y=0},subtype)==2,"ranged click north");
            Check(NpcInteraction.MouseAttackFacing(actor,enemy with {X=11},subtype) is null && NpcInteraction.MouseAttackFacing(actor,enemy with {Y=6},subtype) is null,"sixth tile and diagonal rejected");
        }
        Check(NpcInteraction.MouseAttackFacing(actor,enemy,0) is null && NpcInteraction.MouseAttackFacing(actor,enemy with {X=6},0)==3,"ordinary weapon reach");
        Check(NpcInteraction.MouseAttackFacing(actor,enemy with {DiedMilliseconds=100},1) is null,"dead target");
        foreach(var gender in new[]{0,1})foreach(var skin in Enumerable.Range(0,16))foreach(var direction in Enumerable.Range(0,4))
        {
            var a=actor with {Gender=gender,Skin=skin,Direction=direction};var body=CharacterAppearance.Standing(a).Single(l=>l.Archive==11);
            var face=CharacterEmoteFace.Layer(a,body,1150,false);
            Check(direction is 1 or 2?face is null:face is {Width:13,Height:14,Graphic:9} && face.SourceY==(gender*16+skin)*14,"face rows and allowed directions");
        }
        Check(CharacterEmoteFace.Layer(actor with {Hp=0},new(11,1,0,0,false),1150,false) is null,"dead players do not emote");
        var castClock=new DesktopCastClock();
        var casting=actor with {CastStartedMilliseconds=105L};
        Check(castClock.Visible(casting,120,false) && castClock.Visible(casting,214,true),"culling cannot start the desktop cast clock");
        Check(castClock.Visible(casting,699,true) && !castClock.Visible(casting,700,true),"five actor ticks counted from first composition");
        var castMap=new WorldMap("Cast fixture",8,8,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray());
        var stableCastClock=new DesktopCastClock();
        stableCastClock.BeginFrame(castMap,[casting]);stableCastClock.Visible(casting,214,true);
        stableCastClock.BeginFrame(castMap with {LightPhase=2,AmbientVariant=3},[casting]);
        Check(!stableCastClock.Visible(casting,700,true),"environment updates cannot restart a composed cast");
        stableCastClock.BeginFrame(castMap with {Layers=(IReadOnlyList<MapTile>[])castMap.Layers.Clone()},[casting]);
        Check(stableCastClock.Visible(casting,700,true),"new map definitions reset the cast clock");
        var prediction=new PresentedActors();
        var predictedClock=new DesktopCastClock();
        prediction.Set([casting],casting.Id,(6,5));
        predictedClock.BeginFrame(castMap,prediction);
        Check(predictedClock.Visible(casting,214,true) && predictedClock.Animating(250),
            "a composed cast wakes desktop animation");
        prediction.Set([actor],actor.Id,(7,5));
        predictedClock.BeginFrame(castMap,prediction);
        Check(!predictedClock.Animating(250),"a reused prediction wrapper still invalidates a canceled cast");
        prediction.Set([casting],casting.Id,(8,5));
        predictedClock.BeginFrame(castMap,prediction);
        Check(predictedClock.Visible(casting,700,true),"a returning cast identity cannot inherit stale presentation timing");
        Check(CharacterLifePresentation.SkullFrame(105,199)==1 && CharacterLifePresentation.SkullFrame(105,200)==4 &&
            CharacterLifePresentation.SkullFrame(105,400)==2 && CharacterLifePresentation.SkullFrame(105,500)==1,"skull bobs on the shared actor tick");
        Check(CharacterLifePresentation.RecoveryTicks(105,199)==8 && CharacterLifePresentation.RecoveryTicks(105,200)==7 &&
            CharacterLifePresentation.RecoveryTicks(105,899)==1 && CharacterLifePresentation.RecoveryTicks(105,900)==0,
            "recovery marker runs for eight shared actor ticks");
        Check(CharacterLifePresentation.DesktopOpacity(0)==140 && CharacterLifePresentation.DesktopOpacity(1)==143 &&
            CharacterLifePresentation.DesktopOpacity(20)==200 && CharacterLifePresentation.DesktopOpacity(39)==143,"Windows downed pulse repeats every forty viewport frames");
        Check(CharacterLifePresentation.Opacity(actor,1200)==255,"alive body retains opacity");
        var dead=actor with {Hp=0,DeathStartedMilliseconds=1000};
        Check(CharacterLifePresentation.Opacity(dead,1000)==255 && CharacterLifePresentation.Opacity(dead,1500)==128,"bounded mobile death fade");
        Check(CharacterLifePresentation.Opacity(dead with {Skin=7},1500)==255,"server ghost art is not faded away");
        Check(WorldWeaponAudio.ForGraphic(0)==1 && WorldWeaponAudio.ForGraphic(42)==7 && WorldWeaponAudio.ForGraphic(49)==4
            && WorldWeaponAudio.ForGraphic(125)==16 && WorldWeaponAudio.ForGraphic(200)==2,"current weapon control sound map");
        var layers=Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray();
        var map=new WorldMap("Offline",12,12,0,layers);var trace=new WorldRangedTrace(5,5,3,3,2,1000);
        Check(trace.Active(1000) && trace.Active(1199) && !trace.Active(999) && !trace.Active(1200),"beam expires after two original ticks");
        Check(RangedTracePresentation.Tiles(map,trace).SequenceEqual(new[]{(6,5),(7,5),(8,5),(9,5)}),"current ray range includes first segment");
        var wall=map with {TileTypes=new Dictionary<(int,int),int>{{(7,5),1}}};
        Check(RangedTracePresentation.Tiles(wall,trace).SequenceEqual(new[]{(6,5),(7,5)}),"ray includes obstruction and stops there");
        foreach(var direction in Enumerable.Range(0,4))
        {
            var points=RangedTracePresentation.Tiles(map,trace with {Direction=direction}).ToArray();
            Check(points.Length==4 && points.All(p=>direction switch{0=>p.X==5&&p.Y>5,1=>p.X<5&&p.Y==5,2=>p.X==5&&p.Y<5,_=>p.X>5&&p.Y==5}),"cardinal ray alignment");
        }
        byte[] packet=[17,102,..EoWire.Number(3,1),..EoWire.Number(5,1),..EoWire.Number(5,1),..EoWire.Number(3,1),..EoWire.Number(2,1)];
        Check(WorldRangedTrace.Parse(packet,1000)==trace,"current server ray payload");
        foreach(var bad in new[]{packet[..^1],[..packet,255],new byte[]{17,102,5,1,1,1,1}})
        {try{WorldRangedTrace.Parse(bad,1000);throw new Exception("Bad beam accepted");}catch(InvalidDataException){checks++;}}
        byte[] Appearance(int id,int hp=100,int x=0,int y=0,int beamAndLifeFlags=34)
        {
            var body=Enumerable.Repeat((byte)1,52).ToArray();EoWire.Number(id,2).CopyTo(body,0);body[2]=EoWire.Number(x,1)[0];body[3]=EoWire.Number(y,1)[0];EoWire.Number(hp,3).CopyTo(body,18);EoWire.Number(100,3).CopyTo(body,21);
            body[11]=EoWire.Number(beamAndLifeFlags,1)[0];
            return [13,224,..System.Text.Encoding.ASCII.GetBytes("Offline"+id),255,..body,255];
        }
        var attackClock=new ManualTimeProvider();
        var state=new RechargedWorldState(42,timeProvider:attackClock)
        {
            WeaponSound=_=>7,
            RangedAttack=actor=>actor.Id==43?new(actor.X,actor.Y,actor.Direction,4,actor.BeamStyle,0):null
        };
        state.Apply(Appearance(42));state.Apply(Appearance(43,x:3,y:2));
        Check(state.Player?.BeamStyle==2,"appearance beam style is the lower nibble, independent of the upper flags");
        var attackAt=state.NowMilliseconds;
        state.Apply([21,102,..EoWire.Number(43,2),..EoWire.Number(0,1),..EoWire.Number(0,1)]);
        var remoteRay=state.RangedTraces.Single();
        Check(remoteRay is {X:3,Y:2,Direction:0,Range:4,Style:2} &&
            !remoteRay.Active(attackAt+99) && remoteRay.Active(attackAt+100),"remote attack beam starts on the next actor tick");
        state.Apply([17,102,..N(0,1),..N(3,1),..N(2,1),..N(4,1),..N(2,1)]);
        Check(state.RangedTraces.Count==1,"identical server beam does not duplicate the remote attack visual");
        attackClock.AdvanceTo(300);
        Check(state.RangedTraces.Count==0,"remote attack visual expires with the ordinary beam lifetime");
        var attackSounds=state.TakeControlSoundCues();
        Check(attackSounds.Length==1 && attackSounds[0].Id==7 && Math.Abs(attackSounds[0].Gain-0.31622776f)<0.000001f && state.TakeControlSounds().Length==0,"remote attack sounds retain desktop distance attenuation and drain once");
        state.NpcWalkSound=id=>id==2?3:null;
        byte[] N(int value,int width)=>EoWire.Number(value,width);
        state.Apply([13,220,..N(7,2),..N(2,2),..N(3,1),..N(2,1),1,255]);
        Check(state.TakeNpcStepSoundCues().Length==0,"snapshot NPC appearance has no footsteps");
        byte[] step=[21,220,..N(7,2),..N(4,1),..N(2,1),1];state.Apply(step);
        var steps=state.TakeNpcStepSoundCues();
        Check(steps.Length==1 && steps[0].Id==3 && Math.Abs(steps[0].Gain-0.25118864f)<0.000001f,"NPC footstep carries confirmed position and distance gain");
        state.Apply(step);Check(state.TakeNpcStepSoundCues().Length==0,"duplicate movement does not replay footsteps");
        Check(WorldSceneSound.RelativePath(3,WorldSoundBank.Walk)=="sfx/walk/sfx003.wav","NPC step sound uses the verified walk bank");
        state.NpcAttackSoundId=_=>2;
        state.Apply([WorldNpcAttackMotion.DomainAction,220,..N(7,2),1]);
        var npcAttack=state.TakeNpcAttackSoundCues();
        Check(npcAttack.Length==1 && npcAttack[0].Id==2 && npcAttack[0].Bank==WorldSoundBank.Attack,"NPC attack pose queues its separate original attack bank");
        state.NpcAttackSoundId=_=>0;state.Apply([WorldNpcAttackMotion.DomainAction,220,..N(7,2),1]);npcAttack=state.TakeNpcAttackSoundCues();
        Check(npcAttack.Length==1 && npcAttack[0].Id==10 && npcAttack[0].Bank==WorldSoundBank.Client,"zero NPC attack metadata uses the verified client10 fallback");
        var deathClock=new ManualTimeProvider();
        RechargedWorldState DeathWorld()
        {
            var w=new RechargedWorldState(42,timeProvider:deathClock){NpcDeathSoundId=_=>3};w.Apply(Appearance(42));
            w.Apply([13,220,..N(7,2),..N(2,2),..N(3,1),..N(2,1),1,255]);return w;
        }
        byte[] kill=[46,220,..N(42,2),..N(7,2),1,..N(10,4),1,2];
        var deathWorld=DeathWorld();deathWorld.Apply(kill);Check(deathWorld.TakeNpcDeathSoundCues().Length==0,"NPC death sound waits for the fade milestone");
        deathClock.AdvanceTo(299);Check(deathWorld.TakeNpcDeathSoundCues().Length==0,"death sound does not start before300ms");
        deathClock.AdvanceTo(300);var deathSounds=deathWorld.TakeNpcDeathSoundCues();
        Check(deathSounds.Length==1 && deathSounds[0].Id==3 && Math.Abs(deathSounds[0].Gain-0.31622776f)<0.000001f,"death sound starts once at the original fade milestone with distance gain");
        deathWorld.Apply(kill);Check(deathWorld.TakeNpcDeathSoundCues().Length==0,"duplicate death cannot replay a corpse sound");
        deathWorld=DeathWorld();deathWorld.Apply(kill);deathWorld.Apply([3,216,1]);deathClock.AdvanceTo(600);
        Check(deathWorld.TakeNpcDeathSoundCues().Length==0,"map transition clears scheduled death sounds");
        deathWorld=DeathWorld();deathWorld.Apply(kill);deathClock.AdvanceTo(1400);
        Check(deathWorld.TakeNpcDeathSoundCues().Length==0,"suspension cannot replay an expired death sound");
        var macDeath=DeathWorld();macDeath.DesktopActorTiming=true;macDeath.Apply(kill);
        var macDeathNpc=macDeath.Npcs.Single();
        var started=macDeathNpc.DiedMilliseconds!.Value;
        var soundAt=deathClock.GetTimestamp()+macDeathNpc.DeathSoundDeadline(started)-started;
        deathClock.AdvanceTo(soundAt-1);
        Check(macDeath.TakeNpcDeathSoundCues().Length==0,"Mac cue waits for the seventh actor tick");
        deathClock.AdvanceTo(soundAt);
        Check(macDeath.TakeNpcDeathSoundCues() is [{Id:3,Frequency:0 or (>=22100 and <=26900)}],
            "Mac death cue plays once with the Windows pitch range");
        Check(WorldSceneSound.RelativePath(3,WorldSoundBank.Died)=="sfx/died/sfx003.wav","death cue uses its separate original bank");
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        var emote=RechargedSession.Transform(session.Emote(7).AsSpan(2),9,false);
        Check(emote[0]==45 && emote[1]==29 && emote[^1]==8,"emote uses current action and family, one encoded kind");
        state.Apply([241,232,..EoWire.Number(0,3)]);
        Check(state.Player?.Dead==true,"absolute zero HP starts death presentation");
        // Direct appearance remains a complete authoritative replacement after respawn.
        state.Apply(Appearance(42,0));Check(state.Player is {Dead:true,DeathStartedMilliseconds:not null,Emote:null,AttackStartedMilliseconds:null},"death clears transient actions");
        state.Apply(Appearance(42));Check(state.Player is {Dead:false,DeathStartedMilliseconds:null},"respawn does not inherit the death clock");
        var lifeSnapshot=new RechargedWorldState(42,timeProvider:attackClock);
        lifeSnapshot.Apply(Appearance(42,beamAndLifeFlags:18));
        lifeSnapshot.Apply(Appearance(43,beamAndLifeFlags:18));
        Check(lifeSnapshot.Actors.Count(a=>a is {Downed:true,BeamStyle:2,DeathStartedMilliseconds:not null})==2,
            "appearance sets the downed marker independently of beam style and positive HP");
        Check(lifeSnapshot.TakeControlSoundCues().Length==0,"appearance alone does not replay the defeat sound");
        lifeSnapshot.Apply(Appearance(42));lifeSnapshot.Apply(Appearance(43));
        Check(lifeSnapshot.Actors.All(a=>a is {Downed:false,DeathStartedMilliseconds:null}),
            "clearing the appearance flag also clears the marker");
        byte[] life=[16,57,2,..N(42,2)];RechargedIdentifiers0459.NormalizeIncoming(life);
        Check(life[0]==21 && life[1]==150,"official 0.4.59 death reaches the world life handler");
        byte[] oldLife=[18,56];RechargedIdentifiers.NormalizeIncoming(oldLife);
        Check(oldLife[0]==21 && oldLife[1]==150,"0.4.58 death maps through the same semantic handler");state.TakeControlSoundCues();state.Apply(life);
        Check(state.Player is {Dead:true,HealthPercent:0} && state.TakeControlSoundCues() is [{Id:62,Bank:WorldSoundBank.Client}],"explicit current death notice and original client sound");
        state.Apply(life);Check(state.TakeControlSoundCues().Length==0,"duplicate death notice does not replay audio");
        byte[] recovery=[23,57,..N(42,2),..N(70,4)];RechargedIdentifiers0459.NormalizeIncoming(recovery);
        Check(recovery[0]==31 && recovery[1]==150,"official recovery reaches the world life handler");
        state.Apply(recovery);
        Check(state.Player is {Dead:false,Hp:70,DeathStartedMilliseconds:null,RecoveryStartedMilliseconds:not null} && state.TakeControlSoundCues() is [{Id:7,Bank:WorldSoundBank.Effect}],"current recovery supplies absolute HP and effect-bank cue");
        state.Apply([21,150,2,..N(42,2),255]);Check(state.Player is {Dead:false,Hp:70} && state.TakeControlSoundCues().Length==0,"malformed life notice leaves confirmed state intact");
        state.Apply([26,216,2,3]);Check(state.WorldLightPhase==2,"current environment phase accepted");
        state.Apply([26,216,2,5]);Check(state.WorldLightPhase==2,"invalid light phase preserves the confirmed phase");
        state.Apply(packet);Check(state.RangedTraces.Count==1,"server visual reaches the state snapshot");
        state.Apply(packet);Check(state.RangedTraces.Count==1,"echoed beam does not double its opacity");
        var snapshots=new WorldSceneSnapshots();
        var expectedSnapshot=snapshots.Capture(state,map);
        for(var i=0;i<500;i++)snapshots.Capture(state,map);
        var start=System.Diagnostics.Stopwatch.GetTimestamp();
        var allocated=GC.GetAllocatedBytesForCurrentThread();
        WorldSceneSnapshot? last=null;
        for(var i=0;i<100_000;i++)last=snapshots.Capture(state,map);
        var beamBytes=GC.GetAllocatedBytesForCurrentThread()-allocated;
        Console.WriteLine($"Beam snapshot benchmark: 100000 captures, {beamBytes} bytes, {System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds:F2} ms.");
        Check(ReferenceEquals(expectedSnapshot,last),"unchanged beam snapshots preserve frame identity");
        for(var x=20;x<51;x++)state.Apply([17,102,..N(0,1),..N(x,1),..N(2,1),..N(4,1),..N(2,1)]);
        var fullTraceSnapshot=state.RangedTraces;
        state.Apply(packet);
        Check(fullTraceSnapshot.Count==32 && ReferenceEquals(fullTraceSnapshot,state.RangedTraces),"an echo at capacity does not evict an existing beam");
        state.Apply([3,216,1]);Check(state.RangedTraces.Count==0 && fullTraceSnapshot.Count==32,"map transition clears the current rays while retained frame snapshots stay immutable");
        // A running-status track with a real volume change and reset-controller.
        byte[] midi=[.."MThd"u8,0,0,0,6,0,0,0,1,0,96,.."MTrk"u8,0,0,0,16,0,0xb0,7,100,0,7,80,0,0xb0,121,0,0,255,47,0];
        // Track above contains15 bytes; use the actual declared byte count.
        midi[21]=(byte)(midi.Length-22);
        var scaled=MidiVolume.Apply(midi,.5f);Check(scaled.AsSpan().IndexOf(new byte[]{0,0xb0,7,50})>=0 && scaled.AsSpan().IndexOf(new byte[]{0,0xb0,7,40})>=0,"MIDI volume and running status scaling");
        Check(MidiVolume.Apply(scaled,1).Length>=scaled.Length,"scaled MIDI remains structurally valid");
        if(root is not null)
        {
            var aeven=WorldMap.Load(File.ReadAllBytes(Path.Combine(root,"data/maps/00015.emf")));
            Check(aeven.MusicId==8 && aeven.MusicControl==0,"current EMF music offsets");
            foreach(var path in Directory.EnumerateFiles(Path.Combine(root,"mfx/client"),"*.mid"))
            {var bytes=File.ReadAllBytes(path);Check(MidiVolume.Apply(bytes,.25f).Length>=bytes.Length,"shipped MIDI parses without losing events");}
            var art=new WorldArtwork(root);Check(art.Archive(3).OptionalBitmap(13) is {Width:221,Height:460},"current beam atlas");
            art.DesktopLifeEffects=true;
            var markerActor=actor with {Emote=null,RecoveryStartedMilliseconds=105};
            var markerCamera=new WorldCamera(actor.X,actor.Y,240,240);
            Raster Marker(WorldActor target,long now)=>WorldRenderer.Render(map,root,[target],markerCamera,art,presentationMilliseconds:now);
            var markerFrame=Marker(markerActor,105);
            var markerBaseline=Marker(markerActor with {RecoveryStartedMilliseconds=null},105);
            var markerAtlas=art.LifeMarkers!;
            int markerPixels=0;
            for(int y=0;y<24;y++)for(int x=0;x<24;x++)
            {
                int pixel=((34+y)*240+108+x)*4;
                int sample=((1+y)*markerAtlas.Width+164+x)*4;
                bool keyed=markerAtlas.Rgba[sample+3]==0;
                if(!keyed)markerPixels++;
                for(int c=0;c<3;c++)
                {
                    int source=markerAtlas.Rgba[sample+c],under=markerBaseline.Rgba[pixel+c];
                    Check(markerFrame.Rgba[pixel+c]==(keyed?under:under+((Math.Max(source,under)-under)*150>>8)),"original recovery crop and first fade phase");
                }
            }
            Check(markerPixels>0,"original recovery atlas cell is populated");
            Check(Marker(markerActor,900).Rgba.AsSpan().SequenceEqual(markerBaseline.Rgba),"expired recovery marker restores ordinary actor rendering");
            Check(art.Items.Find(46) is {Subtype:26},"the shipped empty bucket meets the original filler subtype rule");
            var arenaArt=new WorldArtwork(root){DesktopEnvironmentEffects=true};
            var arenaMap=new WorldMap("Arena fixture",48,48,0,layers);
            var arenaCamera=new WorldCamera(34,31,180,100);
            IReadOnlyList<WorldArenaBoundary> boundary=[new(34,31,11)];
            Raster Arena(IReadOnlyList<WorldArenaBoundary> markers,long time)=>
                WorldRenderer.Render(arenaMap,root,camera:arenaCamera,artwork:arenaArt,presentationMilliseconds:time,arenaBoundaries:markers);
            var clean=Arena([],0);var full=Arena(boundary,0);var faint=Arena(boundary,1900);
            var atlas=arenaArt.Archive(3).Bitmap(38);
            int colored=0;
            for(var y=0;y<full.Height;y++)for(var x=0;x<full.Width;x++)
            {
                int pixel=(y*full.Width+x)*4;int dx=x-58,dy=y-34;
                if(dx<0 || dx>=64 || dy<0 || dy>=32)
                {
                    Check(clean.Rgba.AsSpan(pixel,4).SequenceEqual(full.Rgba.AsSpan(pixel,4)),"arena sprite stays within its projected tile");
                    continue;
                }
                int sample=((34+dy)*atlas.Width+196+dx)*4;
                bool keyed=(atlas.Rgba[sample]|atlas.Rgba[sample+1]|atlas.Rgba[sample+2])==0;
                if(!keyed)colored++;
                for(var channel=0;channel<3;channel++)
                {
                    int source=atlas.Rgba[sample+channel],under=clean.Rgba[pixel+channel];
                    Check(full.Rgba[pixel+channel]==(keyed?under:((source-under)*140>>8)+under)
                        && faint.Rgba[pixel+channel]==(keyed?under:((source-under)*45>>8)+under),"original arena corner crop and two blend phases");
                }
            }
            Check(colored>0,"arena sheet contains an actual boundary");
            foreach(var id in Enumerable.Range(1,16))foreach(var variant in Enumerable.Range(1,4))
                Check(File.Exists(Path.Combine(root,WorldSceneSound.RelativePath(id,WorldSoundBank.Control,variant)!)),"current weapon WAV variants");
        }
        return checks;
    }
}
