namespace Endless.Apple.Protocol;

/// <summary>A local or confirmed Dash segment for presentation only; never authorizes movement or changes server coordinates.</summary>
public sealed record WorldDashPresentation(int FromX,int FromY,int ToX,int ToY,long StartedMilliseconds)
{
    public const int DurationMilliseconds=200;
}
