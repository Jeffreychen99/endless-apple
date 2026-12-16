using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class TrainerLifecycleTests
{
    private static byte[] N(int value,int width)=>EoWire.Number(value,width);
    private static ItemDescriptor Item(int id)=>ItemDescriptor.Parse([..N(id,2),1,1,1,1,1,1,1,1]);
    public static async Task<int> RunAsync()
    {
        var checks=TrainerTests.Models();
        foreach(var mode in new[]{"normal","replace-opening","snapshot-first","wrong-skill","wrong-currency","missing-currency","malformed","refused","close-sent","close-queued",
            "stale-currency","stale-eligibility","stale-offer","moved","transition","timeout","open-close-sent","open-close-queued","open-malformed","open-timeout","empty","free","free-empty-currency"})checks+=await Run(mode);
        foreach(var mode in new[]{"forget","forget-close","forget-stale","forget-timeout"})checks+=await Run(mode);
        return checks;
    }
    private static async Task<int> Run(string mode)
    {
        using var scenario=ScenarioTiming.Measure("TrainerLifecycleTests/"+mode,"virtual");
        var checks=0;void Check(bool value,string why){if(!value)throw new Exception($"Trainer {mode}: {why}");checks++;}
        var forgetting=mode.StartsWith("forget");
        var clock=new ManualTimeProvider();
        var world=new RechargedWorldState(42,canTalk:_=>true,timeProvider:clock,equipmentType:id=>id==2?3:0){CanTeachSkill=id=>id==1};
        var classes=new ClassCatalog();world.SkillEligibility=o=>WorldSkillRules.Unmet(o,world.Skills,world.Attributes,14,null,classes,world.QuestHistory);
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,forgetting?RechargedWireVersion.Current0459:RechargedWireVersion.Legacy0457);
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(18));using var peer=new SyntheticPeerStream();
        void Send(byte[] packet)
        {
            if(forgetting)
            {
                var ids=RechargedIdentifiers0459.Outgoing(packet[0],packet[1]);
                packet[0]=ids.Action;packet[1]=ids.Family;
            }
            peer.Receive(EoWire.Frame(RechargedSession.Transform(packet,world.Entered?20:6,true)));
        }
        var noMoney=mode=="free-empty-currency";var free=mode is "free" or "free-empty-currency";var cost=free?0:100;
        byte[] Bag(int amount=1000,int weight=20)=>[241,226,..N(weight,2),..N(70,2),..(noMoney?Array.Empty<byte>():[..Item(1).ToArray(),..N(amount,4)]),..Item(2).ToArray(),..N(2,4)];
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(4,1).CopyTo(actor,2);N(5,1).CopyTo(actor,3);
        N(25,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        Send([13,224,.."Preview"u8.ToArray(),255,..actor,255]);Send(Bag());
        Send([13,220,..N(7,2),..N(1,2),..N(4,1),..N(4,1),..N(0,1),255]);
        Send([241,103,..N(3,2),..N(5,2),..(forgetting?[..N(5,2),..N(7,2)]:Array.Empty<byte>())]);Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var row=TrainerTests.Offer(cost:cost);N(0,2).CopyTo(row,2);N(0,2).CopyTo(row,4);row[6]=1;row.AsSpan(11).Fill(1);
        byte[] Listing()=>mode=="empty"?[36,103,..N(34,2),255]:[36,103,..N(34,2),255,..row,255];
        var opens=0;var learns=0;var phase=0;var done=false;long cooldownEpoch=0;
        int Money()=>world.Inventory!.Entries.SingleOrDefault(e=>e.ItemId==1)?.Amount??0;
        bool Knows()=>world.Skills?.Entries.Any(s=>s.Id==5)==true;
        peer.Written=bytes=>
        {
            var body=RechargedSession.Transform(bytes.AsSpan(2),9,false);if(body[1]!=(forgetting?17:103))return;
            if(body[0]==(forgetting?28:36))
            {
                opens++;Check(mode!="open-close-queued","canceled opening sent");
                Check(body.AsSpan(3).SequenceEqual(N(7,2)),"trainer instance request");
                if(mode=="open-timeout"){clock.AdvanceTo(clock.GetTimestamp()+11000);return;}
                if(mode=="open-close-sent")world.DismissSkillTrainer();
                var listing=Listing();Send(mode=="open-malformed"?listing[..^2]:listing);return;
            }
            if(forgetting)
            {
                learns++;
                Check(body[0]==21 && body.AsSpan(3).SequenceEqual([..N(34,4),..N(5,2)]),"current raw forget opcode and exact context/skill");
                Check(Knows() && world.SkillLearningPending && !world.RequestSkills(),"no optimistic removal or racing refresh");
                Check(!world.Apply([27,103,..N(6,2)]) && Knows() && world.SkillLearningPending,"unrelated receipt ignored");
                if(mode=="forget-close")world.DismissSkillTrainer();
                if(mode=="forget-timeout"){clock.AdvanceTo(clock.GetTimestamp()+11000);return;}
                Send([27,103,..N(5,2)]);return;
            }
            if(body[0]!=20)throw new Exception("Unexpected trainer request");
            learns++;Check(mode is not ("close-queued" or "stale-currency" or "stale-eligibility" or "stale-offer" or "moved"),"unsent selection sent");
            Check(body.AsSpan(3).SequenceEqual([..N(34,4),..N(5,2)]),"learning context and identity");
            Check(world.SkillLearningPending && Money()==(noMoney?0:1000) && !Knows(),"no optimistic currency or skill");
            Check(!world.RequestUse(Item(2)) && !world.RequestMove(0) && !world.RequestAttack() && !world.RequestTalk(7) && !world.RequestDrop(Item(1),1),"mutation/input isolation");
            if(mode=="timeout"){clock.AdvanceTo(clock.GetTimestamp()+11000);return;}
            if(mode=="transition"){Send([3,216,..N(0,1)]);return;}
            if(mode=="refused"){Send([2,103,..N(2,2),..N(1,1)]);return;}
            if(mode=="close-sent")world.DismissSkillTrainer();
            if(mode=="snapshot-first")Send(Bag(900,19));
            if(mode=="wrong-skill")Check(!world.Apply([20,103,..N(6,2),..N(900,4)]) && world.SkillLearningPending && !Knows(),"unrelated learned ID");
            byte[] reply=[20,103,..N(5,2),..(free || mode=="missing-currency"?Array.Empty<byte>():N(mode=="wrong-currency"?899:900,4))];
            Send(mode=="malformed"?reply[..^1]:reply);
        };
        try
        {
            await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42,Points=new(3,14),Attributes=new(11,22,33,44,55,66,1,2,3,4,5)},w=>
            {
                if(!w.Entered)return;
                if(phase==0)
                {
                    phase=1;Check(!w.RequestSkillTrainer(8),"unknown NPC");Check(w.RequestSkillTrainer(7),"trainer request");Check(!w.RequestSkillTrainer(7),"duplicate opening");
                    if(mode=="open-close-queued")w.DismissSkillTrainer();
                    if(mode=="replace-opening"){w.DismissSkillTrainer();Check(w.RequestSkillTrainer(7),"replace unsent opening");}return;
                }
                if(phase==1)
                {
                    if(w.SkillTrainerPending)return;
                    if(mode.StartsWith("open-"))
                    {
                        Check(!w.InventoryUnsupported && Money()==1000 && !Knows(),"read-only opening failure preserves inventory");
                        if(mode=="open-timeout" || mode=="open-malformed")Check(!w.RequestSkillTrainer(7),"ambiguous trainer context cannot reopen");
                        else Check(!w.SkillTrainerVisible && w.SkillTrainer is null,"closed opening does not reopen");
                        done=true;stop.Cancel();return;
                    }
                    if(w.SkillTrainer is null)return;
                    if(mode=="empty"){Check(w.SkillTrainer.Offers.Count==0,"empty listing");done=true;stop.Cancel();return;}
                    var offer=w.SkillTrainer.Offers.Single();cooldownEpoch=w.Skills!.ReceivedMilliseconds;
                    if(forgetting)
                    {
                        var skill=w.Skills.Entries.Single(entry=>entry.Id==5);
                        Check(w.CanForgetSkill(skill) && !w.CanForgetSkill(skill with {}),"exact learned skill identity");
                        phase=2;
                        Check(w.RequestForgetSkill(skill) && !w.RequestForgetSkill(skill),"one reviewed skill removal");
                        if(mode=="forget-stale")w.Apply([241,103,..N(3,2),..N(5,2),..N(5,2),..N(7,2)]);
                        return;
                    }
                    Check(w.CanLearnSkill(offer) && !w.CanLearnSkill(offer with {}),"exact current offer");
                    Check(w.CanRequestUse(Item(2)),"healing available before learning");
                    phase=2;Check(w.RequestLearnSkill(offer),"learn accepted");Check(!w.RequestLearnSkill(offer),"duplicate learning");
                    if(mode=="close-queued")w.DismissSkillTrainer();
                    if(mode=="stale-currency")w.Apply(Bag(999));
                    if(mode=="stale-eligibility")w.SkillEligibility=_=>"Changed";
                    if(mode=="stale-offer"){var revised=row.ToArray();N(200,4).CopyTo(revised,7);Check(w.Apply([36,103,..N(34,2),255,..revised,255]),"updated trainer quote");}
                    if(mode=="moved"){var moved=actor.ToArray();N(5,1).CopyTo(moved,2);w.Apply([13,224,.."Preview"u8.ToArray(),255,..moved,255]);}
                    return;
                }
                if(phase==2 && !w.SkillLearningPending)
                {
                    if(forgetting)
                    {
                        Check(!w.InventoryUnsupported && Money()==1000,"skill removal leaves inventory intact");
                        if(mode=="forget-timeout")Check(w.Skills is null && w.SkillTrainerStatus!.Contains("unconfirmed"),"ambiguous result requires roster refresh");
                        else Check(Knows()==(mode=="forget-stale") && w.Skills?.ReceivedMilliseconds==cooldownEpoch &&
                            w.Skills.Entries.Any(entry=>entry.Id==3),"receipt updates only target skill and keeps other cooldowns");
                        if(mode=="forget-close")Check(!w.SkillTrainerVisible && w.SkillTrainer is null,"late receipt does not reopen trainer");
                        done=true;stop.Cancel();return;
                    }
                    var success=mode is "normal" or "replace-opening" or "snapshot-first" or "wrong-skill" or "close-sent" or "free" or "free-empty-currency";
                    var uncertain=mode is "wrong-currency" or "missing-currency" or "malformed" or "transition" or "timeout";
                    Check(w.InventoryUnsupported==uncertain,"sent ambiguity versus refusal/cancellation");
                    Check(w.SkillLearningSucceeded==success,"success is distinct from an error or stale selection");
                    Check(Money()==(success?(free?(noMoney?0:1000):900):mode=="stale-currency"?999:1000) && Knows()==success,"confirmed result only");
                    Check(w.Points is {StatPoints:3,SkillPoints:14},"Eons are not skill points");
                    if(success)
                    {
                        Check(w.Skills!.ReceivedMilliseconds==cooldownEpoch,"existing cooldown epoch preserved");
                        var bag=w.Inventory;Check(!w.Apply([20,103,..N(5,2),..N(900,4)]) && ReferenceEquals(bag,w.Inventory),"duplicate learning result");
                        Check(w.SkillLearningResultRevision==1,"one completion notification");
                        Check(w.CanRequestUse(Item(2)),"unrelated input did not leave a queued dialogue lock");
                    }
                    if(mode=="close-sent")Check(!w.SkillTrainerVisible && w.SkillTrainer is null,"closed learning does not reopen");
                    if(noMoney)Check(w.Inventory!.Entries.All(e=>e.ItemId!=1),"free learning does not create currency");
                    done=true;stop.Cancel();
                }
            },stop.Token);
        }
        catch(OperationCanceledException)when(done){}
        catch(OperationCanceledException e){throw new Exception($"Trainer {mode} stalled phase{phase}: {world.SkillTrainerStatus}",e);}
        Check(done,"bounded completion");
        Check(learns==(mode.StartsWith("open-") || mode is "empty" or "close-queued" or "stale-currency" or "stale-eligibility" or "stale-offer" or "moved" or "forget-stale"?0:1),"no mutation retry");
        Check(opens==(mode=="open-close-queued"?0:1),"one opening request");return checks;
    }
}
