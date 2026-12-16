using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class CastingSpriteRuleTests
{
    public static int Run(string? root,string? previews=null)
    {
        var checks=0;
        void Check(bool ok,string why){if(!ok)throw new Exception("Casting pose: "+why);checks++;}
        // Independently transcribed0.4.58 compositor5afc52..5b0554. Fixed
        // command sequence includes held spell resources, both hair parts and foot anchor.
        CharacterLayer[] expected=[new(20,11,-43,-20,false),new(12,1,-15,-13,false),
            new(11,4,-9,-4,false,36,0,18,62),new(14,1,-17,36,false),
            new(16,11,-17,-13,false),new(12,2,-15,-13,false),new(22,11,-24,14,false)];
        var state=new CharacterSpriteState(0,1,0,1,0,1,1,0,1,1,0,false,false);
        Check(CharacterSpriteRules.Casting(state).SequenceEqual(expected),"current ordered front male fixture");
        Check(CharacterSpriteRules.Casting(state with {Direction=3}).SequenceEqual(expected.Select(l=>l with {Flip=true})),"mirrored front fixture");
        CharacterLayer[] rear=[new(21,12,-43,-19,false),new(13,3,-15,-12,false),
            new(11,4,-9,-4,false,18,930,18,62),new(15,2,-17,37,false),
            new(17,12,-17,-12,false),new(13,4,-15,-12,false),new(23,12,-24,15,false)];
        Check(CharacterSpriteRules.Casting(state with {Direction=1,Gender=0,Skin=15}).SequenceEqual(rear),"current ordered rear female fixture");
        Check(CharacterSpriteRules.Casting(state with {Direction=2,Gender=0,Skin=15}).SequenceEqual(rear.Select(l=>l with {Flip=true})),"mirrored rear fixture");
        var mask=CharacterSpriteRules.Casting(state with {Hat=1,HatType=8});
        Check(mask.ToList().FindIndex(l=>l.Archive==18)<mask.ToList().FindLastIndex(l=>l.Archive==12),"mask stays below front hair");
        Check(CharacterSpriteRules.Casting(state with {Hat=1,HatType=9}).All(l=>l.Archive!=12),"hair-hiding hat remains respected");
        Check(CharacterSpriteRules.Casting(state with {ShieldOnBack=true}).First(l=>l.Archive==22) is {Graphic:1,Left:-25,Top:-20},"back equipment retains standing resource and anchor");
        Check(CharacterSpriteRules.Casting(state with {Direction=9}).Count==0,"invalid actor cannot create casting layers");
        var castingActor=new WorldActor(1,"Fixture",4,4,0,1,0,1,0,10,10,[]) {CastStartedMilliseconds=1000};
        Check(!CharacterCastPresentation.Visible(castingActor,999) && CharacterCastPresentation.Visible(castingActor,1000)
            && CharacterCastPresentation.Visible(castingActor,1499) && !CharacterCastPresentation.Visible(castingActor,1500),"bounded dispatch presentation has exact monotonic boundaries");
        Check(!CharacterCastPresentation.Visible(castingActor with {Sitting=true},1100)
            && !CharacterCastPresentation.Visible(castingActor with {Hp=0},1100)
            && !CharacterCastPresentation.Visible(castingActor with {CastStartedMilliseconds=null},1100),"sitting, death and undispatched actors never cast");
        if(root is null)return checks;
        var art=new WorldArtwork(root);var cache=new CharacterPoseCache(art.Items);
        var sheet=art.Archive(11).Bitmap(4);
        Check(sheet.Width==72 && sheet.Height==992,"original casting body sheet has four18x62 cells across16 skin rows");
        foreach(var gender in new[]{0,1})foreach(var direction in new[]{0,1,2,3})foreach(var skin in new[]{0,15})
        foreach(var outfit in new int[][]{[],[1221,1301,1594,958,1151],[1221,1301,1594,1117,1189],[0,0,0,1065,0]})
        {
            var actor=new WorldActor(1,"Fixture",4,4,direction,gender,skin,1,0,10,10,outfit);
            var layers=cache.Get(actor,CharacterPose.Casting);var body=layers.Single(l=>l.Archive==11);
            Check(body.SourceX>=0 && body.SourceX+body.Width<=sheet.Width && body.SourceY>=0 && body.SourceY+body.Height<=sheet.Height,"all facing/gender/skin crops fit original body");
            Check(ReferenceEquals(layers,cache.Get(actor with {Id=2,X=6},CharacterPose.Casting)),"cache reuses immutable appearance across actor identities");
            Check(WorldRenderer.Portrait(actor,art,CharacterPose.Casting).Rgba.Where((_,i)=>i%4==3).Any(a=>a>0),"original-asset cast renders visible pixels");
        }
        var fixtureMap=new WorldMap("Cast fixture",9,9,0,Enumerable.Range(0,14).Select(_=>(IReadOnlyList<MapTile>)Array.Empty<MapTile>()).ToArray());
        var caster=castingActor with {CastStartedMilliseconds=Environment.TickCount64,Equipment=[1221,1301,1594,958,1151]};
        var camera=new WorldCamera(4,4,160,200);
        var castFrame=WorldRenderer.Render(fixtureMap,root,[caster],camera,art);
        var standingFrame=WorldRenderer.Render(fixtureMap,root,[caster with {CastStartedMilliseconds=null}],camera,art);
        Check(!castFrame.Rgba.SequenceEqual(standingFrame.Rgba),"main world renderer consumes casting commands");
        Check(WorldRenderer.Render(fixtureMap,root,[caster with {CastStartedMilliseconds=Environment.TickCount64-1000}],camera,art).Rgba.SequenceEqual(standingFrame.Rgba),"late/background snapshot cannot replay expired casting");
        Check(WorldRenderer.Render(fixtureMap,root,[caster with {AttackStartedMilliseconds=Environment.TickCount64-250}],camera,art).Rgba.SequenceEqual(castFrame.Rgba),"casting suppresses an old melee pose and foreground slash");
        if(previews is not null)
        {
            Directory.CreateDirectory(previews);
            foreach(var gender in new[]{0,1})foreach(var direction in new[]{0,1,2,3})
            foreach(var backItem in new[]{false,true})
            {
                var actor=new WorldActor(1,"Fixture",4,4,direction,gender,0,1,0,10,10,
                    [1221,1301,1594,958,backItem?1189:1151]);
                File.WriteAllBytes(Path.Combine(previews,$"casting-g{gender}-d{direction}-back{backItem}.png"),
                    WorldRenderer.Png(WorldRenderer.Portrait(actor,art,CharacterPose.Casting)));
            }
        }
        return checks;
    }
}
