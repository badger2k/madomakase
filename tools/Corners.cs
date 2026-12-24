// Corners: square or rounded window corners (Settings > Windows > Borders). settings.json "corners": "square" or "rounded",
// "corner_radius": how round, in pixels at 100 % scaling.
//
// A window itself can only have the three shapes Windows knows: square, 4 px, 8 px. (Cutting it into shape from outside is no
// way out: programs get the title bar of Windows 2000 then, and are cut off while their size changes.) Everything else is the
// outer edge of the border that Frames.cs draws around it, so a thicker border allows rounder corners.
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

    public const string RadiusKey = "corner_radius";

    // the shape for GlazeWM and Windows: "square", "small_rounded", "rounded", or null: never chosen
    public static string Chosen(Dictionary<string, object> s)
    {
        var v = Json.Get(s, Key) as string;
        if (v != "square" && v != "rounded") return null;
        int r = Inner(s);
        return r == 0 ? "square" : r == 4 ? "small_rounded" : "rounded";
    }

    static string InConfig()
    {
        try { var m = Style.Match(File.ReadAllText(HelperSettings.GlazeConfig)); return m.Success ? m.Groups[2].Value : "square"; } catch { return "square"; }
    }

    // without a choice config.yaml counts, somebody may have changed it there
    static int Natural(Dictionary<string, object> s) { string v = Json.Get(s, Key) as string; if (v != "square" && v != "rounded") v = InConfig(); return v == "rounded" ? 8 : v == "small_rounded" ? 4 : 0; }

    // the most that a border of this width can round without the corner of the window showing outside of it, or being too thin there
    public static int Most(int width) { return 8 + 2 * (width - 1); }

    static bool Own(Dictionary<string, object> s) { return Json.Get(s, Key) as string == "rounded" && Json.Int(Json.Get(s, RadiusKey), 0) > 0; }

    // what is seen: the outer edge of window and border. Without a choice as wide all around as at the sides
    public static int Radius(Dictionary<string, object> s)
    {
        int r = Natural(s), width = Borders.Width(s);
        if (r == 0) return 0;
        if (!Own(s)) return r + width - 1;
        r = Math.Max(1, Math.Min(Most(width), Json.Int(Json.Get(s, RadiusKey), 8)));
        return width > 1 ? r : r < 6 ? 4 : 8;                        // the border is Windows' own
    }

    // the window itself: the nearest that Windows can do
    public static int Inner(Dictionary<string, object> s)
    {
        if (!Own(s)) return Natural(s);
        int r = Radius(s) - (Borders.Width(s) - 1);
        return r >= 6 ? 8 : r >= 2 ? 4 : 0;
    }

    // chosen in Settings
    public static void Choose(Dictionary<string, object> s, int radius)
    {
        s[Key] = radius == 0 ? "square" : "rounded";
        if (radius == 0) s.Remove(RadiusKey); else s[RadiusKey] = radius;
    }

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
