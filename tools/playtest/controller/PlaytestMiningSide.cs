namespace Endless.Apple.Playtest;

/// <summary>A local side switch must improve standing safety without lengthening the route.</summary>
public readonly record struct PlaytestMiningSide(int X,int Y,int Reach,int Clearance,int Steps)
{
    public bool Improves(PlaytestMiningSide current)
        =>Steps<=current.Steps && (Reach>current.Reach || Reach==current.Reach && Clearance>current.Clearance);
}
