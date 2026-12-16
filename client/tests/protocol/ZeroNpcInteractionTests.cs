using Endless.Apple.Protocol;

internal static class ZeroNpcInteractionTests
{
    internal static async Task<int> RunAsync()
    {
        int checks=0,stage=0,writes=0;
        void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
        byte[] N(int value,int width)=>EoWire.Number(value,width);
        RechargedSession Session()=>new([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0459);
        foreach(var build in new Func<RechargedSession,byte[]>[]{
            s=>s.TalkToNpc(0),s=>s.OpenShop(0),s=>s.OpenBank(0),s=>s.OpenSkillTrainer(0),s=>s.RequestTransport(0)})
        {
            var raw=RechargedSession.Transform(build(Session()).AsSpan(2),9,false);
            Check(EoWire.Number(raw.AsSpan(3,2))==0,"current service request preserves NPC key zero");
        }
        using var peer=new SyntheticPeerStream();
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var world=new RechargedWorldState(42)
        {
            SkillUseDefinition=_=>new(WorldSkillUseMode.Npc,0),
            CanTargetSkillNpc=id=>id==2,
            QuestNpcName=_=>"Creature"
        };
        var session=Session();
        void Seed(byte action,byte family,byte[] body)
        {
            var wire=RechargedIdentifiers0459.Outgoing(action,family);
            peer.Receive(EoWire.Frame(RechargedSession.Transform([wire.Action,wire.Family,..body],6,true)));
        }
        var actor=Enumerable.Repeat((byte)1,52).ToArray();
        N(42,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        Seed(13,224,[.."Preview"u8.ToArray(),255,..actor,255]);
        Seed(13,220,[..N(0,2),..N(2,2),..N(1,1),..N(0,1),..N(0,1),255]);
        Seed(241,226,[..N(20,2),..N(70,2)]);
        Seed(241,103,[..N(228,2),..N(0,2)]);
        Seed(5,30,[3,4,1,254,254,1,254,254,1,255]);
        peer.Written=frame=>
        {
            var raw=RechargedSession.Transform(frame.AsSpan(2),9,false);
            var wire=RechargedIdentifiers0459.Outgoing(90,59);
            if(raw[0]!=wire.Action || raw[1]!=wire.Family)return;
            writes++;
            Check(raw.Length==8 && EoWire.Number(raw.AsSpan(3,2))==228 &&
                EoWire.Number(raw.AsSpan(5,1))==1 && EoWire.Number(raw.AsSpan(6,2))==0,
                "NPC zero cast retains the NPC discriminator and short target");
            Check(world.Npcs.Single().HealthPercent is null,"dispatch does not predict NPC damage");
            stage=2;stop.Cancel();
        };
        try
        {
            await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},w=>
            {
                if(stage!=0 || !w.Entered || w.Skills is null || w.Npcs.Count==0)return;
                stage=1;
                var targets=w.NpcSkillTargets(228);
                Check(targets.Count==1 && targets[0].NpcId==0,"known living NPC zero is selectable");
                Check(w.RequestSkill(228,npc:targets[0]),"explicit NPC zero spell can be queued");
            },stop.Token);
        }
        catch(OperationCanceledException)when(stage==2){}
        Check(stage==2 && writes==1,"zero NPC cast runs once through the session writer");
        return checks;
    }
}
