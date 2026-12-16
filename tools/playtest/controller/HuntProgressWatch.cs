namespace Endless.Apple.Playtest;

/// <summary>Progress clocks for one pursuit; movement and damage are distinct evidence.</summary>
public sealed class HuntProgressWatch
{
    private (int X, int Y) position;
    private int? health;
    public long LastHealthProgress { get; private set; }
    public long LastMovementProgress { get; private set; }

    public void Reset(long now, int x, int y, int? targetHealth)
    {
        position = (x, y);
        health = targetHealth;
        LastHealthProgress = LastMovementProgress = now;
    }

    public void Observe(long now, int x, int y, int? targetHealth)
    {
        if (position != (x, y)) { position = (x, y); LastMovementProgress = now; }
        if (health != targetHealth) { health = targetHealth; LastHealthProgress = now; }
    }

    public static bool BatchReady(int attacks, int? limit, int? healAtMissingHp, int missingHp)
        => limit is {} maximum && attacks > 0 &&
           (attacks >= maximum || healAtMissingHp is {} deficit && missingHp >= deficit);

    public string? StallCause(long now, int attacks, bool adjacent)
    {
        if (attacks >= 40) return "attack-limit";
        if (!adjacent && now-LastMovementProgress > 12000) return "movement-progress-timeout";
        if (adjacent && now-Math.Max(LastHealthProgress, LastMovementProgress) > 12000) return "health-progress-timeout";
        return null;
    }
}
