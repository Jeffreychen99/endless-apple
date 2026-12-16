#if DEBUG
using Endless.Apple.Protocol;
namespace Endless.Apple.iOS;
public sealed partial class ConnectionViewController
{
    private static void ConfigureOnlinePlayersPreview(GameHudView hud)
    {
        WorldOnlinePlayers? roster=null;var pending=false;var empty=false;
        hud.OnlinePlayersRequested+=async ()=>
        {
            if(pending)return;pending=true;hud.UpdateOnlinePlayers(roster,true,"Refreshing online players…");await Task.Delay(700);
            roster=new(empty?Array.Empty<WorldOnlinePlayer>():new[]{new WorldOnlinePlayer("Preview","Traveler",0,1,""),new("Visitor","Wanderer",0,4,"SUN"),new("Faraway","",0,2,"MOON")});
            empty=!empty;pending=false;hud.UpdateOnlinePlayers(roster,false,null);
        };
    }
}
#endif
