using Endless.Apple.Protocol;

internal static class BarberTests
{
    internal static async Task<int> RunAsync()
    {
        int checks=0;
        void Check(bool ok,string label){if(!ok)throw new Exception(label);checks++;}
        static byte[] N(int n,int width)=>EoWire.Number(n,width);
        Check(BarberOffer.Parse([..N(64,4),..N(3,2)]) is {Styles:20,CostPerLevel:20,BaseCost:0},"short official quote");
        Check(BarberOffer.Parse([..N(64,4),..N(30,2),..N(10,2),..N(18,2)]).Price(12)==226,"level-based barber charge");
        var clock=new ManualTimeProvider();var world=new RechargedWorldState(42,timeProvider:clock){IsBarber=id=>id==16,IsCollectibleNpc=id=>id==22,NpcRemovalSoundId=id=>id==22?1:null,WorldEffectDuration=id=>id==25?1000:null};
        using var peer=new SyntheticPeerStream();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(6));
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0459);
        void Send(byte[] p)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(p,world.Entered?20:6,true)));
        void Seed(byte a,byte f,byte[] payload){var id=RechargedIdentifiers0459.Outgoing(a,f);Send([id.Action,id.Family,..payload]);}
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        Seed(13,224,[.."Preview"u8.ToArray(),255,..actor,255]);
        Seed(241,226,[..N(0,2),..N(70,2),..WorldBank.Eons.ToArray(),..N(350,4)]);
        Seed(13,220,[..N(7,2),..N(16,2),5,5,1,255,
            ..N(8,2),..N(22,2),..N(3,1),..N(2,1),1,255,..N(9,2),..N(22,2),..N(4,1),..N(2,1),1,255]);
        Seed(5,30,[3,4,1,254,254,1,254,254,1,255]);
        int stage=0,opens=0,purchases=0,collections=0;
        peer.Written=frame=>
        {
            var packet=RechargedSession.Transform(frame.AsSpan(2),9,false);
            if(packet[1]==46 && packet[0]==33)
            {
                collections++;Check(packet.AsSpan(3).SequenceEqual(N(8,2)),"collect the clicked NPC by instance");
                Send([33,46,..N(8,2),4,3,3]);
                return;
            }
            if(packet[1]!=67)return;
            if(packet[0]==28)
            {
                Check(packet.AsSpan(3).SequenceEqual(N(7,2)),"barber sends instance ID");
                opens++;Send([28,67,..N(348,4),..N(27,2),..N(140,2),..N(0,2)]);return;
            }
            Check(packet[0]==26 && packet.AsSpan(3).SequenceEqual((byte[])[8,5,..N(348,4)]),"purchase wire order");
            purchases++;clock.AdvanceTo(clock.GetTimestamp()+11000);
        };
        void Update(RechargedWorldState s)
        {
            if(stage==0 && s.Entered && s.Player is not null && s.Npcs.Count>0 && s.Inventory is not null)
            {
                stage=1;Check(s.RequestNpcCollection(9,"Cow")=="You are too far away to collect the Cow.","six tiles is too far");
                Check(s.RequestNpcCollection(8,"Cow") is null && s.RequestNpcCollection(8,"Cow") is null,"five tiles allowed, queued duplicates coalesce");
                Check(s.RequestBarber(7),"open after clicking Babs");
            }
            else if(stage==1 && s.HaircutOffer is {} offer)
            {
                Check(!s.CanBuyHaircut(offer,28,2) && !s.CanBuyHaircut(offer,2,12),"offer limits");
                stage=2;Check(s.RequestHaircut(offer,7,4) && !s.RequestHaircut(offer,7,4),"single submission");
            }
            else if(stage==2 && s.BarberStatus?.Contains("delayed")==true)
            {
                Check(!s.RequestBarber(7) && s.Inventory!.Entries.Single().Amount==350,"no replay or predicted payment");
                stage=3;Send([17,67,..N(210,4),..N(42,2),..N(2,1),..N(0,1),..N(6,1),..N(3,1)]);
            }
            else if(stage==3 && s.BarberStatus=="Haircut complete.")
            {
                Check(s.Inventory!.Entries.Single().Amount==210 && s.Player is {HairStyle:6,HairColor:3},"server wallet and appearance override local selection");
                s.DesktopActorTiming=true;
                stage=4;Send([17,50,..N(42,2),..N(4,1),2,..N(18,1)]);
                Send([17,50,..N(42,2),..N(1,1),1,..N(1,1),..Enumerable.Range(1,9).SelectMany(i=>N(i,2))]);
            }
            else if(stage==4 && s.Player?.Equipment.LastOrDefault()==9)
            {
                Check(s.Player is {Skin:15,Mounted:true,HairStyle:6} && s.Player.Equipment.SequenceEqual(Enumerable.Range(1,9)),"incremental world appearance preserves other actor state");
                Check(s.Npcs.All(n=>n.Id!=8) && s.Npcs.Any(n=>n.Id==9),"collection receipt removes only the matched NPC");
                Check(s.TakeWorldEffectSoundCues() is [{Id:1,Bank:WorldSoundBank.Npc},{Id:2,Bank:WorldSoundBank.Npc},{Id:12,Bank:WorldSoundBank.Client}],
                    "collection and appearance receipts queue the two NPC cues and one original client sound");
                stage=52;Send([12,46,..N(7,2),..N(3,1)]);
            }
            else if(stage==52 && s.Npcs.Single(n=>n.Id==7).Direction==3)
            {
                Check(s.Npcs.Single(n=>n.Id==7) is {X:4,Y:4,AttackStartedMilliseconds:null},
                    "facing packet turns the NPC in place without an attack");
                stage=51;Send([231,46,..N(7,2),..N(2,1),..N(1,1)]);
            }
            else if(stage==51)
            {
                var first=RechargedWorldState.ActorTickDeadline(s.NowMilliseconds,300);
                Check(!s.TickNpcImpacts(first-1),"NPC impact waits for its third actor tick");
                Check(s.TickNpcImpacts(first) && s.NpcImpactUntil==first+40,"NPC impact moves the next viewport paint");
                Check(s.TakeWorldEffectSoundCues() is [{Id:70,Bank:WorldSoundBank.Client}],"NPC impact plays the original client cue");
                Check(!s.TickNpcImpacts(first+299) && s.TickNpcImpacts(first+300),"NPC impact repeats once at the next three-tick boundary");
                Check(!s.TickNpcImpacts(first+600),"completed impact cannot pulse again");
                s.TakeWorldEffectSoundCues();
                stage=5;Send([8,46,..N(7,2),..N(150,1),..N(0,1),..N(9,2),..N(59,1),..N(13,1)]);
            }
            else if(stage==5 && s.Npcs.Any(n=>n.Id==9 && n.HealthPercent==59))
            {
                Check(s.Npcs.Single(n=>n.Id==7) is {HealthPercent:100,Hits.Count:0,HealthBarUntilMilliseconds:not null},
                    "health-only receipt clamps meter without drawing a miss");
                Check(s.Npcs.Single(n=>n.Id==9).Hits.Single() is {Damage:13,AttackerId:null},"unnamed NPC hit carries damage independently of meter");
                stage=6;Send([22,46,..N(7,2),..N(7,2),..N(1234,2)]);
            }
            else if(stage==6 && s.Npcs.Any(n=>n.Id==7 && n.DiedMilliseconds is not null && n.UncreditedDeath))
            {
                Check(s.Npcs.Any(n=>n.Id==9 && n.DiedMilliseconds is null),"instance death only affects the supplied live NPC");
                stage=7;Send([35,46,..N(22,2)]);
            }
            else if(stage==7 && s.Npcs.Any(n=>n.Id==9 && n.DiedMilliseconds is not null))
            {
                Check(s.Npcs.All(n=>n.DiedMilliseconds is not null && n.UncreditedDeath),"definition death affects other instances of that definition");
                stage=80;Send([21,24,..N(42,2)]);
            }
            else if(stage==80 && s.Player is {VisibilityChanging:true})
            {
                var deadline=RechargedWorldState.ActorTickDeadline(s.NowMilliseconds,900);
                Check(s.PlayerEffects.Any(effect=>effect is {PlayerId:42,EffectId:25}),"hide starts its original attached visual effect");
                Check(!s.TickPlayerVisibility(deadline-1) && s.Player is {Invisible:false},
                    "hide waits for the ninth actor tick");
                Check(s.TickPlayerVisibility(deadline) && s.Player is {Invisible:true,VisibilityChanging:false},
                    "authorized hide receipt preserves the actor and marks it invisible");
                stage=81;Send([17,24,..N(42,2)]);
            }
            else if(stage==81 && s.Player is {VisibilityChanging:true})
            {
                var deadline=RechargedWorldState.ActorTickDeadline(s.NowMilliseconds,200);
                Check(!s.TickPlayerVisibility(deadline-1) && s.Player is {Invisible:true},"reveal holds the flag for two actor ticks");
                Check(s.TickPlayerVisibility(deadline) && s.Player is {Invisible:false,VisibilityChanging:false},
                    "confirmed reveal restores the original body without replacing the actor");
                stage=82;Send([231,50,..N(42,2),..N(5,1),..N(4,1),..N(3,1)]);
            }
            else if(stage==82 && s.Player is {X:5,Y:4,Direction:3,PositionRevision:>0,Invisible:false})
            {
                Check(s.MovementCorrectionRevision>0 && !s.MovePending,"authoritative reposition clears the previous movement intent");
                stage=8;stop.Cancel();
            }
        }
        try{await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42,AdministrativeRank=4},Update,stop.Token,tick:Update);}
        catch(OperationCanceledException)when(stage==8){}
        Check(stage==8 && opens==1 && purchases==1 && collections==1,"barber session completes exactly once");return checks;
    }
}
