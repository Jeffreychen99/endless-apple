using Endless.Apple.Protocol;

internal static class DesktopLoadoutTests
{
    internal static async Task<int> RunAsync()
    {
        var checks=0;
        void Check(bool value,string reason){if(!value)throw new InvalidOperationException(reason);checks++;}
        foreach(var incomplete in new[]{false,true})
        {
            const int owner=42;
            var world=new RechargedWorldState(owner);
            var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,RechargedWireVersion.Current0459);
            using var peer=new SyntheticPeerStream();
            using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(6));
            byte[] N(int value,int width)=>EoWire.Number(value,width);
            void Send(byte[] packet)
            {
                var ids=RechargedIdentifiers0459.Outgoing(packet[0],packet[1]);
                packet[0]=ids.Action;packet[1]=ids.Family;
                peer.Receive(EoWire.Frame(RechargedSession.Transform(packet,world.Entered?20:6,true)));
            }
            var actor=Enumerable.Repeat((byte)1,52).ToArray();
            N(owner,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
            var gear=Enumerable.Repeat((byte)1,230).ToArray();
            N(55,2).CopyTo(gear,150);
            var profile=Enumerable.Repeat((byte)1,301).ToArray();
            N(owner,2).CopyTo(profile,0);gear.CopyTo(profile,70);
            Send([13,224,.."Preview"u8.ToArray(),255,..actor,255]);
            Send([241,226,..N(0,2),..N(100,2)]);
            Send([241,227,..N(0,1),..gear]);
            Send([2,227,.."Preview"u8.ToArray(),..Enumerable.Repeat((byte)255,8),..profile]);
            Send([5,30,3,4,1,254,254,1,254,254,1,255]);
            int writes=0;bool started=false,done=false;
            peer.Written=frame=>
            {
                var body=RechargedSession.Transform(frame.AsSpan(2),9,false);
                if(body[0]!=31 || body[1]!=53)return;
                writes++;
                Check(body.AsSpan(3).SequenceEqual((byte[])[..N(owner,2),..N(1,1),..N(1,1)]),"official wire request must identify owner, second loadout and full contents");
                var items=Enumerable.Repeat((byte)1,150).ToArray();N(77,2).CopyTo(items,0);
                Send([40,227,..N(owner+1,2),..N(1,1),..items]);
                Send([40,227,..N(owner,2),..N(1,1),..(incomplete?items[..10]:items)]);
            };
            void Update(RechargedWorldState s)
            {
                if(!s.Entered)return;
                if(!started)
                {
                    started=true;
                    Check(s.RequestLoadout(1),"own active paperdoll must accept a switch");
                    Check(!s.RequestLoadout(1),"pending switch must block a duplicate");
                }
                if(s.LoadoutPending || writes==0)return;
                Check(writes==1,"single submission");
                if(incomplete)Check(s.Equipment is null && s.Paperdoll is null,"partial gear must invalidate both cached equipment views");
                else Check(s.Equipment?.Mode==1 && s.Equipment.ItemId(EquipmentSlot.Weapon)==77 &&
                    s.Equipment.ItemId(EquipmentSlot.CosmeticArmor)==55 && s.Paperdoll?.Equipment==s.Equipment,"confirmed loadout replaces only ordinary slots");
                done=true;stop.Cancel();
            }
            try{await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=owner},Update,stop.Token,tick:Update);}
            catch(OperationCanceledException)when(done){}
            Check(done,"loadout completed");
        }
        return checks;
    }
}
