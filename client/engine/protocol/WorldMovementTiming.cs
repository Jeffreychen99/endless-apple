namespace Endless.Apple.Protocol;

/// <summary>Normal walking pace measured from sustained current-server receipts.
/// Shared by local dispatch and presentation; never derived from a single reply's latency.</summary>
public static class WorldMovementTiming
{
    public const int WalkMilliseconds=360;
    public const double WalkSeconds=WalkMilliseconds/1000.0;
}
