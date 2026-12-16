using Endless.Apple.Protocol;
using Endless.Apple.World;
using System.Threading.Channels;

internal static class SelfSkillTests
{
    private static byte[] N(int value,int width)=>EoWire.Number(value,width);
    private static byte[] Roster(int cooldown=0)=>[241,103,..N(1,2),..N(cooldown,2)];
    private static byte[] Actor(int hp=100)
    {var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(hp,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);return [13,224,.."Preview"u8.ToArray(),255,..actor,255];}
    public static async Task<int> RunAsync(string? root)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception("Self skill: "+why);checks++;}
        foreach(var category in Enumerable.Range(0,253))foreach(var preparation in new[]{0,1,64008})
            Check(new SkillAppearance("Fixture","","",1){Category=category,Preparation=preparation}.InstantSelfUse==(category==9 && preparation==0),"only current category9 without preparation admitted");
        if(root is not null)
        {
            var catalog=SkillCatalog.Load(root);
            Check(catalog.Count==718 && catalog.Find(1) is {Name:"Tiny Selfheal",Category:9,Preparation:0,InstantSelfUse:true},"current self-heal metadata");
            Check(catalog.Find(4) is {InstantSelfUse:true} && catalog.Find(6) is {InstantSelfUse:true},"current self-regen and Dash use same verified route");
            Check(Enumerable.Range(1,catalog.Count).Count(id=>catalog.Find(id)?.InstantSelfUse==true)==8,"original supported instant-self subset");
        }
        var blank=new RechargedWorldState(42){SkillUseDefinition=_=>new(WorldSkillUseMode.Self,0)};
        Check(!blank.RequestSkill(1) && blank.PendingSkillUse is null,"pre-entry cannot cast");
        foreach(var mode in new[]{"success","no-tp","no-sp","unrelated","malformed","timeout","stale","roster-changed","metadata-changed","death","canceled","failed-write"})
        {
            var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
            var supported=true;var world=new RechargedWorldState(42){SkillUseDefinition=id=>supported && id==1?new(WorldSkillUseMode.Self,0):null};
            using var peer=new Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(mode=="timeout"?14:4));
            void Receive(byte[] body,int key){var ids=RechargedIdentifiers.Outgoing(body[0],body[1]);body[0]=ids.Action;body[1]=ids.Family;peer.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));}
            Receive(Actor(),6);Receive([5,30,3,4,1,254,254,1,254,254,1,255],6);Receive(Roster(),20);
            var requested=false;var sent=0;var refreshed=0;var done=false;var recovery=false;var sawRefusal=false;var started=Environment.TickCount64;
            peer.Written=data=>
            {
                var body=RechargedSession.Transform(data.AsSpan(2),9,false);
                if(body[0]==50 && body[1]==80)
                {
                    sent++;Check(body.Length==5 && EoWire.Number(body.AsSpan(3,2))==1,"raw50/80 contains only exact skill short");
                    Check(world.Player!.Hp==100 && world.Skills!.Entries.Single().CooldownSeconds==0,"write predicts neither healing nor cooldown");
                    if(mode=="failed-write")throw new IOException("Synthetic interrupted write");
                    if(mode is "no-tp" or "no-sp")Receive([31,59,..N(mode=="no-tp"?6:7,1),..N(1,2)],20);
                    if(mode=="unrelated")Receive([31,59,..N(6,1),..N(2,2)],20);
                    if(mode=="malformed")Receive([31,59,7],20);
                }
                if(body[0]==61 && body[1]==16)
                {
                    refreshed++;Check(body.Length==4 && body[3]==2,"cooldown refresh uses existing current roster request");
                    if(mode!="timeout" || recovery)Receive(Roster(mode is "no-tp" or "no-sp"?0:12),20);
                }
            };
            try
            {
                await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},w=>
                {
                    if(!w.Entered || w.Player is null)return;
                    if(!requested && w.Skills is not null)
                    {
                        requested=true;Check(!w.CanUseSkill(2) && !w.RequestSkill(2),"unknown owned identity cannot cast");
                        Check(w.CanUseSkill(1) && w.RequestSkill(1) && !w.RequestSkill(1),"one deliberate owned skill request");
                        if(mode=="stale")w.Apply([3,216,1]);
                        if(mode=="roster-changed")w.Apply(Roster());
                        if(mode=="metadata-changed")supported=false;
                        if(mode=="death")w.Apply(Actor(0));
                        if(mode=="canceled")w.CancelUnsentSkillUse();
                        return;
                    }
                    if(!requested || sent==0)return;
                    if(mode is "no-tp" or "no-sp" && w.PendingSkillUse is null && w.SkillUseStatus?.Contains("exhausted")==true)sawRefusal=true;
                    if(mode=="unrelated" && w.SkillsPending)Check(w.PendingSkillUse==1,"unrelated refusal cannot finish the chosen cast");
                    if(!w.SkillsPending && w.PendingSkillUse is null)
                    {
                        Check(sent==1 && refreshed==(mode=="timeout"?2:1),"no automatic second cast");
                        Check(w.Player.Hp==100 && w.Inventory is null && w.Points is null && w.Player.AttackStartedMilliseconds is null,"roster/refusal never fabricates vitals, spending or attack pose");
                        if(mode is "no-tp" or "no-sp")Check(sawRefusal && w.CanUseSkill(1),"matching refusal retained, authoritative zero cooldown is available");
                        else Check(!w.CanUseSkill(1) && w.Skills!.Entries.Single().CooldownSeconds==12,"confirmed cooldown controls availability");
                        done=true;stop.Cancel();
                    }
                },stop.Token,tick:w=>
                {
                    if(requested && mode is "stale" or "roster-changed" or "metadata-changed" or "death" or "canceled" && Environment.TickCount64-started>250)
                    {Check(sent==0 && w.PendingSkillUse is null,"stale selection never reaches server");done=true;stop.Cancel();}
                    if(mode=="timeout" && requested && !w.SkillsPending && !recovery)
                    {
                        Check(w.PendingSkillUse==1 && !w.CanUseSkill(1) && sent==1,"timeout retains unavailable outcome without retry");
                        recovery=true;Check(w.RequestSkills(),"explicit refresh allowed after unconfirmed cast");
                    }
                });
            }
            catch(OperationCanceledException)when(done){}
            catch(OperationCanceledException){throw new Exception($"Self skill timeout in {mode}: requested={requested}, sent={sent}, refreshed={refreshed}, status={world.SkillUseStatus}");}
            catch(IOException)when(mode=="failed-write")
            {Check(sent==1 && refreshed==0 && world.Player!.Hp==100,"interrupted cast write never refreshes/replays or predicts healing");done=true;}
            Check(done,"bounded cast lifecycle "+mode);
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
