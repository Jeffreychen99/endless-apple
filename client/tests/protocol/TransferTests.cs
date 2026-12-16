using System.Threading.Channels;
using Endless.Apple.Protocol;

internal static class TransferTests
{
    private static byte[] N(int n,int width)=>EoWire.Number(n,width);
    private static ItemDescriptor Item(int variant=0)=>ItemDescriptor.Parse([..N(2,2),..N(variant,1),1,1,1,1,1,1,1]);
    private static byte[] Appearance(int id,string name)
    {
        var a=Enumerable.Repeat((byte)1,52).ToArray();N(id,2).CopyTo(a,0);N(id==42?4:5,1).CopyTo(a,2);N(5,1).CopyTo(a,3);
        N(100,3).CopyTo(a,18);N(100,3).CopyTo(a,21);
        return [13,224,..System.Text.Encoding.ASCII.GetBytes(name),255,..a,255];
    }
    private static byte[] Bag(int a=10,int b=3)=>[241,226,..N(20,2),..N(70,2),..Item().ToArray(),..N(a,4),..Item(1).ToArray(),..N(b,4)];
    private static byte[] Open()=>[36,236,..N(42,2),.."Preview"u8.ToArray(),255,..N(43,2),.."Visitor"u8.ToArray(),255,..N(10,2)];
    private static byte[] Offers(int partner=1,bool complete=false)=>[complete?(byte)35:(byte)2,236,..N(42,2),..Item().ToArray(),..N(2,4),255,..N(43,2),..Item(1).ToArray(),..N(partner,4),255];
    private static byte[] Drop(int amount=2,int remaining=8,ItemDescriptor? item=null,int x=4,int y=5)=>[44,100,..(item??Item()).ToArray(),..N(amount,4),..N(remaining,4),..N(81,2),..N(x,1),..N(y,1),..N(18,2),..N(70,2)];
    private static RechargedSession Session(RechargedWireVersion version=RechargedWireVersion.Legacy0457)
        =>new([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,version);
    public static async Task<int> RunAsync()
    {
        var checks=0;
        void Check(bool value,string why){if(!value)throw new Exception(why);checks++;}
        var decoded=WorldItemDrop.Parse(Drop());
        Check(decoded.Amount==2 && decoded.Remaining==8 && decoded.GroundId==81 && decoded.X==4 && decoded.Y==5 && decoded.Weight==18,"Own drop field order");
        for(var i=0;i<28;i++)
        {try{WorldItemDrop.Parse(Drop().AsSpan(0,i));throw new Exception("Truncated own drop accepted");}catch(InvalidDataException){checks++;}}
        foreach(var version in new[]{RechargedWireVersion.Legacy0457,RechargedWireVersion.Current0458})
        {
            var raw=RechargedSession.Transform(Session(version).DropItem(Item(1),7,4,5).AsSpan(2),9,false);
            Check(raw[0]==(version==RechargedWireVersion.Legacy0457?44:37) && raw[1]==(version==RechargedWireVersion.Legacy0457?100:13),"Drop wire identifiers");
            Check(raw.AsSpan(3).SequenceEqual([..Item(1).ToArray(),..N(7,3),..N(4,1),..N(5,1)]),"Drop descriptor/three-byte quantity/coordinates");
        }
        foreach(var amount in new[]{0,-1,16194277})
        {try{Session().DropItem(Item(),amount,4,5);throw new Exception("Invalid drop quantity accepted");}catch(ArgumentOutOfRangeException){checks++;}}
        checks+=await TradeFlow();
        checks+=await TradeFlow(acknowledgedOnly:true);
        checks+=await TradeFlow(snapshotFirst:true);
        checks+=await TradeFlow(beforeOpenUpdate:true);
        var unsolicited=new RechargedWorldState(42);unsolicited.Apply(Bag());unsolicited.Apply(Open());unsolicited.Apply(Offers());
        var original=unsolicited.Inventory;unsolicited.Apply(Offers(1,true));
        Check(unsolicited.TradeUnconfirmed && unsolicited.InventoryUnsupported && ReferenceEquals(original,unsolicited.Inventory),"Completion without current final consent mutated inventory");
        foreach(var mode in new[]{"success","adjacent","last","snapshot-first","wrong-identity","wrong-count","malformed","refused","bad-refusal","truncated-refusal","refused-overweight","stale","silent","map-blocked","map-changed"})checks+=await DropFlow(mode);
        foreach(var mode in new[]{"success","last","snapshot-first","wrong-identity","wrong-count","malformed","stale","silent"})checks+=await DiscardFlow(mode);
        foreach(var version in new[]{RechargedWireVersion.Legacy0457,RechargedWireVersion.Current0458,RechargedWireVersion.Current0459})
        {
            var raw=RechargedSession.Transform(Session(version).DiscardItem(Item(1),7).AsSpan(2),9,false);
            Check(raw[0]==(version==RechargedWireVersion.Legacy0457?45:version==RechargedWireVersion.Current0458?38:35)
                && raw[1]==(version==RechargedWireVersion.Legacy0457?100:version==RechargedWireVersion.Current0458?13:14),"discard wire identifiers");
            Check(raw.AsSpan(3).SequenceEqual([..Item(1).ToArray(),..N(7,3)]),"discard uses full variant and three-byte amount");
        }
        for(var i=0;i<23;i++)
        {try{WorldItemDiscard.Parse(Discard().AsSpan(0,i));throw new Exception("Truncated discard accepted");}catch(InvalidDataException){checks++;}}
        checks+=await TradeCancellation();
        return checks;
    }
    private static async Task<int> TradeFlow(bool acknowledgedOnly=false,bool snapshotFirst=false,bool beforeOpenUpdate=false)
    {
        var checks=0;void Check(bool value,string why){if(!value)throw new Exception("Trade: "+why);checks++;}
        var world=new RechargedWorldState(42);var session=Session();using var peer=new Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(13));
        void Send(byte[] b)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(b,world.Entered?20:6,true)));
        Send(Appearance(42,"Preview"));Send(Appearance(43,"Visitor"));Send(Bag());Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var baseline=beforeOpenUpdate?8:10;
        var phase=0;var partnerAmount=1;var reviewed=-1;var done=false;var offersSent=0;var finals=0;
        peer.Written=bytes=>
        {
            var b=RechargedSession.Transform(bytes.AsSpan(2),9,false);
            if(b[1]!=236)return;
            if(b[0]==1)
            {Check(b.AsSpan(3).SequenceEqual([(byte)139,..N(43,2)]),"request identity");if(beforeOpenUpdate)Send(Bag(baseline));Send(Open());}
            else if(b[0]==17)
            {
                offersSent++;Check(b.AsSpan(3,10).SequenceEqual(Item().ToArray()) && EoWire.Number(b.AsSpan(13,4))==2,"exact offer identity/count");
                Check(world.Inventory!.Entries.First(e=>e.Descriptor==Item()).Amount==baseline,"offering removed an item before completion");Send(Offers());
            }
            else if(b[0]==22)
            {
                var stage=EoWire.Number(b.AsSpan(3,1));
                if(stage==1){Send([46,236,2]);Send([22,236,..N(43,2),2]);}
                else if(stage==2)
                {finals++;Check(phase==6,"final confirmation skipped a fresh review");Send([46,236,3]);if(!acknowledgedOnly){if(snapshotFirst)Send(Bag(baseline-2,5));Send(Offers(partnerAmount,true));}}
            }
        };
        try
        {
            await world.RunAsync(peer,session,new RechargedWelcome(1,15,0,0,164){SessionId=42},w=>
            {
                if(!w.Entered || w.Inventory is null)return;
                if(phase==0)
                {
                    phase=1;Check(!w.RequestTrade(42) && !w.RequestTrade(99),"self/unseen trade admitted");Check(w.RequestTrade(43),"request refused");
                    Check(!w.RequestTrade(43) && !w.RequestDrop(Item(),1) && !w.RequestMove(0),"trade invitation did not isolate input/mutations");return;
                }
                if(phase==1 && w.Trade.Active)
                {
                    phase=2;Check(w.Trade.PartnerOffer?.PlayerId==43,"partner mismatch");
                    Check(w.RequestTradeOffer(Item(),2) && !w.RequestTradeOffer(Item(),2),"single-flight offer");return;
                }
                if(phase==2 && w.Trade.OwnOffer?.Items.Count==1 && !w.TradePending)
                {
                    phase=3;Check(!w.CanOfferTrade(Item(),1),"duplicate stack offer admitted");
                    Check(!w.RequestTradeAgreement(2,w.Trade.Revision),"final agreement before first stage");
                    Check(w.RequestTradeAgreement(1,w.Trade.Revision),"first acceptance refused");return;
                }
                if(phase==3 && w.Trade.OwnAgreement==1 && w.Trade.PartnerAgreement==1)
                {
                    reviewed=w.Trade.Revision;Check(w.CanAgreeTrade(2,reviewed),"both accepted cannot review");phase=4;partnerAmount=2;Send(Offers(partnerAmount));return;
                }
                if(phase==4 && w.Trade.Revision!=reviewed)
                {
                    Check(w.Trade.OwnAgreement==0 && w.Trade.PartnerAgreement==0 && !w.RequestTradeAgreement(2,reviewed),"changed offer kept old consent");
                    phase=5;Check(w.RequestTradeAgreement(1,w.Trade.Revision),"fresh acceptance refused");return;
                }
                if(phase==5 && w.Trade.OwnAgreement==1 && w.Trade.PartnerAgreement==1)
                {phase=6;Check(w.RequestTradeAgreement(2,w.Trade.Revision),"reviewed confirmation refused");return;}
                if(phase==6 && acknowledgedOnly && w.TradeUnconfirmed)
                {Check(w.InventoryUnsupported && w.Inventory.Entries.First(e=>e.Descriptor==Item()).Amount==baseline && !w.CanDrop(Item(),1),"Final acknowledgement without completion unlocked inventory");w.DismissTradeStatus();Check(!w.TradeVisible && w.TradeUnconfirmed,"Unconfirmed close silently reconciled trade");w.Apply(Bag(baseline,3));Check(w.InventoryUnsupported && !w.CanDrop(Item(),1),"a full bag cannot confirm an unfinished trade");done=true;stop.Cancel();return;}
                if(phase==6 && w.Trade.Completed)
                {
                    Check(!w.TradeBusy && offersSent==1 && finals==1,"trade lifecycle did not settle once");
                    Check(w.Inventory.Entries.First(e=>e.Descriptor==Item()).Amount==baseline-2 && w.Inventory.Entries.First(e=>e.Descriptor==Item(1)).Amount==5,"variant-preserving exchange reconciliation");
                    Check(w.Inventory.WeightConfirmed==snapshotFirst,"completion invented a weight or lost an authoritative refresh");
                    var before=w.Inventory;Check(!w.Apply(Offers(2,true)) && ReferenceEquals(before,w.Inventory),"duplicate completion reapplied deltas");
                    w.Apply(Bag(baseline-2,5));Check(w.Inventory.WeightConfirmed,"inventory snapshot did not restore known weight");done=true;stop.Cancel();
                }
            },stop.Token);
        }
        catch(OperationCanceledException) when(done){}
        catch(OperationCanceledException e){throw new Exception($"Trade stalled at phase {phase}; entered={world.Entered}, active={world.Trade.Active}, own={world.Trade.OwnAgreement}, partner={world.Trade.PartnerAgreement}, pending={world.TradePending}, inventory={world.Inventory is not null}, unsupported={world.InventoryUnsupported}, status={world.TradeStatus}",e);}
        Check(done,"fixture did not finish");return checks;
    }
    private static async Task<int> DropFlow(string mode)
    {
        var checks=0;void Check(bool value,string why){if(!value)throw new Exception("Drop "+mode+": "+why);checks++;}
        var world=new RechargedWorldState(42);var session=Session();using var peer=new Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(13));
        void Send(byte[] b)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(b,world.Entered?20:6,true)));
        Send(Appearance(42,"Preview"));Send(Appearance(43,"Visitor"));Send(Bag());Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var requested=false;var sent=0;var done=false;var amount=mode=="last"?10:2;
        var blockedMap=mode=="map-blocked";world.MapBlocksGroundDrops=()=>blockedMap;
        peer.Written=bytes=>
        {
            var b=RechargedSession.Transform(bytes.AsSpan(2),9,false);if(b[0]!=44 || b[1]!=100)return;
            sent++;Check(b.Length==18 && b.AsSpan(3,10).SequenceEqual(Item().ToArray()) && EoWire.Number(b.AsSpan(13,3))==amount,"outbound exact identity/quantity");
            Check(EoWire.Number(b.AsSpan(16,1))==(mode=="adjacent"?5:4) && EoWire.Number(b.AsSpan(17,1))==5,"exact requested drop destination");
            Check(world.Inventory!.Entries.First(e=>e.Descriptor==Item()).Amount==10 && world.GroundItems.Count==0,"drop predicted inventory/ground");
            if(mode=="silent")return;
            if(mode=="refused"){Send([31,100,1]);return;}
            if(mode=="bad-refusal"){Send([31,100,255]);return;}
            if(mode=="truncated-refusal"){Send([31,100,..N(7,1)]);return;}
            if(mode=="refused-overweight"){Send([31,100,..N(7,1),..N(Item().ItemId,2)]);return;}
            if(mode=="snapshot-first")Send([30,100,..Item().ToArray(),..N(8,4),..N(18,2)]);
            if(mode=="wrong-identity"){Check(!world.Apply(Drop(item:Item(1))) && world.DropPending,"other variant released drop");}
            var reply=Drop(amount,10-amount,x:mode=="adjacent"?5:4);
            if(mode=="wrong-count")reply=Drop(3,7);
            if(mode=="malformed")reply=reply[..^1];
            Send(reply);
        };
        try
        {
            await world.RunAsync(peer,session,new RechargedWelcome(1,15,0,0,164){SessionId=42},w=>
            {
                if(!w.Entered || w.Inventory is null)return;
                if(!requested)
                {
                    requested=true;Check(!w.RequestDrop(Item(),0) && !w.RequestDrop(Item(),11),"unowned quantity admitted");
                    if(mode=="map-blocked")
                    {
                        Check(!w.RequestDrop(Item(),amount) && !w.DropPending && sent==0 &&
                            w.DropStatus?.Contains("on this map",StringComparison.Ordinal)==true,"restricted map did not explain local refusal");
                        done=true;stop.Cancel();return;
                    }
                    Check(!w.RequestDrop(Item(),amount,6,5) && !w.RequestDrop(Item(),amount,-1,5),"distant/out-of-map target admitted");
                    Check(mode=="adjacent"?w.RequestDrop(Item(),amount,5,5):w.RequestDrop(Item(),amount),"request refused");
                    if(mode=="map-changed")blockedMap=true;
                    Check(!w.RequestDrop(Item(),1) && !w.RequestTrade(43) && !w.RequestPickup(81),"overlapping mutation admitted");
                    if(mode=="stale")w.Apply(Bag(9));return;
                }
                if(w.DropPending)return;
                if(mode is "malformed" or "wrong-count" or "silent" or "bad-refusal" or "truncated-refusal")
                    Check(w.InventoryUnsupported && w.GroundItems.Count==0 && w.Inventory.Entries.First(e=>e.Descriptor==Item()).Amount==10 && !w.RequestDrop(Item(),1),"ambiguous drop did not preserve/lock inventory");
                else if(mode is "refused" or "refused-overweight")Check(!w.InventoryUnsupported && w.GroundItems.Count==0 && w.Inventory.Entries.First(e=>e.Descriptor==Item()).Amount==10,"refusal changed inventory");
                else if(mode=="map-changed")
                    Check(sent==0 && !w.InventoryUnsupported && w.Inventory.Entries.First(e=>e.Descriptor==Item()).Amount==10 &&
                        w.DropStatus?.Contains("on this map",StringComparison.Ordinal)==true,"restricted map change wrote a stale drop");
                else if(mode=="stale")Check(sent==0 && w.Inventory.Entries.First(e=>e.Descriptor==Item()).Amount==9 && !w.InventoryUnsupported,"stale queued drop sent");
                else
                {
                    Check(w.Inventory.Entries.FirstOrDefault(e=>e.Descriptor==Item())?.Amount==(amount==10?null:8),"confirmed remaining amount");
                    Check(w.Inventory.Entries.First(e=>e.Descriptor==Item(1)).Amount==3 && w.GroundItems.Single().Amount==amount && w.Inventory.Weight==18,"drop changed other variant or omitted ground/weight");
                    var before=w.Inventory;Check(!w.Apply(Drop(amount,10-amount)) && ReferenceEquals(before,w.Inventory),"duplicate drop reapplied");
                }
                Check(sent==(mode is "stale" or "map-changed"?0:1),"drop was duplicated/retried");done=true;stop.Cancel();
            },stop.Token);
        }
        catch(OperationCanceledException) when(done){}
        Check(done,"fixture did not finish");return checks;
    }
    private static byte[] Discard(int amount=2,int remaining=8,ItemDescriptor? item=null)
        =>[45,100,..(item??Item()).ToArray(),..N(amount,3),..N(remaining,4),..N(18,2),..N(70,2)];
    private static async Task<int> DiscardFlow(string mode)
    {
        var checks=0;void Check(bool value,string why){if(!value)throw new Exception("Discard "+mode+": "+why);checks++;}
        var world=new RechargedWorldState(42);var session=Session();using var peer=new Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(13));
        void Send(byte[] b)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(b,world.Entered?20:6,true)));
        Send(Appearance(42,"Preview"));Send(Bag());Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var requested=false;var sent=0;var done=false;var amount=mode=="last"?10:2;
        peer.Written=bytes=>
        {
            var b=RechargedSession.Transform(bytes.AsSpan(2),9,false);if(b[0]!=45 || b[1]!=100)return;
            sent++;Check(b.Length==16 && b.AsSpan(3,10).SequenceEqual(Item().ToArray()) && EoWire.Number(b.AsSpan(13,3))==amount,"outbound consent");
            Check(world.Inventory!.Entries.First(e=>e.Descriptor==Item()).Amount==10,"discard predicted inventory removal");
            if(mode=="silent")return;
            if(mode=="snapshot-first")Send([30,100,..Item().ToArray(),..N(8,4),..N(18,2)]);
            if(mode=="wrong-identity")Check(!world.Apply(Discard(item:Item(1))) && world.DiscardPending,"another roll released consent");
            var reply=mode=="wrong-count"?Discard(3,7):Discard(amount,10-amount);
            Send(mode=="malformed"?reply[..^1]:reply);
        };
        try
        {
            await world.RunAsync(peer,session,new RechargedWelcome(1,15,0,0,164){SessionId=42},w=>
            {
                if(!w.Entered || w.Inventory is null)return;
                if(!requested)
                {
                    requested=true;Check(!w.RequestDiscard(Item(),0) && !w.RequestDiscard(Item(),11),"invalid amount admitted");
                    var currency=ItemDescriptor.Parse([..N(1,2),1,1,1,1,1,1,1,1]);
                    Check(!w.RequestDiscard(currency,1),"currency admitted");
                    Check(w.RequestDiscard(Item(),amount),"request refused");
                    Check(!w.RequestDiscard(Item(),1) && !w.RequestDrop(Item(),1) && !w.RequestPickup(81),"overlapping mutation admitted");
                    if(mode=="stale")w.Apply(Bag(9));return;
                }
                if(w.DiscardPending)return;
                if(mode is "malformed" or "wrong-count" or "silent")
                    Check(w.InventoryUnsupported && w.Inventory.Entries.First(e=>e.Descriptor==Item()).Amount==10 && !w.RequestDiscard(Item(),1),"uncertainty did not lock inventory");
                else if(mode=="stale")Check(sent==0 && !w.InventoryUnsupported && w.Inventory.Entries.First(e=>e.Descriptor==Item()).Amount==9,"stale consent was dispatched");
                else
                {
                    Check(w.ConfirmedDiscard?.Amount==amount && w.Inventory.Entries.FirstOrDefault(e=>e.Descriptor==Item())?.Amount==(amount==10?null:8),"remaining count mismatch");
                    Check(w.Inventory.Entries.First(e=>e.Descriptor==Item(1)).Amount==3 && w.GroundItems.Count==0,"discard altered another roll or created a drop");
                    var before=w.Inventory;Check(!w.Apply(Discard(amount,10-amount)) && ReferenceEquals(before,w.Inventory),"duplicate receipt mutated inventory");
                }
                Check(sent==(mode=="stale"?0:1),"discard was retried");done=true;stop.Cancel();
            },stop.Token);
        }
        catch(OperationCanceledException) when(done){}
        Check(done,"fixture did not finish");return checks;
    }
    private static async Task<int> TradeCancellation()
    {
        var checks=0;void Check(bool value,string why){if(!value)throw new Exception("Cancel: "+why);checks++;}
        var world=new RechargedWorldState(42);var session=Session();using var peer=new Peer();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(4));
        void Send(byte[] b)=>peer.Receive(EoWire.Frame(RechargedSession.Transform(b,world.Entered?20:6,true)));
        Send(Appearance(42,"Preview"));Send(Appearance(43,"Visitor"));Send(Bag());Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var phase=0;var done=false;
        peer.Written=bytes=>
        {var b=RechargedSession.Transform(bytes.AsSpan(2),9,false);if(b[1]!=236)return;if(b[0]==3)Send(Open());if(b[0]==37)Send([37,236,..N(43,2)]);};
        try
        {
            await world.RunAsync(peer,session,new RechargedWelcome(1,15,0,0,164){SessionId=42},w=>
            {
                if(!w.Entered || w.Inventory is null)return;
                if(phase==0)
                {
                    phase=1;w.Apply([1,236,139,..N(43,2),.."Visitor"u8.ToArray()]);
                    Check(!w.AcceptTradeInvitation(99),"wrong invitation accepted");Check(w.AcceptTradeInvitation(43),"invitation not accepted");return;
                }
                if(phase==1 && w.Trade.Active)
                {
                    phase=2;Check(!w.Apply([37,236,..N(99,2)]) && w.Trade.Active,"unrelated close canceled trade");
                    Check(w.RequestTradeOffer(Item(),1),"offer could not queue before cancellation");
                    Check(w.CancelTrade() && !w.CancelTrade(),"cancel not single-flight");return;
                }
                if(phase==2 && !w.Trade.Active && !w.TradePending)
                {Check(w.Inventory.Entries.First(e=>e.Descriptor==Item()).Amount==10 && !w.InventoryUnsupported,"cancellation changed bag");done=true;stop.Cancel();}
            },stop.Token);
        }
        catch(OperationCanceledException) when(done){}
        Check(done,"cancel fixture did not finish");return checks;
    }
    private sealed class Peer:Stream
    {
        private readonly Channel<byte> bytes=Channel.CreateUnbounded<byte>();
        public Action<byte[]>? Written;
        public void Receive(byte[] data){foreach(var b in data)bytes.Writer.TryWrite(b);}
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken token=default)
        {if(buffer.IsEmpty)return 0;var value=await bytes.Reader.ReadAsync(token);buffer.Span[0]=value;return 1;}
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer,CancellationToken token=default)
        {token.ThrowIfCancellationRequested();Written?.Invoke(buffer.ToArray());return ValueTask.CompletedTask;}
        public override bool CanRead=>true;public override bool CanSeek=>false;public override bool CanWrite=>true;
        public override long Length=>throw new NotSupportedException();public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
        public override void Flush(){}public override int Read(byte[] b,int o,int c)=>throw new NotSupportedException();public override void Write(byte[] b,int o,int c)=>throw new NotSupportedException();
        public override long Seek(long o,SeekOrigin s)=>throw new NotSupportedException();public override void SetLength(long n)=>throw new NotSupportedException();
    }
}
