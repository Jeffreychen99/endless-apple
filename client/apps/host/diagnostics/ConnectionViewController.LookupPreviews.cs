#if DEBUG
using Endless.Apple.Protocol;
using Endless.Apple.World;
namespace Endless.Apple.iOS;
public sealed partial class ConnectionViewController
{
    private static void ConfigureLookupPreview(GameHudView hud)
    {
        hud.RangeRequested=()=>"Map 21 · visible coordinate snapshot\nPreview · (20, 30)\nTraveler · (23, 29)\nDagger × 1 · (19, 30)";
        hud.ItemLookupRequested=id=>
        {
            var details=new WorldItemDetails([], [new(1,2.5)], [],
                [new("Preview Workshop",25,0,[new(618,3)])],[],["Preview Merchant"],["Preview Quest"],2,4,0);
            Foundation.NSTimer.CreateScheduledTimer(TimeSpan.FromMilliseconds(350),_=>hud.UpdateItemLookup(new(id,DateTimeOffset.UtcNow,[],details),false,null));return true;
        };
        hud.HandleLookupCommand(new(WorldChatChannel.Local,"#item Dagger"));
    }
}
#endif
