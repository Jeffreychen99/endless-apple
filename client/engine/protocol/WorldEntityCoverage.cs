namespace Endless.Apple.Protocol;

/// <summary>Presentation hint anchored to a full server NPC visibility update, never a safety/collision rule.</summary>
public readonly record struct WorldEntityCoverage(int X,int Y,int Radius)
{
    // Current official server, October28: repeated NPC entries at Manhattan17–18.
    // This measured envelope is not a server-advertised guarantee of completeness.
    public const int CurrentServerNpcRadius=18;
}
