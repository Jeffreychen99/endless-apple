using Endless.Apple.Protocol;
using Endless.Apple.World;
using System.Threading.Channels;

internal static class PlayerHealSkillTests
{
    private static byte[] N(int v,int w)=>EoWire.Number(v,w);
    private static byte[] Actor(int id,string name,int hp=100,int x=0)
    {var row=Enumerable.Repeat((byte)1,52).ToArray();N(id,2).CopyTo(row,0);N(x,1).CopyTo(row,2);N(hp,3).CopyTo(row,18);N(100,3).CopyTo(row,21);return [13,224,..System.Text.Encoding.ASCII.GetBytes(name),255,..row,255];}
    private static byte[] Roster(int cooldown=0,int id=270)=>[241,103,..N(id,2),..N(cooldown,2)];
    public static async Task<int> RunAsync(string? root)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception("Player heal: "+why);checks++;}
        if(root is not null)
        {
            var catalog=SkillCatalog.Load(root);
            Check(catalog.Find(270) is {Name:"Minor Heal",Category:1,EffectKind:4,TargetQualifier:0,Use.Mode:WorldSkillUseMode.PlayerSupport},"current ordinary targeted heal metadata");
            Check(catalog.Find(275)?.Use?.Mode==WorldSkillUseMode.PlayerSupport,"Grand Heal uses verified player route");
            Check(Enumerable.Range(1,catalog.Count).Count(id=>catalog.Find(id)?.Use?.Mode==WorldSkillUseMode.PlayerSupport)==16,"sixteen current unprepared ordinary targeted-support definitions");
            foreach(var id in new[]{280,281,282,296,297,640})Check(catalog.Find(id)?.Use?.Mode==WorldSkillUseMode.PlayerSupport,"verified regeneration/shield/boost shares the player request");
            Check(catalog.Find(9)?.Use?.Mode==WorldSkillUseMode.NpcInspect,"Discover remains a separate local-inspection route");
            foreach(var id in new[]{228,715})Check(catalog.Find(id)?.Use?.Mode==WorldSkillUseMode.ActorDamage,"verified damage subset requires an explicit actor target");
        }
        foreach(var data in new[]{new SkillAppearance("heal","","",1){Category=1,EffectKind=4,TargetQualifier=1},new SkillAppearance("heal","","",1){Category=1,EffectKind=4,Preparation=1},new SkillAppearance("heal","","",1){Category=1,EffectKind=19},new SkillAppearance("heal","","",1){Category=6,EffectKind=4}})
            Check(data.Use?.Mode!=WorldSkillUseMode.PlayerSupport,"unknown target qualifiers/preparation/categories cannot use the player-support subset");
        foreach(var scenario in new[]{"other","own","shield-own","cancel","removed","reused","renamed","moved","appearance","dead","metadata","scene","wrong-scene","forged-presence","refusal","failed-write"})checks+=await Run(scenario);
        return checks;
    }
    internal static async Task<int> Run(string scenario,bool damage=false,bool qualified=false)
    {
        var skillId=damage?228:scenario=="shield-own"?296:270;
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception($"Player {(damage?"damage":"support")} {scenario}: {why}");checks++;}
        WorldSkillUse? definition=new(damage?WorldSkillUseMode.ActorDamage:WorldSkillUseMode.PlayerSupport,scenario.StartsWith("prepared",StringComparison.Ordinal)?300:0){RequiresPlayerCombatMap=qualified};
        var combatMap=true;
        var world=new RechargedWorldState(42){SkillUseDefinition=id=>id==skillId?definition:null,IsPlayerCombatMap=()=>combatMap};
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        using var peer=new Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(4));
        void Receive(byte[] body,int key){var ids=RechargedIdentifiers.Outgoing(body[0],body[1]);body[0]=ids.Action;body[1]=ids.Family;peer.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));}
        Receive(Actor(42,"Preview"),6);Receive(Actor(43,"Friend",40),6);Receive([5,30,3,4,1,254,254,1,254,254,1,255],6);Receive(Roster(id:skillId),20);
        var requested=false;var done=false;var writes=0;var refreshes=0;var began=0L;var selectedId=scenario is "own" or "shield-own"?42:43;
        peer.Written=data=>
        {
            var body=RechargedSession.Transform(data.AsSpan(2),9,false);
            if(body[0]==51 && body[1]==80)
            {
                writes++;Check(body.Length==8 && EoWire.Number(body.AsSpan(3,2))==skillId && EoWire.Number(body.AsSpan(5,1))==2 && EoWire.Number(body.AsSpan(6,2))==selectedId,"current skill short, player discriminator and exact named target short");
                Check(world.Player!.Hp==100 && world.Actors.Single(a=>a.Id==43).Hp==40,"sending predicts no own or remote heal");
                if(scenario=="prepared")Check(world.NowMilliseconds-began>=300,"player damage waits for the full preparation duration");
                if(scenario=="moved")Check(world.Actors.Single(a=>a.Id==43).X==1,"ordinary confirmed target movement retains the same player presence");
                if(scenario=="failed-write")throw new IOException("Synthetic interrupted targeted cast");
                if(scenario=="refusal")Receive([31,59,..N(6,1),..N(skillId,2)],20);
            }
            if(body[0]==61 && body[1]==16){refreshes++;Receive(Roster(scenario=="refusal"?0:12,skillId),20);}
        };
        try
        {
            await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},w=>
            {
                if(!requested && w.Entered && w.Skills is not null && w.Actors.Count==2)
                {
                    requested=true;began=w.NowMilliseconds;
                    var targets=w.PlayerSkillTargets(skillId);Check(targets.Count==2 && targets[0].PlayerId==42,"known own and remote living players, own first");
                    var target=targets.Single(t=>t.PlayerId==selectedId);
                    Check(!w.RequestSkill(skillId),"targeted skill cannot send without an explicit choice");
                    if(scenario is "non-pk" or "missing-pk")
                    {
                        combatMap=false;if(scenario=="missing-pk")w.IsPlayerCombatMap=null;
                        Check(!w.CanUseSkill(skillId) && w.PlayerSkillTargets(skillId).Count==0 && !w.CanUsePlayerSkill(skillId,target) && !w.RequestSkill(skillId,target),"qualified player damage requires confirmed current combat-map eligibility");done=true;stop.Cancel();return;
                    }
                    if(scenario=="wrong-scene")target=target with {SceneRevision=target.SceneRevision+1};
                    if(scenario=="forged-presence")target=target with {Presence=target.Presence+100};
                    if(scenario is "wrong-scene" or "forged-presence")
                    {Check(!w.CanUsePlayerSkill(skillId,target) && !w.RequestSkill(skillId,target),"stale/forged target identity rejected before queueing");done=true;stop.Cancel();return;}
                    Check(w.CanUsePlayerSkill(skillId,target) && w.RequestSkill(skillId,target) && !w.RequestSkill(skillId,target),"one explicit reviewed target");
                    if(scenario=="cancel")w.CancelUnsentSkillUse();
                    if(scenario is "removed" or "reused")
                    {
                        w.Apply([2,206,1,1,2,..N(42,2),255,255]);
                        if(scenario=="reused")w.Apply(Actor(43,"Friend",40));
                    }
                    if(scenario=="renamed")w.Apply(Actor(43,"Different",40));
                    if(scenario=="dead")w.Apply(Actor(43,"Friend",0));
                    if(scenario=="moved")w.Apply([21,206,..N(43,2),..N(3,1),..N(1,1),..N(0,1)]);
                    if(scenario=="appearance")w.Apply(Actor(43,"Friend",40));
                    if(scenario=="pk-changed")combatMap=false;
                    if(scenario=="metadata")definition=new(WorldSkillUseMode.Self,0);
                    if(scenario=="scene")w.Apply([3,216,1]);
                    return;
                }
                if(writes>0 && !w.SkillsPending && w.PendingSkillUse is null)
                {Check(writes==1 && refreshes==1 && w.Actors.Single(a=>a.Id==43).Hp==40,"cooldown/refusal never confirms a target heal or retries");done=true;stop.Cancel();}
            },stop.Token,tick:w=>
            {
                if(scenario=="prepared-pk-changed" && w.PreparingSkill is not null)combatMap=false;
                if(requested && scenario is "pk-changed" or "prepared-pk-changed" or "cancel" or "removed" or "reused" or "renamed" or "dead" or "metadata" or "scene" && w.NowMilliseconds-began>300)
                {Check(writes==0 && refreshes==0 && w.PendingSkillUse is null,"changed or canceled target cannot dispatch stale consent");done=true;stop.Cancel();}
            });
        }
        catch(OperationCanceledException)when(done){}
        catch(IOException)when(scenario=="failed-write"){Check(writes==1 && refreshes==0,"interrupted targeted write never replays");done=true;}
        catch(OperationCanceledException){throw new Exception($"Player heal timeout {scenario}: {world.SkillUseStatus}");}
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
