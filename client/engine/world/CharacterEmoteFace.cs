using Endless.Apple.Protocol;
namespace Endless.Apple.World;

/// <summary>Desktop face-on-body composition adapted to current gfx011/9's32 rows.</summary>
public static class CharacterEmoteFace
{
    public static CharacterLayer? Layer(WorldActor actor,CharacterLayer body,long now,bool walking)
    {
        if(actor.Direction is not (0 or 3) || actor.Gender is <0 or >1 || actor.Skin is <0 or >15
            || actor.Dead || actor.Emote is not {} emote || emote.FrameAt(now) is not >0)return null;
        var kind=emote.Kind==14?11:emote.Kind;
        if(kind is <1 or >11)return null;
        return new(11,9,body.Left+(actor.Sitting?8:2),body.Top+3-actor.Gender+(walking?1:0),body.Flip,
            (kind-1)*13,(actor.Gender*16+actor.Skin)*14,13,14);
    }
}
