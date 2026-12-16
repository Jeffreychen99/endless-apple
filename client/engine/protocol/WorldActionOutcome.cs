namespace Endless.Apple.Protocol;

/// <summary>Required authoritative recovery, independent of localized status text.</summary>
[Flags]
public enum WorldRecoveryRequirement { None=0,InventoryRefresh=1,PositionRefresh=2 }

/// <summary>Lifecycle evidence. Uncertain never permits replay.</summary>
public enum WorldActionOutcome { Idle,Queued,Sent,Confirmed,Rejected,Canceled,Uncertain }

