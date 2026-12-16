#if DEBUG
using Foundation;
using Endless.Apple.Protocol;
using Endless.Apple.World;
namespace Endless.Apple.iOS;

public sealed partial class ConnectionViewController
{
    private static Action ConfigureTransferPreview(GameHudView hud,WorldActor actor,WorldActor visitor,List<WorldGroundItem> ground,Action draw)
    {
        ItemDescriptor Item(int id,int variant=0)=>ItemDescriptor.Parse([..EoWire.Number(id,2),..EoWire.Number(variant,1),1,1,1,1,1,1,1]);
        var a=Item(2);var b=Item(4);
        WorldInventory bag=new(20,70,[new(2,8){Descriptor=a},new(4,3){Descriptor=b}]);
        var trade=new WorldTradeState(actor.Id);var waiting=false;var dropWaiting=false;string? tradeStatus=null,dropStatus=null;
        var visible=false;var consent=-1;var revised=false;
        bool CanAgree(int stage,int revision)=>!waiting && trade.Active && trade.Revision==revision && (stage switch
        {0=>trade.OwnAgreement==1,1=>trade.OwnAgreement==0 && (trade.OwnOffer!.Items.Count>0 || trade.PartnerOffer!.Items.Count>0),2=>trade.OwnAgreement==1 && trade.PartnerAgreement>=1 && consent==revision,_=>false});
        void Refresh()
        {
            hud.UpdateInventory(bag);hud.UpdateDrop(dropStatus,dropWaiting);
            hud.UpdateTrade(trade,bag,tradeStatus,waiting,false,visible,CanAgree);
        }
        void Later(Action action)=>NSTimer.CreateScheduledTimer(TimeSpan.FromSeconds(.7),_=>action());
        void Open()
        {
            trade.Apply(new TradeOpened(new(actor.Id,actor.Name),new(visitor.Id,visitor.Name),10));
            trade.Apply(new TradeOffersChanged(new(actor.Id,[]),new(visitor.Id,[new(4,1){Descriptor=b}]),false));
            waiting=false;visible=true;tradeStatus="Choose items for your offer.";Refresh();
        }
        hud.CanDropItem=(item,amount)=>!dropWaiting && !trade.Active && amount>0 && bag.Entries.Any(e=>e.Descriptor==item && e.Amount>=amount);
        hud.CanDiscardItem=(item,amount)=>!dropWaiting && !trade.Active && amount>0 && bag.Entries.Any(e=>e.Descriptor==item && e.Amount>=amount);
        hud.DiscardRequested+=(item,amount)=>
        {
            if(hud.CanDiscardItem?.Invoke(item,amount)!=true)return;
            dropWaiting=true;dropStatus="Discarding item…";Refresh();
            Later(()=>{bag=bag.SetAmount(new(item,bag.Entries.Single(e=>e.Descriptor==item).Amount-amount,18));dropWaiting=false;dropStatus="Discard confirmed.";Refresh();});
        };
        hud.CanRequestPlayerTrade=id=>!dropWaiting && !trade.Active && !waiting && id==visitor.Id;
        hud.CanAcceptPlayerTrade=id=>!waiting && trade.Invitation?.PlayerId==id;
        hud.PlayerTradeRequested+=_=>{waiting=true;visible=true;tradeStatus="Waiting for Visitor…";Refresh();Later(Open);};
        hud.TradeInvitationAccepted+=_=>{waiting=true;Refresh();Later(Open);};
        hud.TradeCanceled+=()=>{waiting=false;trade.Clear();visible=false;tradeStatus=null;Refresh();};
        hud.TradeClosed+=()=>{visible=false;tradeStatus=null;Refresh();};
#if MACCATALYST
        var offersSent=0;
        hud.CanOfferDesktopTrade=(item,amount)=>!waiting && trade.Active && trade.OwnAgreement==0 &&
            bag.Entries.Any(entry=>entry.Descriptor==item && entry.Amount>=amount);
#endif
        hud.TradeOfferRequested+=(item,amount)=>
        {
            if(waiting || !trade.Active)return;
#if MACCATALYST
            offersSent++;
#endif
            waiting=true;Refresh();
            Later(()=>{trade.Apply(new TradeOffersChanged(new(actor.Id,[..trade.OwnOffer!.Items,new(item.ItemId,amount){Descriptor=item}]),trade.PartnerOffer!,false));waiting=false;consent=-1;tradeStatus="Offer updated. Review both sides.";Refresh();});
        };
        hud.TradeOfferRemoved+=item=>
        {trade.Apply(new TradeOffersChanged(new(actor.Id,trade.OwnOffer!.Items.Where(e=>e.Descriptor!=item).ToArray()),trade.PartnerOffer!,true));consent=-1;tradeStatus="Offer updated. Review both sides.";Refresh();};
        hud.TradeAgreementRequested+=(stage,revision)=>
        {
            if(!CanAgree(stage,revision))return;
            if(stage==2 && !revised && NSProcessInfo.ProcessInfo.Arguments.Contains("--trade-revision-preview"))
            {revised=true;trade.Apply(new TradeOffersChanged(trade.OwnOffer!,new(visitor.Id,[new(4,2){Descriptor=b}]),true));consent=-1;tradeStatus="Offer changed. Review both sides again.";Refresh();return;}
            waiting=true;Refresh();Later(()=>
            {
                waiting=false;trade.Apply(new TradeOwnAgreement(stage));consent=stage==1?revision:-1;
                if(stage==1)trade.Apply(new TradeAgreement(visitor.Id,1));
                if(stage==2)
                {
                    var own=trade.OwnOffer!;var other=trade.PartnerOffer!;
                    foreach(var item in own.Items)bag=bag.SetAmount(new(item.Descriptor!,bag.Entries.First(e=>e.Descriptor==item.Descriptor).Amount-item.Amount,18));
                    foreach(var item in other.Items)bag=bag.Add(item.Descriptor!,item.Amount,19,70);
                    trade.Apply(new TradeCompleted(own,other));tradeStatus="Trade completed.";
                }
                else tradeStatus=stage==0?"Edit your offer.":"Both players accepted. Review before confirming.";
                Refresh();
            });
        };
        hud.DropRequested+=(item,amount)=>
        {
            if(hud.CanDropItem?.Invoke(item,amount)!=true)return;
            dropWaiting=true;dropStatus="Dropping item…";Refresh();
            Later(()=>
            {
                bag=bag.SetAmount(new(item,bag.Entries.First(e=>e.Descriptor==item).Amount-amount,18));
                ground.Add(new(91,item.ItemId,amount,actor.X,actor.Y));dropWaiting=false;dropStatus=$"Dropped {amount} items.";draw();Refresh();
            });
        };
        hud.DismissPlayerOptions();hud.ShowInventory();
        if(NSProcessInfo.ProcessInfo.Arguments.Contains("--trade-invitation-preview"))
        {trade.Apply(new TradeInvitation(138,visitor.Id,visitor.Name));visible=true;tradeStatus="Visitor wants to trade with you.";}
        Refresh();
#if MACCATALYST
        if(NSProcessInfo.ProcessInfo.Arguments.Contains("--trade-drop-proof"))
        {
            Open();
            NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(350),_=>hud.VerifyDesktopTradeDrop(a,()=>offersSent));
        }
        if(NSProcessInfo.ProcessInfo.Arguments.Contains("--trade-desktop-proof"))
        {
            Open();
            NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(350),_=>hud.CaptureDesktopPreview("eo-trade-offline"));
        }
#endif
        if(NSProcessInfo.ProcessInfo.Arguments.Contains("--trade-outgoing-preview"))hud.ShowPlayerOptions(visitor,.55,.35);
        return Refresh;
    }
}
#endif
