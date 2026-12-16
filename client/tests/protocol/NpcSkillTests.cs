using Endless.Apple.Protocol;
using Endless.Apple.World;
using System.Threading.Channels;

internal static class NpcSkillTests
{
    private static byte[] N(int v,int w)=>EoWire.Number(v,w);
    private static byte[] Actor(int id,string name,int hp=100,int x=0)
    {var row=Enumerable.Repeat((byte)1,52).ToArray();N(id,2).CopyTo(row,0);N(x,1).CopyTo(row,2);N(hp,3).CopyTo(row,18);N(100,3).CopyTo(row,21);return [13,224,..System.Text.Encoding.ASCII.GetBytes(name),255,..row,255];}
    private static byte[] Npc(int id,int definition=2)=>[13,220,..N(id,2),..N(definition,2),1,1,1,255];
    private static byte[] Death()=>[35,220,..N(17,2),1,3,..N(17,2),1,2,..N(0,4),1];
    private static byte[] Roster(int cooldown=0,int id=270)=>[241,103,..N(id,2),..N(cooldown,2)];
    public static async Task<int> RunAsync(string? root)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception("NPC skill: "+why);checks++;}
        if(root is not null)
        {
            var catalog=SkillCatalog.Load(root);
            foreach(var id in new[]{228,715})Check(catalog.Find(id) is {Category:1,EffectKind:1,TargetQualifier:0,Preparation:0,Use.Mode:WorldSkillUseMode.ActorDamage},"current instant damage definitions use explicit actor targeting");
            Check(Enumerable.Range(1,catalog.Count).Count(id=>catalog.Find(id)?.Use?.Mode==WorldSkillUseMode.ActorDamage)==2,"only two verified damaging actor definitions enabled for actor targets");
            Check(new SkillAppearance("qualified","","",1){Category=1,EffectKind=1,TargetQualifier=2}.Use is {Mode:WorldSkillUseMode.ActorDamage,RequiresPlayerCombatMap:false},"current actor route has no qualifier2 rejection");
            foreach(var effect in new[]{0,1,4,7,18,20,252})
            foreach(var qualifier in new[]{0,1,2,4,15,17,252})
            {var use=new SkillAppearance("targeted","","",1){Category=1,EffectKind=effect,TargetQualifier=qualifier,Preparation=3}.Use;Check(use is {Mode:WorldSkillUseMode.ActorDamage,PreparationMilliseconds:300} && use.RequiresPlayerCombatMap==(qualifier==1),"prepared actor effects share verified routing and qualified player-map restriction");}
            Check(catalog.Find(9)?.Use?.Mode==WorldSkillUseMode.NpcInspect,"Discover uses a local inspection route");
        }
        RechargedSession Session()=>new([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        foreach(var (id,target) in new[]{(1,1),(228,17),(64008,64008)})
        {
            var raw=RechargedSession.Transform(Session().UseNpcSkill(id,target).AsSpan(2),9,false);
            Check(raw.Length==8 && raw[0]==51 && raw[1]==80 && EoWire.Number(raw.AsSpan(3,2))==id && EoWire.Number(raw.AsSpan(5,1))==1 && EoWire.Number(raw.AsSpan(6,2))==target,"full skill/target short boundaries with NPC discriminator");
        }
        foreach(var (id,target) in new[]{(0,17),(64009,17),(228,0),(228,-1),(228,64009)})
        {try{Session().UseNpcSkill(id,target);throw new Exception("Invalid NPC request accepted.");}catch(ArgumentOutOfRangeException){checks++;}}
        try{Session().UseSkill(228,WorldSkillUseMode.Npc);throw new Exception("Untargeted NPC request accepted.");}catch(ArgumentOutOfRangeException){checks++;}
        try{new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Legacy0457).UseNpcSkill(228,17);throw new Exception("Current request leaked into legacy dialect.");}catch(ArgumentOutOfRangeException){checks++;}
        foreach(var scenario in new[]{"other","prepared","cancel","removed","reused","definition","moved","appearance","dead","metadata","scene","wrong-scene","forged-presence","forged-definition","forged-name","not-creature","missing-policy","zero-key","prepared-removed","prepared-dead","prepared-moved","prepared-cancel","refusal","failed-write"})checks+=await Run(scenario);
        foreach(var scenario in new[]{"other","cancel","reused","moved","definition","refusal","failed-write"})checks+=await Run(scenario,true);
        checks+=await Run("other",qualified:true);
        return checks;
    }
    private static async Task<int> Run(string scenario,bool support=false,bool qualified=false)
    {
        var skillId=support?270:228;
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception($"NPC skill {scenario}: {why}");checks++;}
        WorldSkillUse? definition=new(support?WorldSkillUseMode.PlayerSupport:WorldSkillUseMode.ActorDamage,!support && scenario.StartsWith("prepared",StringComparison.Ordinal)?300:0){RequiresPlayerCombatMap=qualified};
        var world=new RechargedWorldState(42){SkillUseDefinition=id=>id==skillId?definition:null,IsPlayerCombatMap=()=>false,CanTargetSkillNpc=id=>id==2,QuestNpcName=id=>id==2?"Goat":"Merchant"};
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        using var peer=new Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(4));
        void Receive(byte[] body,int key){var ids=RechargedIdentifiers.Outgoing(body[0],body[1]);body[0]=ids.Action;body[1]=ids.Family;peer.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));}
        Receive(Actor(42,"Preview"),6);Receive(Npc(17),6);Receive(Npc(0),6);Receive(Npc(18,3),6);Receive([5,30,3,4,1,254,254,1,254,254,1,255],6);Receive(Roster(id:skillId),20);
        var requested=false;var done=false;var writes=0;var refreshes=0;var began=0L;var selectedId=17;var intervened=false;
        peer.Written=data=>
        {
            var body=RechargedSession.Transform(data.AsSpan(2),9,false);
            if(body[0]==51 && body[1]==80)
            {
                writes++;Check(body.Length==8 && EoWire.Number(body.AsSpan(3,2))==skillId && EoWire.Number(body.AsSpan(5,1))==1 && EoWire.Number(body.AsSpan(6,2))==selectedId,"current skill short, NPC discriminator and exact reviewed creature short");
                Check(world.Player!.Hp==100 && world.Npcs.Single(a=>a.Id==17).HealthPercent is null,"sending predicts no HP change or creature damage");
                if(scenario=="moved")Check(world.Npcs.Single(a=>a.Id==17).X==1,"ordinary target movement retains the same NPC presence");
                if(scenario=="failed-write")throw new IOException("Synthetic interrupted targeted cast");
                if(scenario=="refusal")Receive([31,59,..N(6,1),..N(skillId,2)],20);
            }
            if(body[0]==61 && body[1]==16){refreshes++;Receive(Roster(scenario=="refusal"?0:12,skillId),20);}
        };
        try
        {
            await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},w=>
            {
                if(!requested && w.Entered && w.Skills is not null && w.Npcs.Count==3)
                {
                    requested=true;began=Environment.TickCount64;
                    var targets=w.NpcSkillTargets(skillId);Check(targets.Count==1 && targets[0].NpcId==17,"only living positive-key creatures; service NPCs and zero key excluded");
                    var target=targets.Single(t=>t.NpcId==selectedId);
                    Check(!w.RequestSkill(skillId),"targeted skill cannot send without an explicit choice");
                    if(scenario=="wrong-scene")target=target with {SceneRevision=target.SceneRevision+1};
                    if(scenario=="forged-presence")target=target with {Presence=target.Presence+100};
                    if(scenario=="forged-definition")target=target with {DefinitionId=3};
                    if(scenario=="forged-name")target=target with {Name="Other Goat"};
                    if(scenario=="not-creature")world.CanTargetSkillNpc=_=>false;
                    if(scenario=="missing-policy")world.CanTargetSkillNpc=null;
                    if(scenario=="zero-key")target=target with {NpcId=0};
                    if(scenario is "wrong-scene" or "forged-presence" or "forged-definition" or "forged-name" or "not-creature" or "missing-policy" or "zero-key")
                    {Check(!w.CanUseNpcSkill(skillId,target) && !w.RequestSkill(skillId,npc:target),"stale/forged target identity rejected before queueing");done=true;stop.Cancel();return;}
                    if(support)Check(!w.RequestSkill(skillId,target:w.PlayerSkillTargets(skillId).Single(),npc:target),"mixed player/NPC consent cannot select two recipients");
                    Check(w.CanUseNpcSkill(skillId,target) && w.RequestSkill(skillId,npc:target) && !w.RequestSkill(skillId,npc:target),"one explicit reviewed target");
                    if(scenario=="cancel")w.CancelUnsentSkillUse();
                    if(scenario is "removed" or "reused")
                    {
                        w.Apply([27,220,..N(17,2)]);
                        if(scenario=="reused")w.Apply(Npc(17));
                    }
                    if(scenario=="definition")w.Apply(Npc(17,3));
                    if(scenario=="dead")w.Apply(Death());
                    if(scenario=="moved")w.Apply([21,220,..N(17,2),..N(1,1),..N(0,1),..N(3,1)]);
                    if(scenario=="appearance")w.Apply(Npc(17));
                    if(scenario=="metadata")definition=new(WorldSkillUseMode.Self,0);
                    if(scenario=="scene")w.Apply([3,216,1]);
                    return;
                }
                if(writes>0 && !w.SkillsPending && w.PendingSkillUse is null)
                {Check(writes==1 && refreshes==1 && w.Npcs.Single(a=>a.Id==17).HealthPercent is null,"cooldown/refusal never confirms creature damage or retries");done=true;stop.Cancel();}
            },stop.Token,tick:w=>
            {
                if(w.PreparingSkill is not null && !intervened && scenario.StartsWith("prepared-",StringComparison.Ordinal))
                {
                    intervened=true;
                    if(scenario=="prepared-removed")w.Apply([27,220,..N(17,2)]);
                    if(scenario=="prepared-dead")w.Apply(Death());
                    if(scenario=="prepared-cancel")w.CancelUnsentSkillUse();
                    if(scenario=="prepared-moved")w.Apply([21,220,..N(17,2),..N(1,1),..N(0,1),..N(3,1)]);
                }
                var expectsCancellation=scenario is "prepared-removed" or "prepared-dead" or "prepared-cancel" or
                    "cancel" or "removed" or "reused" or "definition" or "dead" or "metadata" or "scene";
                // Preparation is timed from dequeue, which can lag behind the request on a busy host.
                if(requested && expectsCancellation && (writes>0 ||
                    Environment.TickCount64-began>300 && w.PendingSkillUse is null))
                {
                    Check(writes==0 && refreshes==0 && w.PendingSkillUse is null &&
                        (!scenario.StartsWith("prepared-",StringComparison.Ordinal) || intervened),
                        "changed or canceled target cannot dispatch stale consent");
                    done=true;stop.Cancel();
                }
            });
        }
        catch(OperationCanceledException)when(done){}
        catch(IOException)when(scenario=="failed-write"){Check(writes==1 && refreshes==0,"interrupted targeted write never replays");done=true;}
        catch(OperationCanceledException){throw new Exception($"NPC skill timeout {scenario}: {world.SkillUseStatus}");}
        Check(done,"bounded targeted lifecycle");return checks;
    }
    private sealed class Peer:Stream
    {
        private readonly Channel<byte> input=Channel.CreateUnbounded<byte>();public Action<byte[]>? Written;
        public void Receive(byte[] bytes){foreach(var b in bytes)input.Writer.TryWrite(b);}
        public override async ValueTask<int> ReadAsync(Memory<byte> b,CancellationToken token=default){var value=await input.Reader.ReadAsync(token);b.Span[0]=value;return 1;}
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> b,CancellationToken token=default){token.ThrowIfCancellationRequested();Written?.Invoke(b.ToArray());return ValueTask.CompletedTask;}
        public override bool CanRead=>true;public override bool CanWrite=>true;public override bool CanSeek=>false;public override long Length=>throw new NotSupportedException();public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
        public override int Read(byte[] b,int o,int c)=>throw new NotSupportedException();public override void Write(byte[] b,int o,int c)=>throw new NotSupportedException();public override void Flush(){}public override long Seek(long o,SeekOrigin s)=>throw new NotSupportedException();public override void SetLength(long n)=>throw new NotSupportedException();
    }
}
