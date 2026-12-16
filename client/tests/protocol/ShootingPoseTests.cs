using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class ShootingPoseTests
{
    public static int Run(string? root,string? previews=null)
    {
        var checks=0;void Check(bool ok,string why){if(!ok)throw new Exception("Shooting pose: "+why);checks++;}
        var catalog=new ItemCatalog();
        var data=new List<byte>("EIF"u8.ToArray());
        data.AddRange(new byte[7]);data.AddRange(new byte[]{5,58,0});
        for(var id=1;id<=766;id++)
        {
            data.Add(2);data.Add((byte)'x');
            var record=Enumerable.Repeat((byte)1,78).ToArray();
            EoWire.Number(10,1).CopyTo(record,3);
            EoWire.Number(id<=253?id-1:0,1).CopyTo(record,4);
            EoWire.Number(1,3).CopyTo(record,47);data.AddRange(record);
        }
        catalog.Append(data.ToArray());
        WorldActor Actor(int id,int gender=0,int direction=0)=>new(1,"Fixture",4,4,direction,gender,0,1,0,10,10,[0,0,0,id,0]);
        for(var subtype=0;subtype<=252;subtype++)
        {
            var actor=Actor(subtype+1);var expected=subtype is 1 or 2 or 3 or 13;
            Check(WeaponPresentation.UsesShooting(actor,catalog)==expected,"current subtype selection "+subtype);
            Check(CharacterAppearance.Attacking(actor,0,catalog).Single(l=>l.Archive==11).Graphic==(expected?7:3),"body selection "+subtype);
            if(expected)Check(WeaponSlash.Layer(actor,catalog) is null,"shooting/instrument pose has no melee slash");
        }
        Check(WeaponPresentation.UsesShooting(Actor(766),catalog),"verified item766 exception");
        Check(!WeaponPresentation.UsesShooting(Actor(767),catalog) && !WeaponPresentation.UsesShooting(Actor(3),null)
            && !WeaponPresentation.UsesShooting(Actor(0),catalog),"unknown metadata never invents a shooting pose");
        checks+=CastingSpriteRuleTests.Run(root,previews);
        if(root is null)return checks;
        var art=new WorldArtwork(root);
        var ranged=Enumerable.Range(1,art.Items.Count).Where(id=>art.Items.Find(id) is {Type:10} item && item.Subtype is 1 or 2 or 3 or 13).ToArray();
        Check(ranged.Length>0 && ranged.Any(id=>art.Items.Find(id)?.Name=="Lasergun" && art.Items.Find(id)?.Subtype==3),"actual current catalog establishes Lasergun subtype3");
        foreach(var id in ranged)foreach(var gender in new[]{0,1})foreach(var direction in new[]{0,1,2,3})
        {
            var actor=Actor(id,gender,direction);var layers=CharacterAppearance.Attacking(actor,0,art.Items);
            Check(layers.Single(l=>l.Archive==11).Graphic==7 && WeaponSlash.Layer(actor,art.Items) is null,"current original-asset shooting selection");
            var body=layers.Single(l=>l.Archive==11);var sheet=art.Archive(11).Bitmap(body.Graphic);
            Check(body.SourceX>=0 && body.SourceX+body.Width<=sheet.Width && body.SourceY+body.Height<=sheet.Height,"current body crop fits original sheet");
            Check(layers.Any(l=>l.Archive is 20 or 21 && art.Archive(l.Archive).HasVisibleBitmap(l.Graphic)),"original shooting weapon resource exists");
            Check(CharacterAppearance.Attacking(actor,1,art.Items).SequenceEqual(CharacterAppearance.Standing(actor,art.Items)),"shooting recovery retains standing layers");
        }
        if(previews is not null)
        {
            Directory.CreateDirectory(previews);
            var map=new WorldMap("Pose fixture",9,9,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray());
            foreach(var name in new[]{"Aeven Small Bow","Bb Gun","Lasergun","Violin"})
            {
                var id=ranged.Single(id=>art.Items.Find(id)?.Name==name);
                foreach(var gender in new[]{0,1})foreach(var direction in new[]{0,1,2,3})
                {
                    var actor=Actor(id,gender,direction) with {AttackStartedMilliseconds=Environment.TickCount64};
                    File.WriteAllBytes(Path.Combine(previews,$"{name.Replace(' ','-')}-g{gender}-d{direction}.png"),
                        WorldRenderer.Png(WorldRenderer.Render(map,root,[actor],new(4,4,160,200),art,scale:2)));
                }
            }
        }
        return checks;
    }
}
