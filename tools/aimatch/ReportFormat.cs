using System.Globalization;

namespace OpenSWR.AiMatch;

/// <summary>Number formats shared by the report tables (invariant culture).</summary>
static class ReportFormat
{
    /// <summary>The value with two decimals.</summary>
    public static string Fixed2(double v) => v.ToString("F2", CultureInfo.InvariantCulture);

    /// <summary>The whole percent of <paramref name="n"/> in <paramref name="of"/> ("42%"), "-" when of is 0.</summary>
    public static string Percent(int n, int of) =>
        of == 0 ? "-" : (100.0 * n / of).ToString("F0", CultureInfo.InvariantCulture) + "%";

    /// <summary>The percent of <paramref name="n"/> in <paramref name="of"/> with one decimal ("42.0 %"), "-" when of
    /// is 0.</summary>
    public static string Percent1(int n, int of) =>
        of == 0 ? "-" : string.Create(CultureInfo.InvariantCulture, $"{100.0 * n / of:F1} %");
}
