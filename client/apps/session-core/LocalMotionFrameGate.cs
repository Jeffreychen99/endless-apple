using Endless.Apple.Protocol;
using Endless.Apple.World;
namespace Endless.Apple.iOS;

/// <summary>Local motion requests fresh presentation independently of durable HUD refreshes.</summary>
internal sealed class LocalMotionFrameGate
{
    private readonly PresentationValue<(int Scene,int Correction,int? Id,int? X,int? Y,int? Direction,WorldDashPresentation? Dash)> value=new();
    internal bool Changed(WorldActor? player,int scene,int correction)=>
        value.Changed((scene,correction,player?.Id,player?.X,player?.Y,player?.Direction,player?.DashPresentation));
    internal static bool Supersedes(WorldFrameInput older,WorldFrameInput newer)
    {
        if(older.PlayerId is null || older.PlayerId!=newer.PlayerId)return false;
        return Stamp(older)!=Stamp(newer);
    }
    private static (int Scene,int Correction,int? X,int? Y,int? Direction,WorldDashPresentation? Dash,long? Sent) Stamp(WorldFrameInput input)
    {
        WorldActor? own=null;
        for(var i=0;i<input.Actors.Length;i++)if(input.Actors[i].Id==input.PlayerId){own=input.Actors[i];break;}
        return (input.SceneRevision,input.MovementCorrectionRevision,input.Destination?.X??own?.X,input.Destination?.Y??own?.Y,
            input.MovementDirection??own?.Direction,own?.DashPresentation,input.LocalStepStartedMilliseconds);
    }
}

