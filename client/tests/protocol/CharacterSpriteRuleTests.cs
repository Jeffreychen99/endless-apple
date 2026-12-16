using System.Security.Cryptography;
using System.Text.Json;
using Endless.Apple.Protocol;
using Endless.Apple.World;

internal static class CharacterSpriteRuleTests
{
    public static int Run(string? root)
    {
        var checks=0;
        void Check(bool value,string why){if(!value)throw new Exception("Sprite rules: "+why);checks++;}
        var equipment=new[]{1,2,3,4,5};
        var actor=new WorldActor(1,"Fixture",4,4,0,1,0,1,0,10,10,equipment);
        var state=CharacterAppearance.Resolve(actor);
        equipment[3]=99;
        Check(state.Weapon==4,"resolved command inputs snapshot mutable equipment values");
        Check(state==CharacterAppearance.Resolve(actor with {Id=20,Name="Other",X=80,Y=90,Hp=1,Equipment=[1,2,3,4,5]}),
            "identity, coordinates and vitals do not enter sprite rules");
        Check(CharacterSpriteRules.Sitting(state).All(l=>l.Archive is not (20 or 21)),"floor sitting omits held weapons");
        // Translations measured by matching the head pixels in the 0.4.60
        // standing sheet against the floor and chair sheets for all skin rows.
        (int X,int Y)[] floorOffsets=[(-3,18),(-1,21),(-3,19),(0,22)];
        (int X,int Y)[] chairOffsets=[(-3,9),(-3,11),(-3,10),(-3,12)];
        foreach(var skin in Enumerable.Range(0,16))
        foreach(var gender in new[]{0,1})foreach(var direction in new[]{0,1,2,3})
        {
            var seated=state with {Gender=gender,Direction=direction,Skin=skin,HairStyle=1,HairColor=0,Hat=1};
            var headLayers=CharacterSpriteRules.Standing(seated).Where(l=>l.Archive is 12 or 13 or 18 or 19).ToArray();
            var frame=gender*2+(direction is 1 or 2?1:0);
            var (floorX,floorY)=floorOffsets[frame];
            var (chairX,chairY)=chairOffsets[frame];
            if(frame==3 && skin==7){floorX--;chairX--;}
            if(skin is 11 or 12)floorY++;
            foreach(var (pose,dx,dy) in new[]
                {
                    (CharacterSpriteRules.ChairSitting(seated),chairX,chairY),
                    (CharacterSpriteRules.Sitting(seated),floorX,floorY)
                })
            {
                var posedHeadLayers=pose.Where(l=>l.Archive is 12 or 13 or 18 or 19);
                Check(headLayers.Length==3 && posedHeadLayers.SequenceEqual(headLayers.Select(l=>l with {Left=l.Left+dx,Top=l.Top+dy})),
                    $"seated hair and helmet follow the head crop, skin {skin}, gender {gender}, facing {direction}, shift {dx},{dy}");
            }
        }
        var strike=CharacterSpriteRules.Attacking(state,1);
        Check(strike[0].Archive==20 && strike[0].Graphic==314 && strike[^1].Archive==20 && strike[^1].Graphic==317,
            "front melee strike brackets body with rear and foreground weapon commands");
        Check(CharacterSpriteRules.Standing(state with {Direction=4}).Count==0,"invalid facing produces no sprite commands");
        if(root is null)return checks;
        var art=new WorldArtwork(root);
        bool Visible(CharacterLayer l)=>art.Archive(l.Archive).HasVisibleBitmap(l.Graphic);
        // Pre-extraction 0.4.58 fixtures with the measured floor-seated head
        // displacement applied. They cover ordering, crops, offsets and fallbacks.
        foreach(var (label,outfit,expected) in new (string,int[],string)[]
        {
            ("melee/shield",[1221,1301,1594,958,1151],"A847CBC979C4C6CB440EADEC7CA67539397DA244468BAF64F8FFDB4461B40D37"),
            ("bow/back equipment",[1221,1301,1594,1117,1189],"C5F59C77A4D8AB313C3A5C14BD2EC14D3BDCE33CE356E39DDE76064FFA006A39"),
            ("blank Old Choppy strike",[0,0,0,1065,0],"C77260263F2D3EE58483FC851541FDB61F23F8A775BEF7423E1BF807120DEAF4")
        })
        {
            var samples=new List<IReadOnlyList<CharacterLayer>>();
            foreach(var gender in new[]{0,1})foreach(var direction in new[]{0,1,2,3})
            {
                var sample=actor with {Gender=gender,Direction=direction,Equipment=outfit};
                samples.Add(CharacterAppearance.Standing(sample,art.Items));
                samples.Add(CharacterAppearance.Sitting(sample,art.Items));
                for(var f=0;f<4;f++)samples.Add(CharacterAppearance.Walking(sample,f,art.Items));
                for(var f=0;f<2;f++)samples.Add(CharacterAppearance.Attacking(sample,f,art.Items,Visible));
            }
            var actual=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(samples)));
            Check(actual==expected,label+" original-asset pose fixture changed");
        }
        return checks;
    }
}
