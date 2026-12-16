namespace Endless.Apple.Protocol;

/// <summary>Validated resource packet receipt, for optional local diagnostics.</summary>
public sealed record WorldResourceReceipt(int MapId,int Action,long ReceivedMilliseconds,
    IReadOnlyDictionary<int,int> Amounts,int? HarvestResourceId=null);
