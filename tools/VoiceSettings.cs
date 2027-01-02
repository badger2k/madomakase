// VoiceSettings: what is chosen for speaking (Settings > Voice): "voice" in settings.json. Shared by MadomakaseHelper, MadomakaseSettings and mado. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

public static class VoiceSettings
{
    public const string Key = "voice";
    public sealed class Pair { public string Id, Name; public int First, Second; }
    // not every notebook has a right Ctrl. Two keys that do nothing alone, or one that hardly any program uses
    public static readonly Pair[] Pairs = {
        new Pair { Id = "altgr+rctrl", Name = "AltGr + right Ctrl", First = 0xA5, Second = 0xA3 },
        new Pair { Id = "altgr+rshift", Name = "AltGr + right Shift", First = 0xA5, Second = 0xA1 },
        new Pair { Id = "rctrl+rshift", Name = "Right Ctrl + right Shift", First = 0xA3, Second = 0xA1 },
        new Pair { Id = "f9", Name = "F9", First = 0x78 },
        new Pair { Id = "pause", Name = "Pause", First = 0x13 } };
    public static readonly int[] MinuteChoices = { 1, 5, 30, 0 };

    static object Of(Dictionary<string, object> s, string what) { return Json.Get(Json.Get(s, Key), what); }
    public static bool On(Dictionary<string, object> s) { return Json.Bool(Of(s, "on"), false); }
    public static bool Sorts(Dictionary<string, object> s) { return Json.Bool(Of(s, "sort"), true); }
    public static bool Commands(Dictionary<string, object> s) { return Json.Bool(Of(s, "commands"), true); }
    public static bool Changes(Dictionary<string, object> s) { return Json.Bool(Of(s, "change"), true); }
    // how long the engine stays in memory after it was used; 0: until the switch is off
    public static int Minutes(Dictionary<string, object> s) { int m = Json.Int(Of(s, "minutes"), 5); return MinuteChoices.Contains(m) ? m : 5; }
    public static Pair KeysOf(Dictionary<string, object> s) { string id = Of(s, "keys") as string; return Pairs.FirstOrDefault(p => p.Id == id) ?? Pairs[0]; }

    public static void Set(string what, object value)
    {
        var s = HelperSettings.Load();
        var d = Json.Obj(Json.Get(s, Key)) ?? new Dictionary<string, object>();
        d[what] = value;
        s[Key] = d;
        HelperSettings.Save(s);
    }

    // the colours of the theme, for what the helper draws itself
    static string palette = ""; static DateTime read;
    public static void Colours(out Color back, out Color line, out Color text, out Color dim, out Color accent, out Color red)
    {
        try { var at = File.GetLastWriteTimeUtc(HelperSettings.Palette); if (at != read) { palette = File.ReadAllText(HelperSettings.Palette); read = at; } } catch (IOException) { } catch (UnauthorizedAccessException) { }
        Func<string, string, Color> get = (key, other) => { var m = Regex.Match(palette, "\"" + key + "\"\\s*:\\s*\"(#[0-9a-fA-F]{6})\""); return ColorTranslator.FromHtml(m.Success ? m.Groups[1].Value : other); };
        back = get("base_00", "#1c1c1e"); line = get("base_02", "#3f3f41"); dim = get("base_04", "#b0b0b2"); text = get("base_05", "#f5f5f7"); accent = get("base_0d", "#ff9f0a"); red = get("base_08", "#c5564a");
    }
}
