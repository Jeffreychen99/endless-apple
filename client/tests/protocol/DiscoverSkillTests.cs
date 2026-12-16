using Endless.Apple.Protocol;
using Endless.Apple.World;
using System.Threading.Channels;

internal static class DiscoverSkillTests
{
    private static byte[] N(int v,int width)=>EoWire.Number(v,width);
    public static async Task<int> RunAsync(string? root)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception("Discover: "+why);checks++;}
        byte[] Table(int size,int value)
        {
            var header=Enumerable.Repeat((byte)1,13).ToArray();"ENF"u8.CopyTo(header);header[10]=5;header[11]=58;
            var row=Enumerable.Repeat((byte)1,size).ToArray();row[78]=N(value,1)[0];return [..header,5,.."Goat"u8.ToArray(),..row];
        }
        foreach(var value in new[]{0,1,2,9,252})
        {
            var catalog=new NpcCatalog();catalog.Append(Table(89,value));
            Check(catalog.HasDiscoveredWeakness(1)==(value>0),"numeric78 supports the original boolean result without guessing an element or level");
            Check(catalog.HasDiscoveredWeakness(0) is null && catalog.HasDiscoveredWeakness(2) is null,"missing definition is not a confirmed absence of weakness");
        }
        var legacy=new NpcCatalog();legacy.Append(Table(85,1));Check(legacy.HasDiscoveredWeakness(1) is null,"older metadata has no inferred current weakness field");
        if(root is not null)
        {
            var catalog=SkillCatalog.Load(root);var npcs=NpcCatalog.Load(root);
            Check(catalog.Find(9) is {Name:"Discover",Category:1,EffectKind:19,Preparation:0,TargetQualifier:0,Use.Mode:WorldSkillUseMode.NpcInspect},"current Discover is local category1/kind19");
            Check(Enumerable.Range(1,catalog.Count).Count(id=>catalog.Find(id)?.Use?.Mode==WorldSkillUseMode.NpcInspect)==1,"only the verified current local-inspection definition enabled");
            Check(Enumerable.Range(1,npcs.Count).Count(id=>npcs.HasDiscoveredWeakness(id)==true)==0,"bundled current NPCs report no weakness; positive result is synthetic coverage only");
        }
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0458);
        try{session.UseSkill(9,WorldSkillUseMode.NpcInspect);throw new Exception("Discover sent a cast.");}catch(ArgumentOutOfRangeException){checks++;}
        WorldSkillUse? definition=new(WorldSkillUseMode.NpcInspect,0);bool? weakness=false;
        var world=new RechargedWorldState(42){SkillUseDefinition=id=>id==9?definition:null,CanTargetSkillNpc=id=>id==2,QuestNpcName=_=>"Goat",NpcDiscoveredWeakness=_=>weakness};
        using var peer=new Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(4));var done=false;var casts=0;
        void Receive(byte[] body,int key){var ids=RechargedIdentifiers.Outgoing(body[0],body[1]);body[0]=ids.Action;body[1]=ids.Family;peer.Receive(EoWire.Frame(RechargedSession.Transform(body,key,true)));}
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        byte[] Appearance()=>[13,220,..N(17,2),..N(2,2),1,1,1,255];
        Receive([13,224,.."Preview"u8.ToArray(),255,..actor,255],6);Receive(Appearance(),6);Receive([5,30,3,4,1,254,254,1,254,254,1,255],6);Receive([241,103,..N(9,2),..N(0,2)],20);
        peer.Written=bytes=>{var raw=RechargedSession.Transform(bytes.AsSpan(2),9,false);if(raw[0]==51 && raw[1]==80)casts++;};
        try
        {
            await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},w=>
            {
                if(!w.Entered || w.Skills is null || w.Npcs.Count==0)return;
                var target=w.NpcSkillTargets(9).Single();var own=w.Player;var bag=w.Inventory;var roster=w.Skills;var npc=w.Npcs.Single();
                Check(w.InspectNpcSkill(9,target) is {Name:"Goat",WeaknessFound:false},"confirmed-zero metadata shows original no-weakness result");
                weakness=true;Check(w.InspectNpcSkill(9,target) is {WeaknessFound:true},"positive metadata shows original discovered result");
                Check(ReferenceEquals(own,w.Player) && ReferenceEquals(bag,w.Inventory) && ReferenceEquals(roster,w.Skills) && ReferenceEquals(npc,w.Npcs.Single()),"inspection changes no vitals, inventory, cooldown or NPC state");
                Check(!w.RequestSkill(9,npc:target) && w.PendingSkillUse is null && !w.SkillsPending && casts==0,"local inspection cannot enter the outgoing cast queue or roster refresh");
                weakness=null;Check(w.NpcSkillTargets(9).Count==0 && w.InspectNpcSkill(9,target) is null,"unknown metadata cannot become a no-weakness claim");weakness=false;
                foreach(var stale in new[]{target with {Presence=target.Presence+1},target with {DefinitionId=3},target with {Name="Other"},target with {SceneRevision=target.SceneRevision+1}})
                    Check(w.InspectNpcSkill(9,stale) is null,"stale or forged inspection identity rejected");
                w.Apply([21,220,..N(17,2),2,1,1]);Check(w.InspectNpcSkill(9,target) is not null,"ordinary movement retains the selected creature identity");
                w.Apply([27,220,..N(17,2)]);w.Apply(Appearance());Check(w.InspectNpcSkill(9,target) is null,"same-millisecond NPC reuse invalidates prior inspection consent");
                target=w.NpcSkillTargets(9).Single();definition=null;Check(w.InspectNpcSkill(9,target) is null,"changed spell metadata disables local inspection");
                Check(casts==0,"no inspection sent a network cast");done=true;stop.Cancel();
            },stop.Token);
        }
        catch(OperationCanceledException)when(done){}
        Check(done,"bounded in-memory session; no account connection");return checks;
    }
    private sealed class Peer:Stream
    {
        private readonly Channel<byte> input=Channel.CreateUnbounded<byte>();public Action<byte[]>? Written;
        public void Receive(byte[] bytes){foreach(var b in bytes)input.Writer.TryWrite(b);}
        public override async ValueTask<int> ReadAsync(Memory<byte> b,CancellationToken token=default){var value=await input.Reader.ReadAsync(token);b.Span[0]=value;return 1;}
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> b,CancellationToken token=default){Written?.Invoke(b.ToArray());return ValueTask.CompletedTask;}
        public override bool CanRead=>true;public override bool CanWrite=>true;public override bool CanSeek=>false;public override long Length=>throw new NotSupportedException();public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
        public override int Read(byte[] b,int o,int c)=>throw new NotSupportedException();public override void Write(byte[] b,int o,int c)=>throw new NotSupportedException();public override void Flush(){}public override long Seek(long o,SeekOrigin s)=>throw new NotSupportedException();public override void SetLength(long n)=>throw new NotSupportedException();
    }
}
