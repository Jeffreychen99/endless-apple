using Endless.Apple.Protocol;
namespace Endless.Apple.iOS;

public sealed partial class GameHudView
{
    public event Action? OnlinePlayersRequested;
    public void UpdateOnlinePlayers(WorldOnlinePlayers? value,bool pending,string? message)=>players.UpdateOnline(value,pending,message);
}
