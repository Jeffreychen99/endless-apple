namespace Endless.Apple.Protocol;

public sealed partial class RechargedWorldState
{
    // This wraps the existing ordered dispatcher; diagnostics never inspect payloads or alter handling.
    private bool ApplyObserved(ReadOnlySpan<byte> body,WorldPipelineTimings? timings,long id)
    {
        var applied=Apply(body);
        timings?.Applied(id);
        return applied;
    }
}
