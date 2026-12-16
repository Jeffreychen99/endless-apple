#if MACCATALYST
using CoreGraphics;
using Endless.Apple.Protocol;
using Endless.Apple.World;
using UIKit;

namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    private UILabel? eventText;
    private WorldEventMessage? shownEventMessage;
    private WorldDefeat? shownDefeat;
    internal void ShowMinigameActivity()
        =>UpdateWorldMessage(dialogs?.Label(664)??"There are active players in the minigames. Come and join!",true);
    internal void UpdateEventMessage(WorldEventMessage? message,WorldDefeat? defeat,NpcCatalog catalog)
    {
        if(ReferenceEquals(shownEventMessage,message) && ReferenceEquals(shownDefeat,defeat))return;
        shownEventMessage=message;shownDefeat=defeat;
        string? text=defeat is null?message is null?null:message.Format(id=>dialogs?.Label(id)):DefeatDescription(defeat,catalog);
        if(string.IsNullOrEmpty(text)){if(eventText is {} old)old.Hidden=true;return;}
        if(eventText is null)
        {
            eventText=new UILabel
            {
                Frame=new CGRect(0,56,World.Bounds.Width,38),AutoresizingMask=UIViewAutoresizing.FlexibleWidth,
                TextAlignment=UITextAlignment.Center,Font=EoTypography.Body(16),TextColor=UIColor.White,
                ShadowColor=UIColor.Black,ShadowOffset=new CGSize(1,1),Lines=2,UserInteractionEnabled=false
            };
            World.AddSubview(eventText);
        }
        eventText.Hidden=false;eventText.Text=text;
    }

    private string DefeatDescription(WorldDefeat defeat,NpcCatalog catalog)
    {
        string? source=defeat.Kind switch
        {
            1=>catalog.Name(defeat.Source) is {} name?$"{name}, {defeat.Value}dmg":null,
            11=>"spikes",12=>"pencil",22=>"poison",23=>"cold",_=>null
        };
        return source is null?dialogs?.Label(749)??"You are defeated.":
            (dialogs?.Label(750)??"Defeated by ")+source+(defeat.Kind==1?"":".");
    }
}
#endif
