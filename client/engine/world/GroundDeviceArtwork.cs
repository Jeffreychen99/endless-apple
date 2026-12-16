using Endless.Apple.Protocol;
namespace Endless.Apple.World;

internal static class GroundDeviceArtwork
{
    internal readonly record struct Frame(int X,int Y,int Width,int Height,int Left,int Top);
    internal static Frame? Region(WorldGroundDevice device,WorldArtwork art,long now)
    {
        if(device.Kind==GroundDeviceKind.Grave)return new(35+52*device.Graphic,1,51,29,-25,-14);
        if(device.Kind==GroundDeviceKind.Portal)return new((int)(now/250%4)*64,device.Graphic*90,64,90,-36,-76);
        if(device.Kind==GroundDeviceKind.Trap)
        {
            if(art.Skills.Find(device.Graphic) is not {} skill)return null;
            return new(1+22*device.Variant,32+9*Math.Max(0,skill.TrapStyle-1),21,8,-11,-6);
        }
        int frame=(int)(now/250%4);
        return device.Graphic switch
        {
            8=>new(1+34*frame,69,33,48,-17,-32),
            9=>new(1+34*frame,118,33,48,-17,-32),
            12=>new(137,43,40,74,-21,-58),
            _=>null
        };
    }
}
