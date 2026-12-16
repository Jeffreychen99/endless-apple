using System.Threading.Channels;
using Endless.Apple.Protocol;

namespace Endless.Apple.Playtest;

public sealed partial class PlaytestController
{
    // Market traffic shares the session loop/writer and has correlated replies.
    // Reads leave combat untouched; reviewed writes briefly hold ordinary action
    // advancement while keeping emergency recovery and exact consent checks.
    private readonly Channel<PlaytestCommand> marketReads=Channel.CreateBounded<PlaytestCommand>(1);
    private PlaytestCommand? marketRead;
    private long marketDeadline,lastMarketId,marketProceedsRevision;
    private int marketScene;
    private bool marketSent;
    private object? marketBaseline;
    private long marketProceedsStarted;
    private int marketProceedsReceipts;
    private long nextSaleBadgeRefresh=Environment.TickCount64+15000;

    private void TickSaleBadge(RechargedWorldState world,long now)
    {
        if(marketRead is not null){nextSaleBadgeRefresh=now+15000;return;}
        if(now<nextSaleBadgeRefresh || world.UncollectedAuctionSales is not null || world.OwnAuctionsPending)return;
        if(world.EnsureOwnAuctionsForDisplay())nextSaleBadgeRefresh=now+15000;
    }

    public (int Received,int Total)? SaleProceedsProgress
        => marketSent && marketRead is {Section:"auction-collect-all",Index:int total}
            ? (marketProceedsReceipts,total) : null;

    private void TickMarketRead(RechargedWorldState w)
    {
        if(marketReads.Reader.TryRead(out var incoming))
        {
            if(marketRead is not null){Reply(incoming,"busy","A market read is already pending.");}
            else if(incoming.Id<=0 || incoming.Id<=lastMarketId || !(incoming.Op=="market-read" && incoming.Section is ("browse" or "sell" or "proceeds" or "gifts") || incoming.Op=="market-write" && incoming.Section is ("auction-sell" or "auction-buy" or "auction-collect" or "auction-collect-all" or "giftbox-claim")))
                Reply(incoming,"rejected","Choose a read-only market view and a fresh command ID.");
            else
            {
                lastMarketId=incoming.Id;marketRead=incoming;
                marketDeadline=Environment.TickCount64+20000;marketScene=w.SceneRevision;marketSent=false;
                marketBaseline=incoming.Section switch {"browse"=>w.Auction,"gifts"=>w.GiftBox,_=>(object?)w.OwnAuctions};
            }
        }
        if(marketRead is not {} c)return;
        if(c.Op=="market-write"){TickMarketWrite(w,c);return;}
        var now=Environment.TickCount64;
        if(now>=marketDeadline){EndMarketRead("unconfirmed","Market read deadline reached; no request replayed.");return;}
        // Healing is ordinary hunt activity. Account market reads can continue
        // through it. Wait for a settled world before sending a new request.
        if(stopWhenSafe || w.HumanVerificationRequired){EndMarketRead("busy","Session temporarily unavailable.");return;}
        if(!w.Entered || w.TransitionPending || w.Player is not {Hp:>0})return;
        if(w.SceneRevision!=marketScene)
        {
            if(marketSent){EndMarketRead("busy","Market snapshot changed.");return;}
            marketScene=w.SceneRevision;
        }
        if(!marketSent)
        {
            // Wait for ordinary movement/pickup settlement without stopping the
            // hunt. Shared readiness retains all inventory/uncertainty gates.
            marketSent=c.Section switch
            {
                "browse"=>c.Target is {} id && items.Find(id) is {} item && w.RequestAuctionBrowse(id,item.Type),
                "sell" or "proceeds"=>!w.AuctionSalePending && (w.OwnAuctionsPending || w.RequestOwnAuctions()),
                "gifts"=>w.RequestGiftBox(),
                _=>false
            };
            if(c.Section=="browse" && (c.Target is not {} itemId || items.Find(itemId) is null))
                EndMarketRead("rejected","Choose a published item ID.");
            return;
        }
        var pending=c.Section switch {"browse"=>w.AuctionPending,"gifts"=>w.GiftBoxPending,_=>w.OwnAuctionsPending};
        if(pending)return;
        object? snapshot=c.Section switch {"browse"=>w.Auction,"gifts"=>w.GiftBox,_=>(object?)w.OwnAuctions};
        var received=snapshot is not null && !ReferenceEquals(snapshot,marketBaseline);
        object? data=c.Section switch
        {
            "browse"=>State(w)["auction"],"gifts"=>State(w)["giftbox"],_=>AuctionSellingObservation(w)
        };
        Reply(c,received?"received":"unconfirmed",changes:new {mapId=w.CurrentMapId,data,
            controllerAction=activity.Command?.Op,attackReady=w.CanRepeatAttack});
        marketRead=null;
    }
    private void TickMarketWrite(RechargedWorldState w,PlaytestCommand c)
    {
        bool proceeds=c.Section is "auction-collect" or "auction-collect-all";
        if(proceeds && marketSent && w.AuctionSalePending && (stopWhenSafe || w.Player is not {Hp:>0,Downed:false}))
            w.InterruptSaleProceedsForRecovery();
        if(!proceeds && c.Section!="auction-sell" && !marketSent && (activity.Command?.Op=="fight" || activity.Recovery.Active || Threatened(w)))
        {
            EndMarketRead("rejected","Combat is active. Confirm the transaction again after reaching safety.");
            return;
        }
        if(c.Section=="auction-collect-all")
        {
            TickMarketProceedsBatch(w,c);
            return;
        }
        // No rest-site/threat/health threshold. Existing protocol readiness and
        // exact snapshot consent remain authoritative. Never replay a sent write.
        if(Environment.TickCount64>=marketDeadline)
        {
            EndMarketRead(marketSent?"unconfirmed":"rejected",marketSent
                ?"Market transaction deadline reached. Review the result before another action."
                :"The session did not settle before the listing could be sent. Review the market again.");
            return;
        }
        if(stopWhenSafe || w.SceneRevision!=marketScene || c.MapId!=w.CurrentMapId || !w.Entered || w.HumanVerificationRequired || w.Player is not {Hp:>0})
        {EndMarketRead(marketSent?"unconfirmed":"rejected","Session changed. Review the market again.");return;}
        if(!marketSent)
        {
            if(w.MovePending || w.TransitionPending || w.PosturePending || w.EquipmentPending || w.PendingPickup is not null)return;
            marketSent=c.Section switch
            {
                "auction-sell"=>TryRequestAuctionSale(w,c,allowCombat:true),
                "auction-collect"=>TryRequestAuctionCollect(w,c),
                "auction-buy"=>w.Auction is {} auction && c.Key==Key(auction) && c.Target is {} listing && c.Index is {} price && w.RequestAuctionBuy(auction,listing,price),
                "giftbox-claim"=>w.GiftBox is {} box && box.Entries.SingleOrDefault(e=>ItemKey(e.Item)==c.Key && e.Item.ItemId==c.Target) is {} entry && c.Index is {} amount && w.RequestGiftClaim(box,entry.Item,amount),
                _=>false
            };
            if(!marketSent)EndMarketRead("rejected","The reviewed item or session changed. Refresh the market before confirming.");
            return;
        }
        var pending=c.Section switch {"auction-buy"=>w.AuctionMutationPending,"giftbox-claim"=>w.GiftClaimPending || w.GiftBoxPending,_=>w.AuctionSalePending || w.OwnAuctionsPending};
        if(pending)return;
        var state=c.Section switch
        {
            "auction-sell" when w.AuctionListingThrottled=>"rejected",
            "auction-sell"=>w.AuctionCreated is {} created && created.Item.ItemId==c.Target && created.Price==c.Index && !w.InventoryUnsupported && w.AuctionSaleStatus=="Listing and inventory transfer confirmed."?"confirmed":"unconfirmed",
            "auction-collect"=>!w.InventoryUnsupported && w.AuctionSaleStatus=="Sale proceeds and balance confirmed."?"confirmed":"unconfirmed",
            "auction-buy"=>w.AuctionPurchased?.Id==c.Target?(w.AuctionDeliveryConfirmed?"confirmed":"purchased"):"unconfirmed",
            "giftbox-claim"=>w.GiftClaimed is not null?"confirmed":"unconfirmed",
            _=>"unconfirmed"
        };
        var detail=(c.Section=="auction-buy"?w.AuctionPurchaseStatus:c.Section=="giftbox-claim"?w.GiftBoxStatus:w.AuctionSaleStatus)??"Review the market result.";
        if(c.Section=="auction-sell" && state=="confirmed")
        {
            Reply(c,state,detail,changes:new {mapId=w.CurrentMapId,data=AuctionSellingObservation(w)});
            marketRead=null;
            return;
        }
        EndMarketRead(state,detail);
    }
    private void TickMarketProceedsBatch(RechargedWorldState w,PlaytestCommand c)
    {
        var now=Environment.TickCount64;
        var sessionChanged=stopWhenSafe || w.SceneRevision!=marketScene || c.MapId!=w.CurrentMapId
            || !w.Entered || w.HumanVerificationRequired || w.Player is not {Hp:>0,Downed:false};
        if(!marketSent)
        {
            if(sessionChanged || now>=marketDeadline)
            {EndMarketRead("rejected","The session changed before collection began. Refresh the market.");return;}
            if(w.MovePending || w.TransitionPending || w.PosturePending || w.EquipmentPending || w.PendingPickup is not null)return;
            marketProceedsRevision=w.AuctionProceedsRevision;
            marketSent=TryRequestAuctionCollectAll(w,c);
            if(!marketSent)
            {EndMarketRead("rejected","The sale proceeds changed or the session is not ready. Refresh the market.");return;}
            // The protocol allows up to 15 seconds per receipt. The initial dispatch
            // and final list verification are included in the overall deadline.
            marketProceedsStarted=now;
            marketProceedsReceipts=0;
            marketDeadline=now+15000L*c.Index!.Value+2000;
            return;
        }
        if(w.AuctionBatchCollectedCount>marketProceedsReceipts)
        {
            marketProceedsReceipts=w.AuctionBatchCollectedCount;
            output(System.Text.Json.JsonSerializer.Serialize(new
            {
                status="auction-proceeds-receipt",confirmed=marketProceedsReceipts,
                elapsedMs=now-marketProceedsStarted
            }));
        }
        if(sessionChanged || now>=marketDeadline)w.CancelAuctionProceedsBatch();
        if((w.AuctionSalePending || w.OwnAuctionsPending) && now<marketDeadline)return;
        var confirmed=(int)(w.AuctionProceedsRevision-marketProceedsRevision);
        var complete=!w.InventoryUnsupported && confirmed==c.Index && !w.AuctionSalePending && !w.OwnAuctionsPending;
        var message= w.AuctionSalePending || w.OwnAuctionsPending
            ? "Payment or listings verification timed out. Check the market after reconnecting."
            : w.AuctionSaleStatus;
        Reply(c,complete?"confirmed":"unconfirmed",message,changes:new
        {
            confirmed,receipts=w.AuctionBatchCollectedCount,mapId=w.CurrentMapId,
            data=complete?AuctionSellingObservation(w):null
        });
        marketRead=null;
    }

    private void EndMarketRead(string status,string detail)
    {
        Reply(marketRead!,status,detail);marketRead=null;
    }
}
