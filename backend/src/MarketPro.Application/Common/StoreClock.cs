using System;

namespace MarketPro.Application.Common;

/// <summary>
/// The shop runs on a local clock, but every row is stored in UTC. This helper
/// converts between the two so "today", invoice-number dates and report day
/// buckets match what the cashier sees on the wall clock.
/// </summary>
public static class StoreClock
{
    private static TimeZoneInfo Resolve(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return TimeZoneInfo.Utc;
        try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.Utc; }
        catch (InvalidTimeZoneException) { return TimeZoneInfo.Utc; }
    }

    public static DateTime LocalNow(string? tz) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Resolve(tz));

    /// <summary>Start of the local day that contains <paramref name="utc"/>, as UTC.</summary>
    public static DateTime LocalDayStartUtc(string? tz, DateTime? utc = null)
    {
        var zone = Resolve(tz);
        var local = TimeZoneInfo.ConvertTimeFromUtc(utc ?? DateTime.UtcNow, zone);
        var startLocal = DateTime.SpecifyKind(local.Date, DateTimeKind.Unspecified);
        return TimeZoneInfo.ConvertTimeToUtc(startLocal, zone);
    }

    /// <summary>Local date (as a UTC-kind DateTime carrying the local calendar day) for a stored UTC timestamp.</summary>
    public static DateTime LocalDate(DateTime utc, string? tz)
    {
        var zone = Resolve(tz);
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone);
        return DateTime.SpecifyKind(local.Date, DateTimeKind.Utc);
    }

    /// <summary>
    /// A boundary the SPA sends (no offset, e.g. 2026-12-23T00:00:00) is local shop
    /// time; one that already carries Z is taken as UTC.
    /// </summary>
    public static DateTime ToUtcBoundary(DateTime value, string? tz)
    {
        if (value.Kind == DateTimeKind.Utc) return value;
        var zone = Resolve(tz);
        var local = DateTime.SpecifyKind(value, DateTimeKind.Unspecified);
        return TimeZoneInfo.ConvertTimeToUtc(local, zone);
    }
}
