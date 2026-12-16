namespace Endless.Apple.Protocol;

/// <summary>The exact lot and total price reviewed by the seller.</summary>
public sealed record WorldAuctionSale(ItemDescriptor Item,int Amount,int Price)
{
    // Official sell form 0458:73db3a.
    public const int MinimumPrice=10;
}
