using System.Text.Json;
using Endless.Apple.Protocol;

/// <summary>Opt-in typed evidence, never wire payloads, names, credentials or command keys.</summary>
internal sealed class PlaytestVisibilityTrace
{
    private (int Scene,int X,int Y,int Appearances,int Visibility,int Count)? previous;
    public void Capture(RechargedWorldState world)
    {
        if(!world.Entered || world.TransitionPending || world.Player is not {} player)return;
        var stamp=(world.SceneRevision,player.X,player.Y,world.SceneNpcAppearanceRecords,world.SceneNpcVisibilityUpdates,world.Npcs.Count);
        if(previous==stamp)return;
        previous=stamp;
        Console.WriteLine(JsonSerializer.Serialize(new {
            status="visibility-evidence",receivedUtc=DateTimeOffset.UtcNow,world.CurrentMapId,
            scene=world.SceneRevision,player=new {player.X,player.Y,player.Hp},
            appearances=world.SceneNpcAppearanceRecords,visibilityUpdates=world.SceneNpcVisibilityUpdates,
            visibleIds=world.LastVisibleNpcIds,
            count=world.Npcs.Count,npcs=world.Npcs.OrderBy(n=>n.Id).Take(128).Select(n=>new {n.Id,n.DefinitionId,n.X,n.Y})
        }));
    }
}
