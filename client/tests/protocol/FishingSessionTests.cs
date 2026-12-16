using Endless.Apple.Protocol;

internal static class FishingSessionTests
{
    internal static async Task<int> RunAsync()
    {
        var checks=0;void Check(bool ok,string reason){if(!ok)throw new Exception(reason);checks++;}
        static byte[] N(int n,int w=1)=>EoWire.Number(n,w);
        var rod=true;var spot=true;
        var state=new RechargedWorldState(42){FishingRodEquipped=_=>rod,FishingTile=(_,_)=>spot,
            SkillUseDefinition=id=>id==11?new(WorldSkillUseMode.Fishing,0):null,QuestItemName=_=>"Fish"};
        using var peer=new SyntheticPeerStream();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0459);
        void Send(byte action,byte family,byte[] payload)
        {
            var ids=RechargedIdentifiers0459.Outgoing(action,family);
            peer.Receive(EoWire.Frame(RechargedSession.Transform([ids.Action,ids.Family,..payload],state.Entered?20:6,true)));
        }
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        Send(13,224,[.."Preview"u8.ToArray(),255,..actor,255]);
        Send(241,226,[..N(1,2),..N(70,2)]);
        Send(241,103,[..N(11,2),..N(0,2),..N(1,2),..N(0,2)]);
        Send(5,30,[3,4,1,254,254,1,254,254,1,255]);
        var stage=0;var starts=0;var reels=0;var done=false;
        byte[] fish=[..N(1234,2),1,1,1,1,1,1,1,1];
        peer.Written=frame=>
        {
            var data=RechargedSession.Transform(frame.AsSpan(2),9,false);
            if(data[1]!=62)return;
            if(data[0]==1)
            {
                starts++;Check(data.AsSpan(3).SequenceEqual((byte[])[..N(1),..N(0),..N(0)]),"native start body is constant1 and own standing coordinates");
                Check(state.Player!.Fishing is null && state.Inventory!.Entries.Count==0,"start does not predict posture or reward");
                Send(36,238,[..N(42,2),..N(0),..N(0),..N(3)]);
            }
            else if(data[0]==36)
            {
                reels++;Check(data.AsSpan(3).SequenceEqual(N(1)),"reel writes original constant byte");
                Check(state.Player!.Fishing is {Event:2} && !state.CanRepeatAttack,"dispatch reserves native reel state before awaiting reply");
                Send(2,238,[..fish,..N(2,3),..N(3,2),..N(12)]);
            }
        };
        void Update(RechargedWorldState world)
        {
            if(!world.Entered || world.Player is null || world.Skills is null || world.Inventory is null)return;
            if(stage==0)
            {
                rod=false;Check(!world.RequestSkill(11),"missing rod cannot start");rod=true;
                spot=false;Check(!world.RequestSkill(11),"nonfishing tile cannot start");spot=true;
                stage=1;Check(world.RequestSkill(11) && !world.RequestSkill(11),"one fishing start per outstanding command");return;
            }
            if(stage==1 && world.Player.Fishing is not null)
            {
                Check(world.Player is {Sitting:true,Direction:3} && !world.FishingPending,"confirmed posture and facing permit reeling");
                stage=2;Check(world.CanRepeatAttack && world.RequestAttack() && !world.RequestAttack(),"attack uses one reel while sitting");return;
            }
            if(stage!=2 || world.FishingCatch is null)return;
            Check(world.FishingCatch.Amount==2 && world.Inventory.Entries.Single().Amount==2 && world.Inventory.Weight==3,"only confirmed catch adds exact quantity and weight");
            Check(world.Player.Fishing is {Event:3,ItemId:1234,Lift:12} && !world.FishingPending,"catch starts original event and ends pending reel");
            Check(!world.RequestAttack(),"held attack cannot interrupt catch animation");
            var bag=world.Inventory;world.Apply([2,238,..fish,..N(0,3),..N(20,2),..N(0)]);
            Check(ReferenceEquals(bag,world.Inventory) && world.InventoryUnsupported,"invalid catch preserves bag and requires reconciliation");
            world.Apply([37,238,..N(42,2)]);Check(world.Player.Fishing is null && !world.FishingPending,"end clears session fishing");
            done=true;stop.Cancel();
        }
        try{await state.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},Update,stop.Token,tick:Update);}
        catch(OperationCanceledException)when(done){}
        Check(done && starts==1 && reels==1,"synthetic fishing completes with exactly one start and reel");
        Check(new WorldFishing(1,100).CurrentEvent(2199)==1 && new WorldFishing(1,100).CurrentEvent(2200)==0,"native failed reel lasts21 ticks");
        Check(new WorldFishing(3,100).CurrentEvent(3499)==3 && new WorldFishing(3,100).CurrentEvent(3500)==0,"native catch lasts34 ticks");
        return checks;
    }
}
