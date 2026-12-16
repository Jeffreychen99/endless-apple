using Endless.Apple.Protocol;
using System.Threading.Channels;
using Endless.Apple.World;
using Endless.Apple.Playtest;
internal static class DashTests
{
    public static async Task<int> RunAsync(string? root,string? previews=null)
    {
        var checks=Run(root,previews);void Check(bool value,string why){if(!value)throw new Exception("Dash lifecycle: "+why);checks++;}
        byte[] N(int v,int n)=>EoWire.Number(v,n);
        foreach(var mode in new[]{"success","silent-npc","silent-switch","changed-path","canceled","refused","timeout"})
        {
            var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
            var clock=mode=="timeout"?new ManualTimeProvider():null;
            var clear=true;var world=new RechargedWorldState(42,canTalk:_=>true,timeProvider:clock){DashCanStep=(_,_,_,_)=>clear,SkillUseDefinition=_=>new(WorldSkillUseMode.Dash,0){DashDistance=2,CooldownMilliseconds=2000,TpCost=5}};
            using var peer=new Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(10));
            void Receive(byte[] body,int key){var ids=RechargedIdentifiers.Outgoing(body[0],body[1]);body[0]=ids.Action;body[1]=ids.Family;peer.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));}
            var a=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(a,0);N(8,1).CopyTo(a,2);N(36,1).CopyTo(a,3);N(2,1).CopyTo(a,10);N(100,3).CopyTo(a,18);N(100,3).CopyTo(a,21);N(100,3).CopyTo(a,24);N(100,3).CopyTo(a,27);
            Receive([13,224,.."Fixture"u8.ToArray(),255,..a,255],6);Receive([5,30,3,4,1,254,254,1,254,254,1,255],6);Receive([241,103,..N(6,2),..N(0,2)],20);
            var sent=0;var requested=false;var opened=false;var switched=false;var talkSent=false;var done=false;long started=0;long? visualStarted=null;
            peer.Written=data=>
            {
                var body=RechargedSession.Transform(data.AsSpan(2),9,false);
                var opening=RechargedIdentifiers.Outgoing(35,57);
                if(mode is "silent-npc" or "silent-switch" && body[0]==opening.Action && body[1]==opening.Family)talkSent=true;
                if(body[0]==20 && body[1]==31)
                {
                    sent++;Check(world.Player is {X:8,Y:36,Tp:100},"no predicted position or spending");
                    Check(world.PredictedDashPlayer is {X:8,Y:34,DashPresentation:not null},"visual Dash starts before any server reply");
                    visualStarted=world.PredictedDashPlayer!.DashPresentation!.StartedMilliseconds;
                    var map=new WorldMap("Fixture",50,50,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray());
                    Check(new WorldSceneSnapshots().Capture(world,map).Actors.Single(a=>a.Id==42).Y==34 && world.Player?.Y==36,"snapshot predicts only the rendered body, not authoritative coordinates");
                    Check(!world.RequestMove(0) && !world.RequestAttack() && !world.RequestSkills() && !world.RequestSkill(6),"pending dash serializes actions");
                    if(mode is "success" or "silent-npc" or "silent-switch")Receive([2,206,..N(8,1),..N(34,1),..N(0,1)],20);
                    if(mode=="refused")Receive([31,59,..N(6,1),..N(6,2)],20);

                }
                Check(!(body[0]==50 && body[1]==80),"Dash never uses self-cast");
                Check(!(body[0]==61 && body[1]==16),"Dash does not depend on unsupported refresh");
            };
            try
            {
                await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},w=>
                {
                    if(!w.Entered || w.Skills is null)return;
                    if(mode is "silent-npc" or "silent-switch" && !opened)
                    {
                        opened=true;world.Apply([13,220,..N(55,2),..N(2,2),..N(8,1),..N(37,1),..N(0,1),255]);
                        Check(w.RequestTalk(55),"silent NPC opening queued");return;
                    }
                    if(mode is "silent-npc" or "silent-switch" && !talkSent)return;
                    if(mode=="silent-switch" && !switched)
                    {
                        switched=true;talkSent=false;
                        world.Apply([13,220,..N(56,2),..N(3,2),..N(8,1),..N(37,1),..N(0,1),255]);
                        Check(w.RequestTalk(56),"another NPC can replace an unanswered initial request immediately");return;
                    }
                    if(!requested)
                    {
                        if(mode is "silent-npc" or "silent-switch")Check(w.CanUseSkill(6) && w.DialogueStatus is null,"silent initial conversation does not block Dash or show a loading banner");
                        requested=true;started=Environment.TickCount64;Check(w.RequestSkill(6),"owned Dash queued");
                        if(mode=="changed-path")clear=false;
                        if(mode=="canceled")w.CancelUnsentSkillUse();return;
                    }
                    if(mode=="timeout" && sent==1 && clock!.GetTimestamp()==0 && w.LastDashDiagnostic?.Outcome=="waiting")clock.AdvanceTo(8000);
                    if(mode is "success" or "silent-npc" or "silent-switch" && w.Player?.Y==34){Check(w.Player?.DashPresentation is {FromX:8,FromY:36,ToX:8,ToY:34},"matching Dash confirmation publishes explicit presentation origin");Check(w.Player!.DashPresentation!.StartedMilliseconds==visualStarted && w.PredictedDashPlayer is null,"confirmation preserves the dispatch clock without a second glide");Check(!w.DashPending && w.PendingSkillUse is null && w.DashOutcome==WorldActionOutcome.Confirmed && !w.CanUseSkill(6),"confirmed position releases action, cooldown remains");Check(w.SkillCooldownRemaining(6)>0 && w.SkillUnavailableReason(6)!.StartsWith("Cooldown"),"Dash reserved cooldown is visible independently of roster refresh");done=true;stop.Cancel();}
                    if(mode is "changed-path" or "canceled" && Environment.TickCount64-started>300){Check(sent==0,"stale/canceled Dash sends nothing");done=true;stop.Cancel();}
                    if(mode=="refused" && w.SkillUseStatus=="You are exhausted (no more tp)"){Check(sent==1 && w.PredictedDashPlayer is null && !w.DashPending && w.CanRequestMovement && w.DashOutcome==WorldActionOutcome.Rejected && w.Player?.Y==36,"explicit refusal releases movement without predicting Dash");done=true;stop.Cancel();}
                    if(mode=="timeout" && w.SkillUseStatus=="Dash unconfirmed. Reconnect before moving."){Check(sent==1 && w.PredictedDashPlayer is null && !w.CanRequestMovement && w.DashPending && w.DashOutcome==WorldActionOutcome.Uncertain && (w.RecoveryRequirement&WorldRecoveryRequirement.PositionRefresh)!=0,"timeout never retries or guesses position");done=true;stop.Cancel();}
                },stop.Token);
            }
            catch(OperationCanceledException)when(done){}
            Check(done,"bounded lifecycle completed");
        }
        return checks+await MovingDash();
    }
    private static async Task<int> MovingDash()
    {
        var checks=0;
        foreach(var mode in new[]{"held","held-stale-turn","held-fast","held-after-ack","held-late","canceled","corrected","expired"})
        {
            void Check(bool ok,string why){if(!ok)throw new Exception($"Moving Dash {mode}: {why}");checks++;}
            byte[] N(int v,int n)=>EoWire.Number(v,n);
            var clock=new ManualTimeProvider();clock.AdvanceTo(1000);
            var world=new RechargedWorldState(42,timeProvider:clock){PredictLocalMovement=true,DashCanStep=(_,_,_,_)=>true,
                SkillUseDefinition=_=>new(WorldSkillUseMode.Dash,0){DashDistance=2,CooldownMilliseconds=2000,TpCost=5}};
            var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
            using var peer=new Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(5));
            void Receive(byte[] body,int key){var ids=RechargedIdentifiers.Outgoing(body[0],body[1]);body[0]=ids.Action;body[1]=ids.Family;peer.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));}
            var a=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(a,0);N(8,1).CopyTo(a,2);N(36,1).CopyTo(a,3);N(2,1).CopyTo(a,10);N(100,3).CopyTo(a,18);N(100,3).CopyTo(a,21);N(100,3).CopyTo(a,24);N(100,3).CopyTo(a,27);
            Receive([13,224,.."Fixture"u8.ToArray(),255,..a,255],6);Receive([5,30,3,4,1,254,254,1,254,254,1,255],6);Receive([241,103,..N(6,2),..N(0,2)],20);
            var started=false;var done=false;var resumed=false;var walks=0;var dashes=0;
            peer.Written=data=>
            {
                var body=RechargedSession.Transform(data.AsSpan(2),9,false);var walk=RechargedIdentifiers.Outgoing(21,206);
                if((body[0],body[1])==(walk.Action,walk.Family))
                {
                    walks++;
                    if(walks==2){Check(dashes==1,"held walking resumes after confirmed Dash");done=true;stop.Cancel();return;}
                    Check(world.MovePending && world.CanUseSkill(6),"Dash input is available while a walking step is pending");
                    if(mode!="held-after-ack")Check(world.RequestSkill(6) && world.DashOutcome==WorldActionOutcome.Queued && !world.CanRequestMovement && world.PendingSkillUse is null,"one retained Dash pauses new steps until arrival");
                    if(mode=="canceled")world.CancelMovementIntent();
                    clock.AdvanceTo(mode=="expired"?1700:mode=="held-fast"?1001:1100);
                    Receive([2,206,..N(8,1),..N(mode=="corrected"?36:35,1),1],20);
                }
                if(body[0]==20 && body[1]==31)
                {
                    dashes++;Check(mode.StartsWith("held",StringComparison.Ordinal) && dashes==1 && world.Player is {X:8,Y:35},"Dash sends once from the confirmed post-walk origin");
                    Check(!world.CanRequestMovement,"ordinary walking cannot interrupt an in-flight Dash");
                    if(mode=="held-late")clock.AdvanceTo(1800);
                    Receive([2,206,..N(8,1),..N(33,1),1],20);
                }
            };
            try
            {
                await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},w=>
                {
                    if(w.Entered && w.Skills is not null && !started)
                    {
                        started=true;Check(w.RequestMove(2),"initial held step admitted");
                        if(mode=="held-stale-turn")Check(w.RequestManualFace(1),"fixture queues an older turn behind the step");
                    }
                    if(mode=="held-after-ack" && walks==1 && dashes==0 && w.Player?.Y==35 && clock.GetTimestamp()<1360)
                        Check(w.RequestSkill(6) && w.DashOutcome==WorldActionOutcome.Queued,"Dash after a fast reply still finishes the visible walking segment");
                    if(mode.StartsWith("held",StringComparison.Ordinal) && walks==1 && dashes==0 && !w.MovePending && clock.GetTimestamp()<1360)
                    {Check(clock.GetTimestamp()<1360,"fast acknowledgement waits for the visible walking endpoint");clock.AdvanceTo(1360);}
                    if(!mode.StartsWith("held",StringComparison.Ordinal) && started && walks==1 && !w.MovePending)clock.AdvanceTo(mode=="expired"?1900:1400);
                    if(w.Player?.Y==33 && !resumed){resumed=true;
                        if(mode!="held-late")
                        {
                            clock.AdvanceTo(1559);Check(!w.CanRequestMovement,"early confirmation cannot stretch the unfinished Dash into a slow ordinary step");
                            clock.AdvanceTo(1560);
                        }
                        Check(w.CanRequestMovement,"walking resumes at the glide endpoint or immediately after a late reply, with no new walking timer");
                        Check(w.RequestMove(2),"same held direction becomes eligible after Dash confirmation");}
                },stop.Token,(_,_)=>true,tick:w=>
                {
                    if(!mode.StartsWith("held",StringComparison.Ordinal) && started && walks==1 && !w.MovePending && w.CanRequestMovement)
                    {Check(dashes==0 && w.DashOutcome==WorldActionOutcome.Canceled,"canceled/corrected/expired input never sends Dash and clears typed pending state");done=true;stop.Cancel();}
                },canPredictMovement:(_,_)=>true);
            }
            catch(OperationCanceledException)when(done){}
            catch(OperationCanceledException){throw new Exception($"Moving Dash {mode}: walks={walks}, dashes={dashes}, pending={world.MovePending}, y={world.Player?.Y}, canMove={world.CanRequestMovement}, status={world.SkillUseStatus}");}
            Check(done && walks==(mode.StartsWith("held",StringComparison.Ordinal)?2:1),"bounded movement-to-Dash lifecycle");
        }
        return checks;
    }
    private sealed class Peer:Stream
    {
        private readonly Channel<byte> input=Channel.CreateUnbounded<byte>();public Action<byte[]>? Written;
        public void Receive(byte[] b){foreach(var value in b)input.Writer.TryWrite(value);}
        public override async ValueTask<int> ReadAsync(Memory<byte> b,CancellationToken ct=default){var value=await input.Reader.ReadAsync(ct);b.Span[0]=value;return 1;}
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> b,CancellationToken ct=default){Written?.Invoke(b.ToArray());return ValueTask.CompletedTask;}
        public override bool CanRead=>true;public override bool CanWrite=>true;public override bool CanSeek=>false;
        public override long Length=>throw new NotSupportedException();public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
        public override int Read(byte[] b,int o,int n)=>throw new NotSupportedException();public override void Write(byte[] b,int o,int n)=>throw new NotSupportedException();public override void Flush(){}
        public override long Seek(long o,SeekOrigin s)=>throw new NotSupportedException();public override void SetLength(long n)=>throw new NotSupportedException();
    }
    private static int RenderDash(string root,string? previews)
    {
        var checks=0;var map=WorldMapCache.LoadBundled(root,18);
        var art=new WorldArtwork(root);var worker=new WorldFrameRenderer(root,art);
        var actor=new WorldActor(42,"Fixture",24,6,3,0,0,1,0,100,100,new int[9]){DashPresentation=new(22,6,24,6,1000)};
        foreach(var age in new[]{0,50,100,150,200,500})
        {
            var input=new WorldFrameInput(map,1,0,320,480,1,[actor],[],[],new HashSet<(int,int)>(),null,[],[],[],42,false,null,null,null,true,0){PresentationMilliseconds=1000+age};
            var image=new Raster(320,480,new byte[320*480*4]);var picking=new WorldPicking();
            var output=worker.Render(input,image,picking,1+age/1000.0);
            var expectedX=22+2*Math.Min(1,age/200.0);
            if(Math.Abs(output.Camera.X-expectedX)>.0001 || output.Camera.Y!=6)throw new Exception("Dash camera and actor must share interpolation");checks++;
            if(!image.Rgba.Where((_,i)=>i%4==3).Any(a=>a>0))throw new Exception("Dash scene must draw original artwork");checks++;
        }
        var atlas=art.Archive(3).Bitmap(13);
        if(previews is not null){Directory.CreateDirectory(previews);File.WriteAllBytes(Path.Combine(previews,"official-dash-trail-atlas.png"),WorldRenderer.Png(atlas));}
        var blank=new WorldMap("Offline trail",40,40,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray());
        var camera=new WorldCamera(10,10,320,480);
        foreach(var direction in new[]{0,1,2,3})
        {
            var dx=direction==1?-1:direction==3?1:0;var dy=direction==2?-1:direction==0?1:0;
            var who=actor with {X=10+dx*3,Y=10+dy*3,Direction=direction,DashPresentation=new(10,10,10+dx*3,10+dy*3,1000)};
            var picking=new WorldPicking();var normalPicking=new WorldPicking();
            var normal=WorldRenderer.Render(blank,root,[who with {DashPresentation=null}],camera,art,picking:normalPicking,presentationMilliseconds:1100);
            var actual=WorldRenderer.Render(blank,root,[who],camera,art,picking:picking,presentationMilliseconds:1100);
            var part=direction<=1?2:0;var visible=0;
            var key=(atlas.Rgba[(atlas.Width-1)*4],atlas.Rgba[(atlas.Width-1)*4+1],atlas.Rgba[(atlas.Width-1)*4+2]);
            for(var y=0;y<74;y++)for(var x=0;x<32;x++)
            {
                var src=((155+75*direction+y)*atlas.Width+1+33*part+x)*4;
                var dest=((240-64+y)*320+160-16+x)*4;
                var transparent=atlas.Rgba[src+3]==0 || (atlas.Rgba[src],atlas.Rgba[src+1],atlas.Rgba[src+2])==key;
                for(var channel=0;channel<3;channel++)
                {
                    var expected=transparent?normal.Rgba[dest+channel]:(byte)(normal.Rgba[dest+channel]+((atlas.Rgba[src+channel]-normal.Rgba[dest+channel])*60>>8));
                    if(actual.Rgba[dest+channel]!=expected)throw new Exception("Dash trail pixel differs from original directional crop/strength at origin");checks++;
                }
                if(!transparent)visible++;
            }
            if(visible==0)throw new Exception("Dash trail crop is empty");checks++;
            for(var y=0;y<480;y+=3)for(var x=0;x<320;x+=3)
            {if(picking.ActorAt(x,y)!=normalPicking.ActorAt(x,y))throw new Exception("Decorative trail changed picking");checks++;}
            var expired=WorldRenderer.Render(blank,root,[who],camera,art,presentationMilliseconds:1200);
            if(!normal.Rgba.AsSpan().SequenceEqual(expired.Rgba))throw new Exception("Expired trail leaves stale pixels");checks++;
            var edgeCamera=new WorldCamera(10,10,128,160);
            foreach(var scale in new[]{.5,1.0,2.0})
            {
                art.SceneCullingEnabled=false;
                var complete=WorldRenderer.Render(blank,root,[who],edgeCamera,art,scale:scale,presentationMilliseconds:1100);
                art.SceneCullingEnabled=true;
                var culled=WorldRenderer.Render(blank,root,[who],edgeCamera,art,scale:scale,presentationMilliseconds:1100);
                if(!complete.Rgba.AsSpan().SequenceEqual(culled.Rgba))throw new Exception("Culling lost a visible Dash trail with its actor near/off screen");checks++;
            }
            if(previews is not null)File.WriteAllBytes(Path.Combine(previews,$"dash-trail-direction-{direction}.png"),WorldRenderer.Png(actual));
        }
        return checks;
    }
    public static int Run(string? root,string? previews=null)
    {
        var checks=0;void Check(bool value,string why){if(!value)throw new Exception("Dash: "+why);checks++;}
        byte[] N(int v,int n)=>EoWire.Number(v,n);
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        var body=RechargedSession.Transform(session.Dash(6,2,8,36,2).AsSpan(2),9,false);
        Check(body[0]==20 && body[1]==31 && body.AsSpan(3).SequenceEqual([..N(2,1),..N(8,1),..N(36,1),..N(6,2),..N(2,1)]),"official movement opcode, origin, skill and range; never self cast");
        foreach(var d in new[]{-1,4}){try{session.Dash(6,d,8,36,2);throw new Exception("invalid direction admitted");}catch(ArgumentOutOfRangeException){checks++;}}
        var def=new WorldSkillUse(WorldSkillUseMode.Dash,0){DashDistance=2,CooldownMilliseconds=2000,TpCost=5};
        Check(def.Valid && !(def with {DashDistance=0}).Valid,"bounded metadata");
        if(root is not null)
        {
            var skills=SkillCatalog.Load(root);
            Check(skills.Find(6)?.Use==def,"current Dash metadata");
            Check(skills.Find(7)?.Use is {Mode:WorldSkillUseMode.Dash,DashDistance:3,TpCost:10,StaminaCost:10},"Double Dash uses dedicated path too");
        }
        foreach(var direction in Enumerable.Range(0,4))foreach(var distance in new[]{1,2,3})
        {
            var dx=direction==1?-1:direction==3?1:0;var dy=direction==2?-1:direction==0?1:0;
            var actor=new WorldActor(42,"Fixture",8+dx*distance,36+dy*distance,direction,0,0,1,0,100,100,new int[9])
                {DashPresentation=new(8,36,8+dx*distance,36+dy*distance,1000)};
            var motion=new WorldMotion();motion.SetLocalIntent(42,false,0);
            motion.Update([(false,42,8,36)],0);
            foreach(var age in new[]{0,50,100,150,200,300})
            {
                var time=1+age/1000.0;
                motion.SetLocalIntent(42,false,time);
                motion.Update([(false,42,actor.X,actor.Y)],time);
                motion.PresentDashes([actor],time,1000+age);
                var pos=motion.Position(false,42,time);var progress=Math.Min(1,age/200.0);
                Check(Math.Abs(pos.X-(8+dx*distance*progress))<.0001 && Math.Abs(pos.Y-(36+dy*distance*progress))<.0001,"bounded monotonic Dash glide in every facing; release cannot compress it");
                if(age<200)Check(motion.WalkingFrame(false,42,time)is not null,"Dash uses original moving-character pose");
            }
            motion.SetLocalIntent(42,true,1.3);
            motion.Update([(false,42,actor.X+dx,actor.Y+dy)],1.3,predictedLocal:true);
            var next=motion.Position(false,42,1.3+WorldMovementTiming.WalkSeconds*.1);
            Check(Math.Abs(next.X-(actor.X+dx*.1))<.0001 && Math.Abs(next.Y-(actor.Y+dy*.1))<.0001,"successor walk leaves the Dash endpoint immediately at ordinary speed in every direction");
            motion.Update([(false,42,90,90)],3);motion.PresentDashes([actor with {X=90,Y=90}],3,1100);
            Check(motion.Position(false,42,3)==new ScenePosition(90,90),"ordinary correction snaps and cannot replay retained Dash");
            var late=new WorldMotion();late.Update([(false,42,actor.X,actor.Y)],9);late.PresentDashes([actor],9,9000);
            Check(late.Position(false,42,9)==new ScenePosition(actor.X,actor.Y),"background/late first frame never replays expired Dash");
        }
        foreach(var direction in new[]{0,1,2,3})foreach(var distance in new[]{1,2,3})
        {
            Check(DashTrailPresentation.Part(direction,0,distance)==(direction<=1?2:0),"official directional start crop");
            Check(DashTrailPresentation.Part(direction,distance,distance)==(direction<=1?0:2),"official directional end crop");
            for(var i=1;i<distance;i++)Check(DashTrailPresentation.Part(direction,i,distance)==1,"official middle crop");
            foreach(var part in new[]{0,1,2})
            {
                var layer=DashTrailPresentation.Layer(direction,part);
                Check(layer is {Archive:3,Graphic:13,Width:32,Height:74,Opacity:60,Left:-16,Top:-64} && layer.SourceX==1+33*part && layer.SourceY==155+75*direction,"exact official route sprite source and placement");
                Check(ReferenceEquals(layer,DashTrailPresentation.Layer(direction,part)),"trail crops are immutable reused commands");
            }
        }
        var sample=new WorldActor(42,"Fixture",3,1,3,0,0,1,0,100,100,[]){DashPresentation=new(1,1,3,1,1000)};
        Check(!DashTrailPresentation.HasReached(sample,0,new ScenePosition(1,1)),"trail is absent before the body begins moving");
        Check(DashTrailPresentation.HasReached(sample,0,new ScenePosition(1.5,1)) && !DashTrailPresentation.HasReached(sample,1,new ScenePosition(1.5,1)),"trail stays behind the interpolated body");
        Check(DashTrailPresentation.HasReached(sample,1,new ScenePosition(2.5,1)) && !DashTrailPresentation.HasReached(sample,2,new ScenePosition(2.5,1)),"endpoint cannot draw ahead of Dash travel");
        foreach(var time in new[]{999L,1200L,9000L})Check(!DashTrailPresentation.TryGet(sample,time,out _,out _),"future/expired trail never replays");
        foreach(var invalid in new[]{sample with {X=2},sample with {Hp=0},sample with {Sitting=true},sample with {DashPresentation=new(0,0,3,1,1000)}})
            Check(!DashTrailPresentation.TryGet(invalid,1100,out _,out _),"correction/death/posture/invalid segment suppresses trail");
        foreach(var type in Enumerable.Range(0,32))Check(ReferenceEquals(EquipmentRules.Slots(type),EquipmentRules.Slots(type)),"equipment slots do not allocate on repeated eligibility checks");
        try{((IList<EquipmentSlot>)EquipmentRules.Slots(19))[0]=EquipmentSlot.Weapon;throw new Exception("Mutable shared equipment slots");}catch(NotSupportedException){checks++;}
        if(root is not null)checks+=RenderDash(root,previews);
        var w=new RechargedWorldState(42){SkillUseDefinition=_=>def,DashCanStep=(_,_,_,_)=>true};
        var a=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(a,0);N(8,1).CopyTo(a,2);N(36,1).CopyTo(a,3);N(2,1).CopyTo(a,10);N(100,3).CopyTo(a,18);N(100,3).CopyTo(a,21);
        w.Apply([13,224,.."Fixture"u8.ToArray(),255,..a,255]);
        Check(w.DashClearDistance(6)==2,"two clear tiles");
        w.DashCanStep=(_,_,x,y)=>y!=34;
        Check(w.DashClearDistance(6)==1,"wall truncates distance");
        w.DashCanStep=(_,_,_,_)=>false;
        Check(w.DashClearDistance(6)==0,"blocked first tile prevents dash");
        Check(PlaytestRoute.CanDash(0,0,3,2,4,0,(_,_,_,_)=>true,(_,_)=>3),"straight route");
        Check(!PlaytestRoute.CanDash(0,0,3,2,1,0,(_,_,_,_)=>true,(_,_)=>3),"no overshoot");
        Check(!PlaytestRoute.CanDash(0,0,3,2,4,0,(_,_,_,_)=>true,(x,_)=>x==1?0:3),"do not skip a turn");
        Check(!PlaytestRoute.CanDash(0,0,3,2,4,0,(_,_,x,_)=>x!=2,(_,_)=>3),"blocked second tile");
        return checks;
    }
}
