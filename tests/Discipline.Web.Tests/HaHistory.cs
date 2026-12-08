using System.Globalization;
using System.Web;

namespace Discipline.Web.Tests;

/// <summary>
/// Home Assistant's <c>/api/history/period/&lt;start&gt;</c> as it really answers: only rows between the start and
/// <c>end_time</c>, which defaults to one day after the start.
/// </summary>
internal static class HaHistory
{
    public static string Answer(Uri uri, params (string State, DateTime AtUtc)[] rows)
    {
        static DateTime Parse(string s) =>
            DateTimeOffset.Parse(Uri.UnescapeDataString(s), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal).UtcDateTime;
        var start = Parse(uri.AbsolutePath["/core/api/history/period/".Length..]);
        var end = HttpUtility.ParseQueryString(uri.Query)["end_time"] is { } e ? Parse(e) : start.AddDays(1);
        var inWindow = rows.Where(r => r.AtUtc >= start && r.AtUtc <= end)
            .Select(r => "{\"state\":\"" + r.State + "\",\"last_changed\":\"" + r.AtUtc.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture) + "+00:00\"}");
        return "[[" + string.Join(",", inWindow) + "]]";
    }
}
