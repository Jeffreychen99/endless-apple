namespace Endless.Apple.Protocol;

/// <summary>Confirmed trade state. Unrelated or malformed packets cannot alter an active exchange.</summary>
public sealed class WorldTradeState(int ownPlayerId)
{
    public TradeInvitation? Invitation {get;private set;}
    public TradeOpened? Participants {get;private set;}
    public TradeOffer? OwnOffer {get;private set;}
    public TradeOffer? PartnerOffer {get;private set;}
    public int OwnAgreement {get;private set;}
    public int PartnerAgreement {get;private set;}
    public TradeNotice? Notice {get;private set;}
    public int Revision {get;private set;}
    public bool Active {get;private set;}
    public bool Completed {get;private set;}
    public bool Apply(TradeEvent value)
    {
        switch(value)
        {
            case TradeInvitation invitation when !Active && invitation.PlayerId!=ownPlayerId:
                Invitation=invitation;return true;
            case TradeOpened opened:
                if(Active)return false;
                if(opened.First.Id!=ownPlayerId && opened.Second.Id!=ownPlayerId)return false;
                Participants=opened;Invitation=null;Notice=null;Completed=false;Active=true;
                OwnOffer=new(ownPlayerId,[]);
                PartnerOffer=new(opened.First.Id==ownPlayerId?opened.Second.Id:opened.First.Id,[]);
                ResetAgreement();return true;
            case TradeOffersChanged changed when Active && Matches(changed.First,changed.Second):
                SetOffers(changed.First,changed.Second);ResetAgreement();return true;
            case TradeOwnAgreement agreement when Active:
                OwnAgreement=agreement.Stage;return true;
            case TradeNotice notice:
                Notice=notice;return true;
            case TradeAgreement agreement when Active:
                if(agreement.PlayerId==ownPlayerId)OwnAgreement=agreement.Stage;
                else if(agreement.PlayerId==PartnerOffer?.PlayerId)PartnerAgreement=agreement.Stage;
                else return false;
                return true;
            case TradeCompleted completed when Active && Matches(completed.First,completed.Second):
                SetOffers(completed.First,completed.Second);Completed=true;Active=false;Invitation=null;return true;
            case TradeClosed closed when Active && (closed.PlayerId==ownPlayerId || closed.PlayerId==PartnerOffer?.PlayerId):
                Clear();return true;
            default:return false;
        }
    }
    private bool Matches(TradeOffer first,TradeOffer second)
        => first.PlayerId!=second.PlayerId &&
            (first.PlayerId==ownPlayerId && second.PlayerId==PartnerOffer?.PlayerId ||
             second.PlayerId==ownPlayerId && first.PlayerId==PartnerOffer?.PlayerId);
    private void SetOffers(TradeOffer first,TradeOffer second)
    {OwnOffer=first.PlayerId==ownPlayerId?first:second;PartnerOffer=first.PlayerId==ownPlayerId?second:first;}
    private void ResetAgreement(){OwnAgreement=PartnerAgreement=0;Revision++;}
    public void Clear()
    {Invitation=null;Notice=null;Participants=null;OwnOffer=PartnerOffer=null;Active=Completed=false;ResetAgreement();}
}
