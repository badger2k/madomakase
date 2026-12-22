// Lang: the language of winomarchy's own texts, settings.json "language": "en" (default) or "de". Not Windows' language:
// English everywhere unless German was chosen. How dates, times and numbers are written follows Windows' region in both.
// Shared by OmarchyHelper and OmarchySettings. C# 5, ASCII only.
using System;
using System.Globalization;

public static class Lang
{
    public const string Key = "language";
    static bool? de;

    public static bool De { get { if (de == null) de = Json.Get(HelperSettings.Load(), Key) as string == "de"; return de.Value; } }
    public static void Again() { de = null; }                      // after it was changed
    public static string T(string en, string german) { return De ? german : en; }

    // The locale for names of days and months, and the first day of the week. region: the one of Windows, e.g. "fr-FR": its
    // formats are used, but the names are in winomarchy's language.
    public static string Names(string region)
    {
        string own = De ? "de" : "en";
        if ((region ?? "").StartsWith(own + "-", StringComparison.OrdinalIgnoreCase)) return region;
        if (De) return "de-DE";
        try { return new CultureInfo(region).DateTimeFormat.FirstDayOfWeek == DayOfWeek.Monday ? "en-GB" : "en-US"; } catch { return "en-US"; }
    }
}
