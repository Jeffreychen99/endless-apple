using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class WorldJournalOfferTests
{
    internal static async Task<int> RunAsync()
    {
        int checks=0;
        void Check(bool condition,string message)
        {
            if(!condition)throw new InvalidOperationException(message);
            checks++;
        }

        byte[] N(int n,int width)=>EoWire.Number(n,width);
        const int questId=19,prerequisite=13;
        var rule=new QuestEligibility(questId,0,prerequisite,0,0,1,3){OfferGroup=5};
        byte[] Snapshot(bool active)=>[1,1,1,1,6,7,..N(active?1:0,2),
            ..(active?new byte[]{20,254,2,254,1}:Array.Empty<byte>()),..N(1,2),..N(prerequisite,2)];
        var repository=WorldQuestRepository.Parse([244,57,..Snapshot(false)]);
        Check(repository.OfferGroups==new QuestOfferGroups(5,6),"raw journal repository preserves the two offer groups");
        Check(WorldQuestRepository.Parse([241,57,..Snapshot(false)]).OfferGroups is null,
            "the older repository header does not supply offer groups");
        Check(QuestOfferRules.CanAccept(rule,repository,1) && !QuestOfferRules.CanAccept(rule,repository,4),
            "offer level bounds match the original journal");
        Check(!QuestOfferRules.CanAccept(rule with {OfferGroup=4},repository,1) &&
            !QuestOfferRules.CanAccept(rule,repository with {Completed=[]},1),
            "unassigned group and missing prerequisite exclude the offer");
        Check(QuestOfferRules.Includes(rule with {Kind=4},repository,1) &&
            !QuestOfferRules.CanAccept(rule with {Kind=4},repository,1),
            "possible quests are informational");
        var active=WorldQuestRepository.Parse([244,57,..Snapshot(true)]);
        Check(QuestOfferRules.Includes(rule,active,1) && !QuestOfferRules.CanAccept(rule,active,1),
            "an active daily stays visible with no second acceptance");

        var world=new RechargedWorldState(42){JournalOfferEligible=(id,known,level)=>
            id==questId && QuestOfferRules.CanAccept(rule,known,level)};
        using var peer=new SyntheticPeerStream();
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],
            123,RechargedWireVersion.Current0459);
        void Send(byte[] message)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(message,world.Entered?20:6,true)));
        void Seed(byte action,byte family,byte[] data)
        {
            var raw=RechargedIdentifiers0459.Outgoing(action,family);
            Send([raw.Action,raw.Family,..data]);
        }
        var actor=Enumerable.Repeat((byte)1,52).ToArray();
        N(42,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        Seed(13,224,[.."Preview"u8.ToArray(),255,..actor,255]);
        Seed(5,30,[3,4,1,254,254,1,254,254,1,255]);
        int stage=0,writes=0;
        peer.Written=frame=>
        {
            var packet=RechargedSession.Transform(frame.AsSpan(2),9,false);
            if(packet[0]!=13 || packet[1]!=77)return;
            writes++;
            Check(packet.AsSpan(3).SequenceEqual(new byte[]{1,20,254}),
                "acceptance sends raw 13/77 with selector zero and the selected short");
            Check(world.QuestRepository?.Active.ContainsKey(questId)==false,"no optimistic activation");
            Send([231,77,..Snapshot(true)]);
        };

        try
        {
            await world.RunAsync(peer,session,new RechargedWelcome(1,15,0,0,164)
            {SessionId=42,Experience=new WorldExperience(0,WorldLevelProgress.Threshold(1),0)},w=>
            {
                if(!w.Entered)return;
                if(stage==0)
                {
                    Check(!w.RequestJournalOffer(questId,w.SceneRevision),"offers require confirmed quest state");
                    stage=1;
                    Send([231,77,..Snapshot(false)]);
                }
                else if(stage==1 && w.QuestRepository is {OfferGroups:not null})
                {
                    Check(writes==0 && !w.RequestJournalOffer(questId,w.SceneRevision-1),"reading a directory does not write and stale scene rejects");
                    Check(w.RequestJournalOffer(questId,w.SceneRevision) && !w.RequestJournalOffer(questId,w.SceneRevision),
                        "one explicit acceptance can be queued");
                    stage=2;
                }
                else if(stage==2 && w.QuestRepository?.Active.ContainsKey(questId)==true)
                {
                    Check(!w.CanAcceptJournalOffer(questId,w.SceneRevision),"confirmed active offer cannot be replayed");
                    stage=3;
                    stop.Cancel();
                }
            },stop.Token);
        }
        catch(OperationCanceledException)when(stage==3){}
        Check(stage==3 && writes==1,"bounded journal acceptance fixture completed");
        return checks;
    }
}
