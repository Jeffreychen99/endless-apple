using EndlessClient.Rendering.Sprites;

namespace Endless.Apple.World;

/// <summary>Resolved current-asset appearance values; no actor identity, position, catalog or texture ownership.</summary>
public readonly record struct CharacterSpriteState(int Direction,int Gender,int Skin,int HairStyle,int HairColor,
    int Boots,int Armor,int Hat,int Weapon,int Shield,int HatType,bool ShieldOnBack,bool UsesShooting);

/// <summary>
/// Pure sprite commands adapted from desktop CharacterSpriteCalculator and property renderers.
/// Resource strides, body crops and offsets retain the verified current-server asset layout.
/// Callers own animation timing, artwork loading, visibility fallbacks and command caching.
/// </summary>
public static class CharacterSpriteRules
{
    public static int HairGraphic(int style,int color,int back=0)=>style is >0 and <=300 && color is >=0 and <12
        ? (style-1)*48+color*4+1+back*2:0;

    // Current5b0554..5b0b0a/6ecfd8: mounted body8,22x58 crops;
    // boots+16 and armor+22. The mount and rider lift are separate layers.
    public static IReadOnlyList<CharacterLayer> Riding(CharacterSpriteState actor)
    {
        var back=actor.Direction is 1 or 2?1:0;
        return Standing(actor).Where(l=>l.Archive is not (20 or 21) && (l.Archive is not (22 or 23) || actor.ShieldOnBack)).Select(l=>l.Archive switch
        {
            11=>l with {Graphic=8,Left=-13,Top=1+actor.Gender,SourceX=actor.Gender*44+back*22,SourceY=actor.Skin*58,Width=22,Height=58},
            14 or 15=>l with {Graphic=l.Graphic+16,Top=l.Top-5},
            16 or 17=>l with {Graphic=l.Graphic+22,Top=l.Top+1},
            12 or 13 or 18 or 19=>l with {Top=l.Top+1},
            _=>l
        }).ToArray();
    }
    // MonoGame sitting frame selection and floor offsets, adapted to current archives.
    public static IReadOnlyList<CharacterLayer> Sitting(CharacterSpriteState actor)
    {
        var back=actor.Direction is 1 or 2;var g=actor.Gender;
        // The floor sheet places two skin rows' heads one pixel lower.
        var headLeft=(back?g-1:-3)-(back && g==1 && actor.Skin==7?1:0);
        var headTop=(back?21:18)+g+(actor.Skin is 11 or 12?1:0);
        return Standing(actor).Where(l=>l.Archive is not (20 or 21)).Select(l=>l.Archive switch
        {
            11=>l with {Graphic=6,Left=-17-(back?0:g),Top=(back?23:20)-g,
                SourceX=(g*2+(back?1:0))*24,SourceY=actor.Skin*43,Width=24,Height=43},
            14 or 15=>l with {Graphic=l.Graphic+14,Left=l.Left-(back?2:3)-(back?0:1-g),Top=l.Top+(back?g:4+2*g)},
            16 or 17=>l with {Graphic=l.Graphic+18,Left=l.Left+(back?-2+g:-4+g),Top=l.Top+(back?15:12)+g},
            // Match the head displacement in gfx011/6 relative to the standing crop.
            12 or 13 or 18 or 19=>l with {Left=l.Left+headLeft,Top=l.Top+headTop},
            22 or 23 when actor.ShieldOnBack
                =>l with {Left=l.Left-(back?1:3),Top=l.Top+(back?21:18)+2*g},
            22 or 23=>l with {Graphic=l.Graphic+18},
            _=>l
        }).ToArray();
    }

    // Desktop SitChair uses body5, boots13/14 and armor17/18. Current
    // gfx011/5 keeps24x52 crops with16 skin rows; floor sitting is distinct.
    public static IReadOnlyList<CharacterLayer> ChairSitting(CharacterSpriteState actor)
    {
        var back=actor.Direction is 1 or 2;var g=actor.Gender;
        // The male ghost's rear head sits another pixel left in the chair crop.
        var headLeft=back && g==1 && actor.Skin==7?-4:-3;
        return Standing(actor).Where(l=>l.Archive is not (20 or 21) && (l.Archive is not (22 or 23) || actor.ShieldOnBack)).Select(l=>l.Archive switch
        {
            11=>l with {Graphic=5,Left=-17-(back?1:g),Top=(back?13:11)-g,
                SourceX=(g*2+(back?1:0))*24,SourceY=actor.Skin*52,Width=24,Height=52},
            14 or 15=>l with {Graphic=l.Graphic+12,Left=l.Left-3,Top=l.Top+(back?-3:2)},
            16 or 17=>l with {Graphic=l.Graphic+16,Left=l.Left-1,Top=l.Top+(back?2:0)},
            12 or 13 or 18 or 19=>l with {Left=l.Left+headLeft,Top=l.Top+(back?11:9)+g},
            22 or 23 when actor.ShieldOnBack=>l with {Left=l.Left-3,Top=l.Top+(back?11:9)+g},
            _=>l
        }).ToArray();
    }

    // Current0.4.58: body crop6ecdc4, composition5afc52..5b0554.
    // Unlike classic MonoGame, current casting retains weapon resources11/12.
    // This describes one pose only; activation and timing belong to the caller.
    public static IReadOnlyList<CharacterLayer> Casting(CharacterSpriteState actor)
    {
        var back=actor.Direction is 1 or 2?1:0;
        return Standing(actor).Select(layer=>layer.Archive switch
        {
            11=>layer with {Graphic=4,Top=-4,SourceX=actor.Gender*36+back*18,
                SourceY=actor.Skin*62,Width=18,Height=62},
            16 or 17 or 20 or 21=>layer with {Graphic=layer.Graphic+10},
            22 or 23 when !actor.ShieldOnBack=>layer with {Graphic=layer.Graphic+10},
            _=>layer
        }).ToArray();
    }

    // Earlier asset-compatible executable: crop6ea28c, sequences5aab2f/5aab67.
    // Current0.4.58 walking crop is6ecc58.
    public static IReadOnlyList<CharacterLayer> Walking(CharacterSpriteState actor,int frame)
    {
        if (frame is < 0 or > 3) throw new ArgumentOutOfRangeException(nameof(frame));
        var back = actor.Direction is 1 or 2 ? 1 : 0;
        return Standing(actor).Select(layer => layer.Archive switch
        {
            11 => layer with { Graphic=2,Left=-13-actor.Gender,SourceX=actor.Gender*208+back*104+frame*26,
                SourceY=actor.Skin*61,Width=26,Height=61 },
            12 or 13 or 18 or 19 => layer with { Top=layer.Top+1 },
            14 or 15 or 16 or 17 or 20 or 21 => layer with { Graphic=layer.Graphic-back+2+back*4+frame },
            22 or 23 when !actor.ShieldOnBack
                => layer with { Graphic=layer.Graphic-back+2+back*4+frame },
            _ => layer
        }).ToArray();
    }

    // Original gfx011/3 is 192x928: two 24x58 frames per facing/gender,
    // sixteen skin rows. Earlier executable crop6ea348, placement5ac3ea..5ac963;
    // current0.4.58 crop6ecd14.
    // Wind-up boots are standing; only the strike uses the +10 boot resource.
    public static IReadOnlyList<CharacterLayer> Attacking(CharacterSpriteState actor,int frame)
    {
        if(frame is <0 or >1)throw new ArgumentOutOfRangeException(nameof(frame));
        var back=actor.Direction is 1 or 2 ? 1 : 0;
        if(actor.UsesShooting)
            return RangedAttack(actor,frame);
        var layers=Standing(actor).Select(layer=>layer.Archive switch
        {
            11 => layer with { Graphic=3,Left=frame==0?-13-actor.Gender:-11+actor.Gender,SourceX=actor.Gender*96+back*48+frame*24,
                SourceY=actor.Skin*58,Width=24,Height=58 },
            14 or 15 => frame==0?layer:layer with { Graphic=layer.Graphic+10 },
            16 or 17 => layer with { Graphic=layer.Graphic-back+12+back*2+frame },
            20 or 21 => layer with { Graphic=layer.Graphic-back-1+(int)WeaponSpriteType.SwingFrame1+back*2+frame },
            22 or 23 when actor.ShieldOnBack
                => layer with {Graphic=layer.Graphic+2,Left=layer.Left-(frame==1?2:0)},
            22 or 23 => layer with { Graphic=layer.Graphic-back+12+back*2+frame },
            12 or 13 or 18 or 19 when frame==1 => layer with {Left=layer.Left-2+(back==1?actor.Gender*2:0),Top=layer.Top+(back==1?1:5)- (back==0?actor.Gender:0)},
            _ => layer
        }).ToList();
        // A front-facing strike has TWO weapon parts: frame 14 behind the body
        // and frame 17 in front. Omitting the latter hides the grip/blade under armor.
        if(frame==1 && back==0)
        {
            var weapon=layers.FirstOrDefault(l=>l.Archive is 20 or 21);
            if(weapon is not null)layers.Add(weapon with {Graphic=weapon.Graphic-(int)WeaponSpriteType.SwingFrame2+(int)WeaponSpriteType.SwingFrame2Spec});
        }
        return layers;
    }

    private static IReadOnlyList<CharacterLayer> RangedAttack(CharacterSpriteState actor,int frame)
    {
        // Desktop CharacterSpriteCalculator: shooting uses body 7, weapon 18/19,
        // armor 21/22 and back-item 3/4, followed by the standing recovery pose.
        if(frame==1)return Standing(actor);
        var back=actor.Direction is 1 or 2?1:0;
        return Standing(actor).Select(layer=>layer.Archive switch
        {
            11=>layer with {Graphic=7,SourceX=actor.Gender*50+back*25,SourceY=actor.Skin*58,Width=25,Height=58,Left=-18+back*2-actor.Gender*2,Top=1-back},
            14 or 15=>layer with {Graphic=layer.Graphic+10,Left=layer.Left-(back==0?5+actor.Gender:3+4*actor.Gender)},
            16 or 17=>layer with {Graphic=layer.Graphic+20,Left=layer.Left-(back==0?6:4),Top=layer.Top+1-back},
            20 or 21=>layer with {Graphic=layer.Graphic-1+(int)WeaponSpriteType.Shooting,Left=layer.Left-(back==0?6:4),Top=layer.Top+1-back},
            12 or 13 or 18 or 19=>layer with {Left=layer.Left-1-2*actor.Gender,Top=layer.Top+(back==0?actor.Gender:0)},
            22 or 23 when actor.ShieldOnBack
                =>layer with {Graphic=layer.Graphic+2,Left=layer.Left-1-2*actor.Gender},
            22 or 23=>layer with {Graphic=layer.Graphic-back+12+back*2},
            _=>layer
        }).ToArray();
    }

    // Earlier asset-compatible executable: resource arithmetic 0x5a88be..0x5a891c;
    // archive selection 0x5a8588; standing placement 0x5a9078..0x5a92c4.
    public static IReadOnlyList<CharacterLayer> Standing(CharacterSpriteState actor)
    {
        if (actor.Gender is < 0 or > 1 || actor.Skin is < 0 or > 15 || actor.Direction is < 0 or > 3) return [];
        var layers = new List<CharacterLayer>();
        var back = actor.Direction is 1 or 2 ? 1 : 0;
        var flip = actor.Direction is 2 or 3;
        var genderArchive = actor.Gender == 1 ? 0 : 1;
        var hat = actor.Hat;
        var weapon = actor.Weapon;
        var shield = actor.Shield;
        var hatType = actor.HatType;
        var shieldBack = actor.ShieldOnBack;
        var hideHair = hatType == 9 || hat is >= 16 and <= 21 or 25 or 26 or 28 or 30 or 31 or 34 or 35 or 36 or 37 or 38 or 40 or 41 or 44 or 46 or 47;
        if (weapon is > 0 and <= 145) layers.Add(new(20+genderArchive,(weapon-1)*100+1+back,-43,-19-actor.Gender,flip));
        if (shieldBack && back==0 && shield is > 0 and <= 290)
            layers.Add(new(22+genderArchive,(shield-1)*50+1,-25,-19-actor.Gender,flip));
        var hair = HairGraphic(actor.HairStyle,actor.HairColor,back);
        if (hair > 0 && !hideHair) layers.Add(new(12+genderArchive,hair,-15,-12-actor.Gender,flip));
        layers.Add(new(11,1,-9,0,flip,(actor.Gender*2+back)*18,actor.Skin*58,18,58));
        var boots = actor.Boots;
        var armor = actor.Armor;
        if (boots is > 0 and <= 300) layers.Add(new(14+genderArchive,(boots-1)*40+1+back,-17,37-actor.Gender,flip));
        if (armor is > 0 and <= 280) layers.Add(new(16+genderArchive,(armor-1)*50+1+back,-17,-12-actor.Gender,flip));
        if (hair > 0 && !hideHair) layers.Add(new(12+genderArchive,hair+1,-15,-12-actor.Gender,flip));
        if (hat is > 0 and <= 1450)
        {
            var hatLayer = new CharacterLayer(18+genderArchive,(hat-1)*10+1+back*2,-15,-15-actor.Gender,flip);
            // Face masks sit underneath the front hair layer.
            var frontHair = layers.FindLastIndex(l => l.Archive == 12+genderArchive);
            if (hatType == 8 && frontHair >= 0) layers.Insert(frontHair,hatLayer);
            else layers.Add(hatLayer);
        }
        if (shield is > 0 and <= 290 && (!shieldBack || back==1))
            layers.Add(new(22+genderArchive,(shield-1)*50+1+back,shieldBack ? -25 : -24,(shieldBack ? -19 : 15)-actor.Gender,flip));
        return layers;
    }
}
