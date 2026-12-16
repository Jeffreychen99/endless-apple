using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class WeaponArtworkTests
{
    public static int Run(string root,string? previews=null)
    {
        var count=0;void Check(bool value,string message){if(!value)throw new Exception("Weapon artwork: "+message);count++;}
        var art=new WorldArtwork(root);var femaleRaw=new EgfArchive(Path.Combine(root,"gfx","gfx021.egf"));
        var maleRaw=new EgfArchive(Path.Combine(root,"gfx","gfx020.egf"));
        Check(!femaleRaw.HasVisibleBitmap(12501) && femaleRaw.HasVisibleBitmap(12502),"current female source sequence");
        for(var graphic=12501;graphic<=12510;graphic++)
        {
            var actual=art.Archive(21).OptionalBitmap(graphic);var expected=femaleRaw.OptionalBitmap(graphic+1);
            Check(actual is not null && expected is not null && actual.Width==expected.Width && actual.Height==expected.Height
                && actual.Rgba.AsSpan().SequenceEqual(expected.Rgba),"one-hop original female frame "+graphic);
        }
        foreach(var graphic in new[]{12401,12511,12518,12519,12601})
        {
            var actual=art.Archive(21).OptionalBitmap(graphic);var expected=femaleRaw.OptionalBitmap(graphic);
            Check(actual is not null && expected is not null && actual.Rgba.AsSpan().SequenceEqual(expected.Rgba),"unrelated/shooting frame unchanged "+graphic);
        }
        for(var graphic=12501;graphic<=12519;graphic++)
            Check(art.Archive(20).OptionalBitmap(graphic)!.Rgba.AsSpan().SequenceEqual(maleRaw.OptionalBitmap(graphic)!.Rgba),"male frame unchanged "+graphic);
        var gun=Enumerable.Range(1,art.Items.Count).Single(id=>art.Items.Find(id)?.Name=="Lasergun");
        var map=new WorldMap("Weapon fixture",9,9,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray());
        if(previews is not null)Directory.CreateDirectory(previews);
        foreach(var gender in new[]{0,1})foreach(var direction in new[]{0,1,2,3})
        {
            var actor=new WorldActor(1,"Fixture",4,4,direction,gender,0,1,0,10,10,[0,0,0,gun,0]);
            bool Visible(CharacterLayer layer)=>art.Archive(layer.Archive).HasVisibleBitmap(layer.Graphic);
            Check(CharacterAppearance.Standing(actor,art.Items).Any(l=>l.Archive is 20 or 21 && Visible(l)),"held gun all facings/genders");
            for(var frame=0;frame<4;frame++)Check(CharacterAppearance.Walking(actor,frame,art.Items).Any(l=>l.Archive is 20 or 21 && Visible(l)),"walking gun all frames");
            for(var frame=0;frame<2;frame++)Check(CharacterAppearance.Attacking(actor,frame,art.Items,Visible).Any(l=>l.Archive is 20 or 21 && Visible(l)),"existing attack fallback retains gun");
            if(previews is not null)
                File.WriteAllBytes(Path.Combine(previews,$"gun-g{gender}-d{direction}.png"),WorldRenderer.Png(WorldRenderer.Render(map,root,[actor],new(4,4,160,200),art,scale:2)));
        }
        return count;
    }
}
