// Corners: square or rounded window corners (Settings > Windows > Borders). settings.json "corners": "square" or "rounded".
//
// GlazeWM's config.yaml says it for the windows it manages (corner_style), the helper for all others (Square in
// MadomakaseHelper.cs). What is chosen in Settings is written into config.yaml here, once; without a choice nothing is
// touched. Our own popups, Settings and the bar stay square: they draw their border themselves.
// Part of MadomakaseHelper and MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

static class Corners
{
    public const string Key = "corners";
    static readonly Regex Style = new Regex(@"(?m)^(\s*corner_style:[^\r\n]*\r?\n\s*enabled:[^\r\n]*\r?\n\s*style:\s*)[""']?(\w+)[""']?");

    // "square", "rounded" or null: never chosen
    public static string Chosen(Dictionary<string, object> s)
    {
        var v = Json.Get(s, Key) as string;
        return v == "square" || v == "rounded" ? v : null;
    }

    static string InConfig()
    {
        try { var m = Style.Match(File.ReadAllText(HelperSettings.GlazeConfig)); return m.Success ? m.Groups[2].Value : "square"; } catch { return "square"; }
    }

    // what the windows have now; without a choice config.yaml counts, somebody may have changed it there
    public static bool Rounded(Dictionary<string, object> s) { return (Chosen(s) ?? InConfig()).EndsWith("rounded", StringComparison.Ordinal); }

    // at 100 % scaling, as Windows draws them
    public static int Radius(Dictionary<string, object> s) { string v = Chosen(s) ?? InConfig(); return v == "rounded" ? 8 : v == "small_rounded" ? 4 : 0; }

    // Returns whether config.yaml changed (GlazeWM has to read it again then).
    public static bool Write(Dictionary<string, object> s)
    {
        string want = Chosen(s), path = HelperSettings.GlazeConfig;
        if (want == null || !File.Exists(path)) return false;
        string text = File.ReadAllText(path), now = Style.Replace(text, m => m.Groups[2].Value == want ? m.Value : m.Groups[1].Value + "\"" + want + "\"");
        if (now == text) return false;
        File.WriteAllText(path, now, new UTF8Encoding(false));
        return true;
    }
}

// How thick window borders are: 1 is Windows' own line, the rest is drawn by the helper (Frames.cs)
static class Borders
{
    public const string Key = "border_width";
    public const int Max = 10;
    public static int Width(Dictionary<string, object> s) { return Math.Max(1, Math.Min(Max, Json.Int(Json.Get(s, Key), 1))); }
}
