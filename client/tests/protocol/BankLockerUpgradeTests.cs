using Endless.Apple.Protocol;

internal static class BankLockerUpgradeTests
{
    private static byte[] N(int value,int width)=>EoWire.Number(value,width);

    internal static async Task<int> RunAsync()
        =>await Session(false)+await Session(true);

    private static async Task<int> Session(bool wrongCharge)
    {
        var checks=0;
        void Check(bool condition,string message)
        {
            if(!condition)throw new InvalidOperationException(message);
            checks++;
        }

        var world=new RechargedWorldState(42){CanBank=id=>id==16};
        using var peer=new SyntheticPeerStream();
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0459);
        void Send(byte[] body)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(body,world.Entered?20:6,true)));
        void Seed(byte action,byte family,byte[] data)
        {
            var raw=RechargedIdentifiers0459.Outgoing(action,family);
            Send([raw.Action,raw.Family,..data]);
        }
        var actor=Enumerable.Repeat((byte)1,52).ToArray();
        N(42,2).CopyTo(actor,0);actor[2]=5;actor[3]=6;N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        Seed(13,224,[.."Preview"u8.ToArray(),255,..actor,255]);
        Seed(241,226,[..N(0,2),..N(70,2),..WorldBank.Eons.ToArray(),..N(1100,4)]);
        Seed(13,220,[..N(7,2),..N(16,2),5,5,1,255]);
        Seed(5,30,[3,4,1,254,254,1,254,254,1,255]);

        var stage=0;
        var writes=0;
        var goldWrites=0;
        WorldBank? original=null;
        peer.Written=frame=>
        {
            var packet=RechargedSession.Transform(frame.AsSpan(2),9,false);
            if(packet[0]==28 && packet[1]==63)
            {
                Send([28,63,..N(1234,3),..N(500,4),..N(80,4),..N(63,3),..N(1,1),..N(12,2),..N(0,1)]);
                return;
            }
            if(packet[0]==15 && packet[1]==63)
            {
                goldWrites++;
                Check(packet.AsSpan(3).SequenceEqual([..N(1234,3),..N(2,1),..N(30,4)]),
                    "Gold withdrawal sends the banker context, currency 2 and amount");
                Check(world.BankGold==0 && world.BankCash==100,"Gold request has no optimistic wallet update");
                Send([2,63,..N(2,1),..N(30,4),..N(500,4),..N(50,4)]);
                return;
            }
            if(packet[0]!=18 || packet[1]!=65)return;
            writes++;
            Check(packet.AsSpan(3).SequenceEqual(writes==1?new byte[]{1,2}:new byte[]{2,1}),
                "upgrade sends kind and present level as raw 18/65");
            Check(world.BankCash==(writes==1?1100:500),"request does not spend Eons before the receipt");
            Send(writes==1?[18,65,..N(wrongCharge?501:500,4),..N(2,1),..N(0,1)]
                          :[18,65,..N(100,4),..N(2,1),..N(1,1)]);
        };

        void Tick(RechargedWorldState state)
        {
            if(!state.Entered)return;
            if(stage==0)
            {
                stage=1;
                Check(state.RequestBank(7),"open a current banker");
            }
            else if(stage==1 && state.Bank is {} listing)
            {
                original=listing;
                Check(listing.LockerUsedCapacity==63 && listing.LockerCapacity==2000 &&
                    listing.LockerUsedSlots==12 && listing.LockerSlots==25 && listing.LockerUpgradeCost(false)==600,
                    "opening preserves locker usage, levels and price");
                Check(listing with {LockerCapacityLevel=99,LockerSlotsLevel=18} is {} maximum &&
                    maximum.LockerUpgradeCost(false) is null && maximum.LockerUpgradeCost(true) is null,
                    "maxed upgrades have no quote");
                stage=2;
                Check(state.RequestBankLockerUpgrade(listing,false) && !state.RequestBankLockerUpgrade(listing,false),
                    "one reviewed upgrade can be pending");
            }
            else if(stage==2 && state.BankOutcome==WorldActionOutcome.Uncertain)
            {
                Check(wrongCharge && state.InventoryUnsupported && state.Bank?.LockerCapacityLevel==1,
                    "unexpected charge does not apply an upgrade or permit spending");
                stage=4;stop.Cancel();
            }
            else if(stage==2 && state.Bank is {LockerCapacityLevel:2} current)
            {
                Check(state.BankCash==500 && current.LockerCapacity==3000 &&
                    !state.RequestBankLockerUpgrade(original!,true) && !state.CanUpgradeBankLocker(current,false),
                    "confirmed capacity, stale listing rejection and affordability");
                stage=3;
                Check(state.RequestBankLockerUpgrade(current,true),"request reviewed slots purchase");
            }
            else if(stage==3 && state.Bank is {LockerSlotsLevel:1} upgraded)
            {
                Check(state.BankCash==100 && upgraded.LockerSlots==30 && upgraded.Balance==500,
                    "slot purchase only updates the confirmed slot level and wallet");
                stage=4;
                Check(state.RequestBankGoldTransfer(true,30) && !state.RequestBankGoldTransfer(true,30),
                    "one confirmed Gold withdrawal can be pending");
            }
            else if(stage==4 && state.BankGold==30)
            {
                Check(state.Bank is {GoldBalance:50,Balance:500} && state.BankCash==100,
                    "Gold receipt updates only the selected currency");
                stage=5;stop.Cancel();
            }
        }

        try {await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},Tick,stop.Token,tick:Tick);}
        catch(OperationCanceledException)when(stage==5 || wrongCharge && stage==4){}
        Check(stage==(wrongCharge?4:5) && writes==(wrongCharge?1:2) && goldWrites==(wrongCharge?0:1),"bounded locker fixture completes without replay");
        return checks;
    }
}
