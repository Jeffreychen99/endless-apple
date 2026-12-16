using Endless.Apple.Protocol;
using Endless.Apple.Playtest;

internal static class AuctionSellingTests
{
    private static byte[] N(int v,int width=1)=>EoWire.Number(v,width);
    private static byte[] Item(int id)=>[..N(id,2),1,1,1,1,1,1,1,1];
    private static byte[] Row(int id=700,int price=125)=>[..N(id,4),..Item(268),..N(20),..N(price,4),..N(0,4),.."Preview"u8.ToArray(),255];
    public static async Task<int> RunAsync()
    {
        var checks=0;
        var unnamed=Row();unnamed=[..unnamed[..23],255];
        try{WorldAuctionSnapshot.Parse(unnamed);throw new Exception("Public listing accepted absent seller identity.");}catch(InvalidDataException){checks++;}
        if(WorldAuctionSnapshot.Parse(unnamed,ownListings:true).Listings.Single().Seller!="")throw new Exception("Own listing fabricated a seller name.");checks++;
        foreach(var version in new[]{RechargedWireVersion.Current0458,RechargedWireVersion.Current0459})
            foreach(var mode in new[]{"cache-expiry","cache-notice","partial","success","combat-listing","stale-then-current","inventory-first","sale-throttle","silent","read-timeout","missing","wrong-price","no-inventory","stale-inventory","malformed","server-refusal","create-throttle","empty-seller"})
                if(mode!="cache-notice" || version==RechargedWireVersion.Current0459)checks+=await Run(version,mode);
        foreach(var mode in new[]{"delist-throttle","collect-throttle","delist-first","delist-last","delist-missing","delist-retained","collect-fast","collect-fast-missing","collect-fast-mismatch","collect-fast-retained","collect-fast-cancel","collect-fast-recovery","collect-batch","collect-first","collect-last","collect-net","collect-missing","collect-retained","collect-mismatch"})
            checks+=await Run(RechargedWireVersion.Current0459,mode);
        foreach(var mode in new[]{"list-batch","list-batch-refusal","list-batch-cancel","list-batch-timeout"})
            checks+=await Run(RechargedWireVersion.Current0459,mode);
        return checks;
    }
    private static async Task<int> Run(RechargedWireVersion version,string mode)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception($"Auction selling {version}/{mode}: {why}");checks++;}
        var listingBatch=mode.StartsWith("list-batch");
        var fast=mode.StartsWith("collect-fast");var cache=mode.StartsWith("cache-");
        var delist=mode.StartsWith("delist");var collect=mode.StartsWith("collect");int opened=0;
        var clock=new ManualTimeProvider();var world=new RechargedWorldState(42,timeProvider:clock,equipmentType:id=>id==268?19:null){AuctionLotSize=id=>id==268?20:null};
        var session=new RechargedSession([255,255,2,8,9,7,254,8,254,43,254,2,254,254,4],123,version);
        using var peer=new SyntheticPeerStream();using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(8));
        (byte Action,byte Family) Ids(byte a,byte f)=>version==RechargedWireVersion.Current0459?RechargedIdentifiers0459.Outgoing(a,f):RechargedIdentifiers.Outgoing(a,f);
        void Send(byte[] packet){var ids=Ids(packet[0],packet[1]);packet[0]=ids.Action;packet[1]=ids.Family;peer.Receive(EoWire.Frame(RechargedSession.Transform(packet,world.Entered?20:6,true)));}
        var actor=Enumerable.Repeat((byte)1,52).ToArray();N(42,2).CopyTo(actor,0);N(100,3).CopyTo(actor,18);N(100,3).CopyTo(actor,21);
        byte[] Inventory(int count)=>[241,226,..N(1,2),..N(100,2),..Item(1),..N(1000,4),..Item(268),..N(count,4)];
        Send([13,224,.."Preview"u8.ToArray(),255,..actor,255]);Send(Inventory(mode=="partial"?8:40));Send([5,30,3,4,1,254,254,1,254,254,1,255]);
        var reads=0;var sales=0;var attacksDuringSale=0;var stage=0;var done=false;
        WorldAuctionSnapshot? sellerBaseline=null;
        string? batchReply=null;
        var marketMap=new Endless.Apple.World.WorldMap("Market test",10,10,0,
            Enumerable.Range(0,14).Select(_=>(IReadOnlyList<Endless.Apple.World.MapTile>)Array.Empty<Endless.Apple.World.MapTile>()).ToArray());
        var marketController=new PlaytestController(new Endless.Apple.World.ItemCatalog(),new Endless.Apple.World.NpcCatalog(),line=>
        {
            using var json=System.Text.Json.JsonDocument.Parse(line);
            if(json.RootElement.TryGetProperty("id",out var id) && id.GetInt64()==2)
                batchReply=json.RootElement.GetProperty("status").GetString();
        },()=>stop.Cancel());
        peer.Written=frame=>
        {
            var body=RechargedSession.Transform(frame.AsSpan(2),9,false);
            if((body[0],body[1])==Ids(35,102) && world.AuctionSalePending)attacksDuringSale++;
            if((body[0],body[1])==Ids(17,54))
            {
                sales++;Check(body.Length==17 && body.AsSpan(3,10).SequenceEqual(Item(268)) && EoWire.Number(body.AsSpan(13,4))==125,"descriptor and total price; no invented quantity field");
                if(listingBatch)
                {
                    Check(world.OwnAuctions?.Listings.Count==sales && world.Inventory!.Entries.Single(e=>e.ItemId==268).Amount==60-20*sales,
                        "each lot starts from the last confirmed listings and inventory");
                    if(sales==2 && mode=="list-batch-refusal")Send([31,54,..N(6),..N(2,4)]);
                    else if(!(sales==2 && mode=="list-batch-timeout"))Send([30,100,..Item(268),..N(40-20*sales,4),..N(1,2)]);
                    if(mode=="list-batch-cancel")world.CancelAuctionListingBatch();
                    return;
                }
                if(mode=="create-throttle")Send([31,54,..N(0)]);
                if(mode=="server-refusal")Send([31,54,..N(3)]);
                if(mode is "inventory-first" or "sale-throttle")Send(Inventory(20));return;
            }
            if(collect && body[1]==74 && body[0] is 28 or 15)
            {
                Check(body[0]==(opened++==0?28:15) && body.Length==4 && body[3]==1,"Windows market-open sequence");
                if(opened==2){Send([38,54,..N(0,2)]);Send([170,54,..N(268,2),..N(125,4),.."Preview"u8.ToArray()]);}
                return;
            }
            if(collect && body[0]==33 && body[1]==74)
            {
                sales++;Check(body.Length==8 && EoWire.Number(body.AsSpan(3,1))==19 && EoWire.Number(body.AsSpan(4,4))==(mode=="collect-batch" || fast?699+sales:700),"collect the specific sold listing");
                if(fast)
                {
                    Check(clock.GetTimestamp()==0,"batch writes advance on receipts without per-row cooldown");
                    if(mode=="collect-fast-recovery")
                    {
                        world.InterruptSaleProceedsForRecovery();
                        Check(!world.AuctionSalePending && !world.OwnAuctionsPending && world.InventoryUnsupported,
                            "recovery releases the transfer hold and preserves uncertainty");
                        return;
                    }
                    if(mode=="collect-fast-cancel")world.CancelAuctionProceedsBatch();
                    if(!(mode=="collect-fast-missing" && sales==2))
                        Send([2,54,..N(122,4),..N(1000+122*sales+(mode=="collect-fast-mismatch" && sales==2?1:0),4)]);
                }
                if(mode=="collect-batch")Send([2,54,..N(125,4),..N(1000+125*sales,4)]);
                if(mode is "collect-first" or "collect-throttle")Send([2,54,..N(125,4),..N(1125,4)]);
                if(mode=="collect-net")Send([2,54,..N(122,4),..N(1122,4)]);
                return;
            }
            if(delist && body[0]==22 && body[1]==74)
            {
                sales++;
                Check(body.Length==8 && EoWire.Number(body.AsSpan(3,1))==19 && EoWire.Number(body.AsSpan(4,4))==700,
                    "official delist packet uses the item definition category and selected listing id");
                if(mode is "delist-first" or "delist-throttle" or "sale-throttle")Send(Inventory(60));
                return;
            }
            if((body[0],body[1])!=Ids(80,54))return;
            reads++;Check(body.Length==4 && EoWire.Number(body.AsSpan(3))==0,"own-list query payload");
            if(listingBatch && reads>1)
            {
                if(mode!="list-batch-timeout" || sales==1)
                    Send([80,54,..Enumerable.Range(700,sales+1).SelectMany(id=>Row(id)).ToArray()]);
                return;
            }
            if(reads==2 && !cache)
            {
                if(fast || mode is "inventory-first" or "collect-first" or "collect-net" or "delist-first" or "collect-throttle" or "delist-throttle" or "sale-throttle")
                    Check(clock.GetTimestamp()==0,"confirmed transfer triggers read without creation cooldown");
                else Check(clock.GetTimestamp()==400,"first poll starts after a short grace period");
                if(mode is "collect-throttle" or "delist-throttle" or "sale-throttle"){Send([31,54,..N(0)]);return;}
            }
            if(reads==3 && mode is "collect-throttle" or "delist-throttle" or "sale-throttle")Check(clock.GetTimestamp()>=3000,"explicit refused read gets one delayed retry");
            if(reads==3 && mode is "stale-then-current" or "missing" or "wrong-price" or "delist-retained" or "collect-retained" or "collect-fast-retained")
                Check(clock.GetTimestamp()>=(fast?750:1150),"stale snapshot is polled again after a bounded delay");
            if(cache && reads==2){Send([80,54,..Row()[..23],255]);return;}
            if(reads==1 && fast){Send([80,54,..Enumerable.Range(700,10).SelectMany(id=>Row(id)).ToArray()]);return;}
            if(reads==1 && mode=="collect-batch"){Send([80,54,..Row(),..Row(701)]);return;}
            if(reads==1){if(mode!="read-timeout")Send([80,54,..(delist || cache?Row()[..23].Append((byte)255).ToArray():Row())]);return;}
            if(collect)
            {
                if(mode=="collect-batch" && reads==2){Send([80,54,..Row(701)]);return;}
                if(fast)
                {
                    Send(mode=="collect-fast-retained"?[80,54,..Row()]:mode=="collect-fast-cancel"?[80,54,..Enumerable.Range(701,9).SelectMany(id=>Row(id)).ToArray()]:[80,54,..N(0,2)]);return;
                }
                if(mode=="collect-retained")Send([80,54,..Row()]);else Send([80,54,..N(0,2)]);
                if(mode=="collect-last")Send([2,54,..N(125,4),..N(1125,4)]);
                if(mode=="collect-mismatch")Send([2,54,..N(12,4),..N(1011,4)]);
                return;
            }
            if(delist)
            {
                if(mode=="delist-retained")Send([80,54,..Row()]);else Send([80,54,..N(0,2)]);
                if(mode=="delist-last")Send(Inventory(60));return;
            }
            if(mode=="silent")return;
            if(mode=="stale-then-current" && reads==2){Send([80,54,..Row()]);return;}
            var newRow=Row(701,mode=="wrong-price"?126:125);
            if(mode=="partial")newRow[14]=N(8)[0];
            if(mode=="empty-seller")newRow=[..newRow[..23],255];
            Send(mode=="malformed"?[80,54,2]:[80,54,..Row(),..(mode=="missing"?Array.Empty<byte>():newRow)]);
            if(mode=="partial")Send([30,100,..Item(268),..N(0,4),..N(1,2)]);
            if(cache || mode is "success" or "combat-listing" or "stale-then-current" or "empty-seller")Send([30,100,..Item(268),..N(20,4),..N(1,2)]);
        };
        void Update(RechargedWorldState w)
        {
            if(!w.Entered || done)return;
            if(mode=="collect-fast" && stage==2)marketController.Tick(w,marketMap);
            if(stage==0){stage=1;if(collect)Check(w.RequestAuctionOpen() && !w.RequestAuctionOpen(),"one open");Check(w.RequestOwnAuctions() && !w.RequestOwnAuctions(),"one baseline query");return;}
            if(stage==1)
            {
                if(w.OwnAuctionsPending){if(mode=="read-timeout" && reads==1)clock.AdvanceTo(16000);return;}
                if(mode=="read-timeout")
                {Check(!w.RequestOwnAuctions() && sales==0,"unconfirmed baseline prevents sale");done=true;stop.Cancel();return;}
                var inventory=w.Inventory!;var own=w.OwnAuctions!;sellerBaseline=own;
                Check(w.UncollectedAuctionSales==own.Listings.Count(row=>row.Seller.Length>0),"badge count comes from verified sold rows");
                Check(w.EnsureOwnAuctions() && w.EnsureOwnAuctions() && !w.OwnAuctionsPending && ReferenceEquals(own,w.OwnAuctions),"tab switches reuse confirmed snapshot without network reads");
                if(cache && reads==1)
                {
                    if(mode=="cache-expiry")clock.AdvanceTo(15000);
                    else
                    {
                        Check(!w.AuctionProceedsAvailable,"unsold cache has no proceeds attention");
                        w.Apply([170,54,..N(268,2),..N(125,4),.."Buyer"u8.ToArray()]);
                        Check(w.AuctionProceedsAvailable && w.AuctionCollectionAvailable,"sale notification immediately signals proceeds before listings refresh");
                    }
                    Check(w.EnsureOwnAuctions() && w.OwnAuctionsPending,"expiry or sale notice invalidates cached listings");return;
                }if(cache)Check(!w.AuctionProceedsAvailable,"authoritative unsold refresh clears sale-notice attention");var sale=new WorldAuctionSale(ItemDescriptor.Parse(Item(268)),20,125);
                if(listingBatch)
                {
                    var entry=inventory.Entries.Single(e=>e.ItemId==268);
                    w.Apply([31,54,..N(6),..N(2,4)]);
                    Check(w.MaxAuctionSaleLots(entry)==1 && !w.RequestAuctionSaleBatch(inventory,own,sale,2),
                        "known listing slots cap the number of lots");
                    w.Apply([31,54,..N(6),..N(3,4)]);
                    Check(w.MaxAuctionSaleLots(entry)==2 && !w.RequestAuctionSaleBatch(inventory,own,sale,3),
                        "batch count cannot exceed stock");
                    stage=2;Check(w.RequestAuctionSaleBatch(inventory,own,sale,2),"single consent starts two lots");
                    return;
                }
                if(collect)
                {
                    Check(w.AuctionCollectionAvailable,"confirmed sold listing signals available proceeds");
                    var row=own.Listings.First();Check(opened==2 && w.AuctionSellerNotice?.Contains("Preview")==true,"server sale notice");
                    Check(!w.RequestDelist(own,row) && !w.RequestSaleProceeds(own,row with{}),"sold rows cannot be delisted; stale copies cannot be claimed");
                    var collectionCommand=new PlaytestCommand(1,"auction-collect",Target:row.Id,Index:row.Item.ItemId,MapId:w.CurrentMapId,Key:PlaytestController.AuctionListingKey(w,row));
                    Check(!PlaytestController.TryRequestAuctionCollect(w,collectionCommand with {Key="stale"}),"stale proceeds key rejected");
                    Check(!PlaytestController.TryRequestAuctionCollect(w,collectionCommand with {MapId=w.CurrentMapId+1}),"wrong-map proceeds key rejected");
                    if(fast)
                    {
                        var batch=new PlaytestCommand(2,"market-write",Section:"auction-collect-all",MapId:w.CurrentMapId,
                            Index:own.Listings.Count,Key:PlaytestController.AuctionProceedsBatchKey(w));
                        Check(batch.Key is not null,"headless review binds the seller snapshot");
                        Check(!PlaytestController.TryRequestAuctionCollectAll(w,batch with {Key="stale"})
                            && !PlaytestController.TryRequestAuctionCollectAll(w,batch with {Index=0}),
                            "changed snapshot or size cannot collect");
                        stage=2;
                        if(mode=="collect-fast")
                        {
                            Check(marketController.Enqueue(batch),"headless market lane accepts one batch request");
                            marketController.Tick(w,marketMap);
                            Check(w.AuctionSalePending,$"batch dispatched: {batchReply} (move={w.MovePending}, transition={w.TransitionPending}, posture={w.PosturePending}, equip={w.EquipmentPending}, pickup={w.PendingPickup})");
                        }
                        else
                            Check(PlaytestController.TryRequestAuctionCollectAll(w,batch) && !PlaytestController.TryRequestAuctionCollectAll(w,batch),
                                "headless batch reuses iPhone receipt flow and rejects duplicate dispatch");
                        return;
                    }
                    stage=2;Check(PlaytestController.TryRequestAuctionCollect(w,collectionCommand) && !PlaytestController.TryRequestAuctionCollect(w,collectionCommand),"one collection");return;
                }
                if(delist)
                {
                    Check(!w.AuctionCollectionAvailable,"unsold listings do not signal proceeds");
                    var row=own.Listings.Single();Check(!w.RequestSaleProceeds(own,row),"active row has no proceeds");
                    Check(!w.RequestDelist(own,row with{}) && !w.RequestDelist(new(own.Listings),row),"stale selection rejected");
                    stage=2;Check(w.RequestDelist(own,row) && !w.RequestDelist(own,row),"one delisting per explicit selection");
                    return;
                }
                Check(!w.RequestAuctionSale(inventory,own,sale with {Amount=1}),"lot size cannot be overridden");
                Check(!w.RequestAuctionSale(inventory,own,sale with {Price=9}),"minimum price enforced");
                Check(!w.RequestAuctionSale(inventory,new(own.Listings),sale),"copied or stale listing snapshot refused");
                Check(!w.RequestAuctionSale(inventory with {},own,sale),"stale inventory refused");
                var command=new PlaytestCommand(1,"auction-sell",Target:268,Index:125,MapId:w.CurrentMapId,Key:PlaytestController.AuctionSaleKey(w,sale.Item));
                Check(command.Key is not null,"settled seller baseline exposes consent");
                var otherBytes=Item(268);otherBytes[9]=2;
                Check(PlaytestController.AuctionSaleKey(w,ItemDescriptor.Parse(otherBytes))!=command.Key,"same ID with other variant bytes cannot share sale consent");
                w.Apply([31,54,..N(6),..N(10,4)]);
                Check(w.LastAuctionReplyMessage=="Your auction listing limit is 10." && w.Inventory==inventory,"capacity refusal reports the server limit without a transfer");
                w.Apply([31,54,..N(5),..N(300,4)]);
                Check(w.LastAuctionReplyMessage=="The auction house is full (capacity 300).","board capacity can exceed a single EO digit");
                w.Apply([31,54,..N(3)]);
                Check(w.LastAuctionReplyCode==3 && w.LastAuctionReplyLength==3 && w.Inventory==inventory && w.OwnAuctions==own && !w.InventoryUnsupported,"auction response diagnostics cannot invent success, stock or cash changes");
                Check(!PlaytestController.TryRequestAuctionSale(w,command with {Key="stale"}),"stale seller consent refuses submission");
                Check(!PlaytestController.TryRequestAuctionSale(w,command with {Key=null}),"missing consent refuses submission");
                Check(!PlaytestController.TryRequestAuctionSale(w,command with {MapId=w.CurrentMapId+1}),"wrong map refuses submission");
                Check(!PlaytestController.TryRequestAuctionSale(w,command with {Target=1}),"cash cannot be listed");
                Check(!PlaytestController.TryRequestAuctionSale(w,command with {Index=9}),"total price minimum applies to controls");
                stage=2;Check(PlaytestController.TryRequestAuctionSale(w,command,allowCombat:mode=="combat-listing"),"reviewed fixed-lot control queues existing sale");
                Check(PlaytestController.AuctionSaleKey(w,sale.Item) is null && !PlaytestController.TryRequestAuctionSale(w,command),"pending submission invalidates consent and refuses duplicates");
                Check(!w.RequestAuctionSale(inventory,own,sale) && !w.RequestOwnAuctions() && !w.RequestAuctionBrowse(268),"pending sale excludes duplicate and competing actions");
                if(mode=="combat-listing")Check(w.CanRepeatAttack && w.RequestAttack(),"reviewed Hub sale allows an attack");
                else Check(!w.CanRepeatAttack && !w.RequestAttack(),"ordinary pending sale prevents an attack until inventory transfer settles");
                if(mode=="stale-inventory")w.Apply(Inventory(39));return;
            }
            if(listingBatch)
            {
                if(w.AuctionSalePending)
                {
                    if(mode=="list-batch-timeout" && sales==2)
                    {
                        if(reads==2 && clock.GetTimestamp()<400)clock.AdvanceTo(400);
                        if(reads==3)clock.AdvanceTo(20000);
                    }
                    return;
                }
                var complete=mode=="list-batch";
                var canceled=mode=="list-batch-cancel";
                Check(sales==(canceled?1:2) && reads==(complete || mode=="list-batch-timeout"?3:2),
                    "listing batch sends no retries or unnecessary reads");
                Check(w.AuctionSaleStatus?.StartsWith(complete?"Listed 2 of 2 lots.":"Listed 1 of 2 lots.")==true,
                    "batch reports confirmed count even when interrupted");
                Check(w.InventoryUnsupported==(!complete && !canceled),"uncertain lot preserves the inventory lock");
                done=true;stop.Cancel();return;
            }
            if(fast)
            {
                if(mode=="collect-fast")
                {
                    if(batchReply is null)return;
                    Check(batchReply=="confirmed","controller dispatches the batch and confirms the final snapshot");
                }
                if(w.AuctionSalePending)
                {
                    if(mode is "collect-fast-missing" or "collect-fast-mismatch")
                    {if(sales==2)clock.AdvanceTo(20000);}
                    if(mode=="collect-fast-retained" && reads==2 && w.LastAuctionReplyCode is null && w.OwnAuctions?.Listings.Count==1)
                        clock.AdvanceTo(750);
                    
                    return;
                }
                var success=mode is "collect-fast" or "collect-fast-cancel";
                Check(sales==(mode is "collect-fast-cancel" or "collect-fast-recovery"?1:mode is "collect-fast-missing" or "collect-fast-mismatch"?2:10),"only expected irreversible claims sent");
                if(success)
                    Check(reads==2 && w.AuctionProceedsRevision==(mode=="collect-fast-cancel"?1:10) && w.BankCash==(mode=="collect-fast-cancel"?1122:2220) && !w.InventoryUnsupported && w.OwnAuctions!.Listings.Count==(mode=="collect-fast-cancel"?9:0),"one final read verifies net payments and removals");
                else Check(w.AuctionProceedsRevision==0 && w.InventoryUnsupported && !w.RequestOwnAuctions(),"failed batch never reports completion or retries claims");
                done=true;stop.Cancel();return;
            }
            if(stage==3)
            {
                if(w.OwnAuctionsPending)return;
                Check(reads==3 && sales==1 && w.InventoryUnsupported &&
                    w.OwnAuctions?.Listings.Any(x=>x.Id==701 && x.Seller.Length>0)==true,
                    "Yours refreshes read-only after a listing timeout and shows the sold row");
                Check(!w.RequestSaleProceeds(w.OwnAuctions!,w.OwnAuctions!.Listings.Single(x=>x.Id==701)),
                    "read-only refresh never unlocks unconfirmed inventory changes");
                done=true;stop.Cancel();return;
            }
            if(w.AuctionSalePending)
            {
                if(cache && sales==1 && reads==2)clock.AdvanceTo(mode=="cache-expiry"?18000:3000);
                if(mode is "collect-throttle" or "delist-throttle" or "sale-throttle")
                {if(reads==2 && w.LastAuctionReplyCode==0)clock.AdvanceTo(3000);}
                else if((sales==1 && reads==1 || mode=="collect-batch" && sales==2 && reads==2)
                    && mode is not ("create-throttle" or "inventory-first" or "collect-first" or "collect-net" or "delist-first"))
                {
                    var due=mode=="collect-batch" && sales==2?800:400;
                    if(clock.GetTimestamp()<due)clock.AdvanceTo(due);
                }
                if(reads==2 && mode is "stale-then-current" or "missing" or "wrong-price" or "delist-retained" or "collect-retained")
                {
                    // Advance only after the engine has actually processed the first read.
                    if(!ReferenceEquals(w.OwnAuctions,sellerBaseline))clock.AdvanceTo(1150);
                }
                if(reads==2 && (mode is "silent" or "delist-missing" or "collect-missing" or "collect-mismatch" ||
                    mode=="no-inventory" && !w.OwnAuctionsPending))clock.AdvanceTo(20000);
                return;
            }
            if(mode=="collect-batch" && sales==1)
            {
                Check(w.AuctionProceedsRevision==1 && w.BankCash==1125,"first collection fully reconciled before advancing");
                var remaining=w.OwnAuctions!;
                Check(w.RequestSaleProceeds(remaining,remaining.Listings.Single()),"next collection uses refreshed snapshot");return;
            }
            if(mode=="no-inventory")
            {
                Check(w.InventoryUnsupported && w.AuctionSaleStatus?.StartsWith("Listing found.")==true &&
                    w.RequestOwnAuctions()==false,"listing evidence remains distinct from missing inventory confirmation");
                stage=3;
                Check(w.EnsureOwnAuctionsForDisplay() && w.OwnAuctionsPending,"Yours can safely request a read without resending the mutation");
                return;
            }
            Check(sales==(mode=="collect-batch"?2:mode=="stale-inventory"?0:1),"at most one irreversible submission");
            if(collect)
            {
                if(mode=="collect-batch")
                    Check(w.AuctionProceedsRevision==2 && w.BankCash==1250 && w.OwnAuctions!.Listings.Count==0 && !w.InventoryUnsupported,"sequential collections confirm both receipts and final balance");
                else if(mode is "collect-first" or "collect-last" or "collect-net" or "collect-throttle")
                    Check(w.BankCash==(mode=="collect-net"?1122:1125) && !w.InventoryUnsupported && w.OwnAuctions!.Listings.Count==0 &&
                        w.AuctionProceedsRevision==1 && !w.AuctionCollectionAvailable && w.AuctionSaleStatus=="Sale proceeds and balance confirmed.","receipt, balance and removal confirmed");
                else Check(w.AuctionProceedsRevision==0 && w.InventoryUnsupported && !w.RequestOwnAuctions(),"uncertain collection must not replay or advance a batch");
            }
            else if(delist)
            {
                if(mode is "delist-first" or "delist-last" or "delist-throttle" or "sale-throttle")
                    Check(!w.InventoryUnsupported && w.AuctionSaleStatus=="Listing removed and item return confirmed." &&
                        w.Inventory!.Entries.Single(x=>x.ItemId==268).Amount==60 && w.OwnAuctions!.Listings.Count==0,"item and listing must both reconcile");
                else Check(w.InventoryUnsupported && !w.RequestOwnAuctions(),"unconfirmed delisting must not replay");
            }
            else if(mode=="create-throttle")
                Check(w.AuctionListingThrottled && !w.InventoryUnsupported && sales==1 && w.RequestOwnAuctions(),
                    "an explicit create throttle keeps the same session readable without replaying the listing");
            else if(mode=="combat-listing")
                Check(attacksDuringSale==1 && w.AuctionCreated?.Id==701 && !w.InventoryUnsupported &&
                    w.Inventory!.Entries.Single(x=>x.ItemId==268).Amount==20,
                    "one attack was sent during the pending sale and one lot was confirmed");
            else if(mode=="partial")Check(w.AuctionCreated?.Amount==8 && !w.InventoryUnsupported && !w.Inventory!.Entries.Any(x=>x.ItemId==268 && x.Amount>0),"partial lot and exact bag depletion confirmed");
            else if(cache || mode is "success" or "stale-then-current" or "inventory-first" or "sale-throttle" or "empty-seller")
                Check(w.AuctionCreated?.Id==701 && !w.InventoryUnsupported && w.Inventory!.Entries.Single(x=>x.ItemId==268).Amount==20,"new matching listing and authoritative inventory required in either order");
            else if(mode=="stale-inventory")Check(!w.InventoryUnsupported,"unsent cancellation keeps inventory valid");
            else Check(w.InventoryUnsupported && !w.RequestOwnAuctions() && w.AuctionSaleStatus is not null,"unconfirmed transfer cannot replay");
            if(mode=="server-refusal")Check(w.LastAuctionReplyCode==3 && w.AuctionSaleStatus=="The auction board is closed for new listings." && w.Inventory!.Entries.Single(x=>x.ItemId==268).Amount==40 && w.AuctionCreated is null,"explicit closure surfaces immediately without fabricated stock, success or retry");
            done=true;stop.Cancel();
        }
        try{await world.RunAsync(peer,session,new RechargedWelcome(1,21,0,0,164){SessionId=42},Update,stop.Token,tick:Update);}
        catch(OperationCanceledException)when(done){}
        catch(OperationCanceledException e){throw new Exception($"Auction seller fixture stalled: {version}/{mode}; reads={reads}, sales={sales}, stage={stage}, pending={world.AuctionSalePending}, ownPending={world.OwnAuctionsPending}, clock={clock.GetTimestamp()}, status={world.AuctionSaleStatus}",e);}
        Check(done,"fixture completed");
        if(mode is "success" or "stale-then-current" or "inventory-first" or "sale-throttle" or "empty-seller" or "stale-inventory")Check(!world.InventoryUnsupported,"settled or unsent operation stays valid on session shutdown");
        return checks;
    }
}
