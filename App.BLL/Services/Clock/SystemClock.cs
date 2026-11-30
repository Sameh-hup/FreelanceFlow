namespace App.BLL.Services.Clock;

public class SystemClock : IClock
{
    private static readonly TimeZoneInfo CairoTimeZone = GetCairoTimeZone();

    public DateTime UtcNow => DateTime.UtcNow;

    public DateOnly UtcToday => DateOnly.FromDateTime(DateTime.UtcNow);

    public DateOnly CairoToday => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, CairoTimeZone));

    private static TimeZoneInfo GetCairoTimeZone()
    {
        foreach (var id in new[] { "Egypt Standard Time", "Africa/Cairo" })
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            }
            catch (TimeZoneNotFoundException) { }
            catch (InvalidTimeZoneException) { }
        }

        // No tz database on this machine (for example a minimal container): fall back to a fixed UTC+2.
        return TimeZoneInfo.CreateCustomTimeZone("Cairo-fixed", TimeSpan.FromHours(2), "Cairo (UTC+2)", "Cairo (UTC+2)");
    }
}
