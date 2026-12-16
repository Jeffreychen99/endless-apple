using Endless.Apple.Protocol;

namespace Endless.Apple.World;

internal static class WorldNpcVisibility
{
    internal static int Opacity(WorldNpc npc,int mode,WorldActor? viewer,long now)
    {
        var opacity=npc.DeathOpacity(now);
        if(mode==0 || viewer is null || npc.DiedMilliseconds is not null ||
            npc.AttackPhase(now)>=0 || npc.ScenePose?.Active(now)==true)return opacity;

        var distance=Math.Abs(viewer.X-npc.X)+Math.Abs(viewer.Y-npc.Y);
        if(mode==1 || mode==2 && distance>2)return 0;
        if(mode!=3)return opacity;

        // 411134–4111be uses a 30% floor and a one-in-ten 75% flicker.
        // Sample once per actor tick so extra native paints cannot speed it up.
        var percent=Math.Max(30,100-10*distance);
        var sample=unchecked((uint)(now/RechargedWorldState.ActorTickMilliseconds)*0x9e3779b9u+(uint)npc.Id);
        sample^=sample>>16;sample*=0x7feb352du;sample^=sample>>15;
        var alpha=(int)Math.Round(opacity*percent*.01);
        return sample%10==0?(int)Math.Round(alpha*.75):alpha;
    }
}
