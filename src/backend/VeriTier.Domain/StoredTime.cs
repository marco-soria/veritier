namespace VeriTier.Domain;

public static class StoredTime
{
    /// <summary>
    /// UTC, cut to microseconds because PostgreSQL keeps no more: a value read back is the value that was written, and
    /// the hash of a stored audit entry still verifies (ADR-0010).
    /// </summary>
    public static DateTimeOffset Cut(DateTimeOffset time) =>
        new(time.UtcTicks - (time.UtcTicks % TimeSpan.TicksPerMicrosecond), TimeSpan.Zero);
}
