namespace Endless.Apple.Protocol;

/// <summary>Shared request budgets. Expiry never authorizes predicted game state.</summary>
internal static class WorldRequestTimeouts
{
    // Retain a deliberate Dash press briefly while its walking step finishes.
    // Input retention budget, not walk speed or Dash animation duration.
    public const int BufferedDashMilliseconds=620;
    public const int InteractionMilliseconds=10000;
    public const int DialogueMilliseconds=5000;
    public const int JournalMilliseconds=5000;
    public const int ShopMilliseconds=5000;
    public static readonly TimeSpan Write=TimeSpan.FromSeconds(5);
    public static readonly TimeSpan Movement=TimeSpan.FromSeconds(2);
    public static readonly TimeSpan Pickup=TimeSpan.FromSeconds(4);
    public static readonly TimeSpan Area=TimeSpan.FromSeconds(60);
}
