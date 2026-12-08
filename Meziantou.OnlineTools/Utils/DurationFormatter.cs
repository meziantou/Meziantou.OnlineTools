using System.Globalization;

namespace Meziantou.OnlineTools.Utils;

public static class DurationFormatter
{
    /// <summary>Formats a duration for humans, such as <c>45 s</c>, <c>3 min 12 s</c> or <c>1 h 05 min</c>.</summary>
    public static string Format(TimeSpan duration)
    {
        if (duration < TimeSpan.Zero)
        {
            duration = TimeSpan.Zero;
        }

        var totalSeconds = (long)Math.Ceiling(duration.TotalSeconds);
        var hours = totalSeconds / 3600;
        var minutes = totalSeconds / 60 % 60;
        var seconds = totalSeconds % 60;
        if (hours > 0)
            return string.Create(CultureInfo.InvariantCulture, $"{hours} h {minutes:00} min");

        if (minutes > 0)
            return string.Create(CultureInfo.InvariantCulture, $"{minutes} min {seconds:00} s");

        return string.Create(CultureInfo.InvariantCulture, $"{seconds} s");
    }
}
