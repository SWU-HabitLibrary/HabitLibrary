using System;
using System.Globalization;

// Todos, growth and energy share a local day beginning at 06:00.
public static class GameDay
{
    public const int BoundaryHour = 6;

    public static DateTime GetDate(DateTime localNow)
    {
        return localNow.AddHours(-BoundaryHour).Date;
    }

    public static string GetKey(DateTime localNow)
    {
        return GetDate(localNow).ToString("yyyyMMdd", CultureInfo.InvariantCulture);
    }

    public static bool TryParseKey(string key, out DateTime date)
    {
        return DateTime.TryParseExact(key, "yyyyMMdd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out date);
    }

    public static DateTime GetNextBoundaryUtc(DateTime localNow)
    {
        DateTime boundary = localNow.Date.AddHours(BoundaryHour);
        if (boundary <= localNow) boundary = boundary.AddDays(1);
        return boundary.ToUniversalTime();
    }
}
