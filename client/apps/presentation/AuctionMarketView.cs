using CoreGraphics;
using UIKit;
namespace Endless.Apple.iOS;

internal enum AuctionMarketPage { Browse, Sell, Own, Collect }

internal sealed record AuctionMarketRow(string Text,Action? Select,int ItemId=0,string? TimeText=null,bool Sold=false);

