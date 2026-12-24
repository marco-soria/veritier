using VeriTier.Domain.CustomerFiles;

namespace VeriTier.Domain.Retention;

/// <summary>Whether a file can be erased now, and on which basis (ADR-0022). Days are counted in UTC.</summary>
public static class ErasureRule
{
    /// <summary>The first check that fails is the answer.</summary>
    /// <param name="updatedAt">Of the file: the last change of a rejected, closed or draft file is what starts its period.</param>
    /// <param name="onRequest">The customer asks for it. Only a draft does not have to wait.</param>
    public static Result<ErasureBasis> Evaluate(
        CustomerFileStatus status, DateTimeOffset updatedAt, bool onRequest, Actor actor, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (!actor.Roles.Contains(Role.Admin))
        {
            return new NotAdmin();
        }

        if (onRequest)
        {
            return status == CustomerFileStatus.Draft ? ErasureBasis.DraftOnRequest : new NotErasable();
        }

        return PeriodOf(status) is { } period && updatedAt < EndOfUpdates(period, now) ? period.Basis : new NotErasable();
    }

    /// <summary>The first day on which the file can be erased. Null in a state without a period.</summary>
    public static DateOnly? DueOn(CustomerFileStatus status, DateTimeOffset updatedAt) =>
        PeriodOf(status) is { } period ? DayOf(updatedAt).AddDays(period.Days) : null;

    /// <summary>A file of this period is due when its last change was before this moment. The database compares with it.</summary>
    public static DateTimeOffset EndOfUpdates(RetentionPeriod period, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(period);
        return new DateTimeOffset(DayOf(now).AddDays(1 - period.Days).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
    }

    public static DateOnly DayOf(DateTimeOffset time) => DateOnly.FromDateTime(time.UtcDateTime);

    private static RetentionPeriod? PeriodOf(CustomerFileStatus status) =>
        RetentionPolicy.Periods.SingleOrDefault(period => period.Status == status);
}
