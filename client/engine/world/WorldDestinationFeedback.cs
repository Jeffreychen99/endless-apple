namespace Endless.Apple.World;

/// <summary>Keeps a navigation goal through the final confirmed step's visual settlement.</summary>
public static class WorldDestinationFeedback
{
    public static (int X,int Y)? Resolve((int X,int Y)? previous,(int X,int Y)? requested,
        (int X,int Y)? confirmed,ScenePosition? presented)
    {
        if(requested is not null)return requested;
        if(previous is {} goal && confirmed==goal && presented is {} position
            && Math.Abs(position.X-goal.X)+Math.Abs(position.Y-goal.Y)>.001)return previous;
        return null;
    }
}
