using Endless.Apple.Protocol;
using Endless.Apple.World;
using System.Threading.Channels;

internal static class PreparedSelfSkillTests
{
    private static byte[] N(int value,int width)=>EoWire.Number(value,width);
    private static byte[] Roster(int cooldown=0)=>[241,103,..N(18,2),..N(cooldown,2)];
    private static byte[] Actor(int hp=100,int x=0,bool sitting=false)
    {var row=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(row,0);N(x,1).CopyTo(row,2);N(sitting?8:0,1).CopyTo(row,10);N(hp,3).CopyTo(row,18);N(100,3).CopyTo(row,21);return [13,224,.."Preview"u8.ToArray(),255,..row,255];}
    public static async Task<int> RunAsync(string? root)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception("Prepared self skill: "+why);checks++;}
        foreach(var category in Enumerable.Range(0,253))foreach(var preparation in new[]{0,1,20,32767,32768,64008})
        {
            var data=new SkillAppearance("Fixture","","",1){Category=category,Preparation=preparation};
            Check(data.SelfUsePreparationMilliseconds==(category==9 && preparation<=32767?(int?)(preparation*100):null),"only nonnegative signed current self preparation is enabled");
        }
        if(root is not null)
        {
            var catalog=SkillCatalog.Load(root);
            Check(catalog.Find(18) is {Name:"Mount",Category:9,Preparation:20,SelfUsePreparationMilliseconds:2000},"original Mount prepares for two seconds");
            Check(catalog.Find(14) is {Category:9,Preparation:300,SelfUsePreparationMilliseconds:30000},"original cooking preparation uses 100ms units");
            Check(catalog.Find(224)?.SelfUsePreparationMilliseconds is null,"targeted Boulders does not enter self route");
        }
        foreach(var delay in new[]{-1,3276701})
        {
            var world=new RechargedWorldState(42){SkillUseDefinition=_=>new(WorldSkillUseMode.Self,delay)};world.Apply(Actor());world.Apply(Roster());
            Check(!world.RequestSkill(18),"invalid metadata delay cannot queue a cast");
        }
        foreach(var mode in new[]{"success","cancel","movement-cancel","roster","metadata","damage","position","sitting","death","scene","another-action","failed-write"})
        {
            using var scenario=ScenarioTiming.Measure("PreparedSelfSkillTests/"+mode,(mode!="success")?"virtual":"real");
            var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
            var delay=300;var clock=mode=="success"?null:new ManualTimeProvider();
            var world=new RechargedWorldState(42,timeProvider:clock){SkillUseDefinition=id=>id==18?new(WorldSkillUseMode.Self,delay):null};
            using var peer=new Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(4));
            void Receive(byte[] body,int key){var ids=RechargedIdentifiers.Outgoing(body[0],body[1]);body[0]=ids.Action;body[1]=ids.Family;peer.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));}
            Receive(Actor(),6);Receive([5,30,3,4,1,254,254,1,254,254,1,255],6);Receive(Roster(),20);
            var requested=false;var preparing=false;var intervened=false;var done=false;var writes=0;var refreshes=0;var began=0L;var prepared=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            peer.Written=data=>
            {
                var body=RechargedSession.Transform(data.AsSpan(2),9,false);
                if(body[0]==50 && body[1]==80)
                {
                    writes++;Check(preparing && world.NowMilliseconds-began>=delay,"no early cast before local preparation duration");
                    Check(body.Length==5 && EoWire.Number(body.AsSpan(3,2))==18,"prepared completion sends same exact skill short once");
                    Check(world.Player!.Hp==100 && world.Inventory is null,"preparation predicts no costs, rewards or healing");
                    if(mode=="failed-write")throw new IOException("Synthetic interrupted cast");
                }
                if(body[0]==61 && body[1]==16){refreshes++;Receive(Roster(12),20);}
            };
            try
            {
                var running=world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},w=>
                {
                    if(!requested && w.Entered && w.Skills is not null)
                    {requested=true;began=w.NowMilliseconds;Check(w.RequestSkill(18) && !w.RequestSkill(18),"one deliberate prepared selection");return;}
                    if(w.PreparingSkill==18 && !preparing)
                    {
                        preparing=true;prepared.TrySetResult();Check(w.Player!.CastStartedMilliseconds is null,"preparation does not start the dispatched casting pose");
                        Check(writes==0 && refreshes==0 && !w.SkillsPending,"preparing is local without a network request");
                        Check(!w.RequestSkills() && !w.CanUseSkill(18),"refresh and duplicate use cannot disturb pending preparation");
                        return;
                    }
                    if(writes>0 && w.PendingSkillUse is null && !w.SkillsPending)
                    {Check(writes==1 && refreshes==1 && w.Skills!.Entries.Single().CooldownSeconds==12,"fresh authoritative cooldown ends prepared request without replay");done=true;stop.Cancel();}
                },stop.Token,tick:w=>
                {
                    if(!preparing || done)return;
                    if(mode is not ("success" or "failed-write") && !intervened)
                    {
                        intervened=true;
                        switch(mode)
                        {
                            case "cancel":w.CancelUnsentSkillUse();break;
                            case "movement-cancel":w.CancelMovementIntent();break;
                            case "roster":w.Apply(Roster());break;
                            case "metadata":delay=400;break;
                            case "damage":w.Apply(Actor(90));break;
                            case "position":w.Apply(Actor(x:1));break;
                            case "sitting":w.Apply(Actor(sitting:true));break;
                            case "death":w.Apply(Actor(0));break;
                            case "scene":w.Apply([3,216,1]);break;
                            case "another-action":Check(w.RequestAttack(),"another user action queues during local preparation");break;
                        }
                    }
                    if(intervened && world.NowMilliseconds-began>600)
                    {Check(writes==0 && refreshes==0 && w.PendingSkillUse is null && w.PreparingSkill is null,"changed or canceled preparation never sends a delayed cast: "+mode);done=true;stop.Cancel();}
                });
                if(clock is not null)
                {
                    await prepared.Task.WaitAsync(stop.Token);
                    clock.AdvanceTo(100);await clock.WaitForTimerDueAsync(200,stop.Token);
                    clock.AdvanceTo(200);await clock.WaitForTimerDueAsync(300,stop.Token);
                    clock.AdvanceTo(299);Check(writes==0,"no cast just before the preparation boundary");
                    clock.AdvanceTo(300);
                    if(mode!="failed-write")
                    {
                        await clock.WaitForTimerDueAsync(400,stop.Token);clock.AdvanceTo(700);
                    }
                }
                await running;
            }
            catch(OperationCanceledException)when(done){}
            catch(IOException)when(mode=="failed-write"){Check(writes==1 && refreshes==0,"interrupted write is never refreshed or repeated");done=true;}
            catch(OperationCanceledException){throw new Exception($"Prepared self skill timeout {mode}: {world.SkillUseStatus}");}
            Check(done,"bounded lifecycle "+mode);
            if(mode is "success" or "failed-write")Check(world.Player?.CastStartedMilliseconds is not null,"dispatch presents an attempted cast even when the write is unconfirmed");
            else Check(world.Player?.CastStartedMilliseconds is null,"canceled preparation never starts casting presentation");
            if(mode=="success")
            {
                world.Apply([21,204,..N(42,2),..N(1,1)]);
                Check(world.Player?.CastStartedMilliseconds is null,"new authoritative facing clears the dispatched pose");
            }
        }
        return checks;
    }
    private sealed class Peer:Stream
    {
        private readonly Channel<byte> input=Channel.CreateUnbounded<byte>();public Action<byte[]>? Written;
        public void Receive(byte[] bytes){foreach(var b in bytes)input.Writer.TryWrite(b);}
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken token=default){var value=await input.Reader.ReadAsync(token);buffer.Span[0]=value;return 1;}
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> data,CancellationToken token=default){token.ThrowIfCancellationRequested();Written?.Invoke(data.ToArray());return ValueTask.CompletedTask;}
        public override bool CanRead=>true;public override bool CanWrite=>true;public override bool CanSeek=>false;public override long Length=>throw new NotSupportedException();public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
        public override int Read(byte[] b,int o,int c)=>throw new NotSupportedException();public override void Write(byte[] b,int o,int c)=>throw new NotSupportedException();public override void Flush(){}public override long Seek(long o,SeekOrigin s)=>throw new NotSupportedException();public override void SetLength(long n)=>throw new NotSupportedException();
    }
}
