using Endless.Apple.Protocol;
using Endless.Apple.World;
internal static class NpcVisibilityArtworkTests
{
    public static int Run(string root)
    {
        var art=new WorldArtwork(root);var archive=art.Archive(24);var checks=0;var fallbacks=0;var examples=new List<string>();
        var map=new WorldMap("Offline visibility",20,20,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray());
        var camera=new WorldCamera(10,10,320,480);
        var empty=WorldRenderer.Render(map,root,[],camera,art,presentationMilliseconds:1000);
        foreach(var id in Enumerable.Range(1,art.Npcs.Count).Where(art.Npcs.IsCreature).GroupBy(art.Npcs.Graphic).Select(g=>g.First()))
        {
            var graphic=art.Npcs.Graphic(id);if(graphic is <=0 or >1600)continue;
            var basis=(graphic-1)*40+1;
            foreach(var direction in new[]{0,1,2,3})
            {
                var back=direction is 1 or 2;
                for(var frame=0;frame<2;frame++)
                {
                    var requested=basis+(back?14:12)+frame;
                    var selected=NpcBodyArtwork.VisibleGraphic(basis,back,requested,archive.HasVisibleBitmap);
                    if(selected is null)continue;
                    if(!archive.HasVisibleBitmap(selected.Value))throw new Exception("NPC fallback selected blank art");checks++;
                    if(archive.HasVisibleBitmap(requested))continue;
                    fallbacks++;
                    if(examples.Count<12)examples.Add($"{art.Npcs.Name(id)}:{id}/direction{direction}/frame{frame}");
                    var npc=new WorldNpc(1,id,10,10,direction){AttackStartedMilliseconds=1000-frame*80};
                    var image=WorldRenderer.Render(map,root,[],camera,art,npcs:[npc],presentationMilliseconds:1000);
                    if(image.Rgba.AsSpan().SequenceEqual(empty.Rgba))throw new Exception("Known NPC vanished during blank attack frame");checks++;
                }
            }
        }
        Console.WriteLine($"NPC visibility: {fallbacks} blank attack poses use actual body artwork. Examples: {string.Join(", ",examples)}");
        return checks;
    }
}
