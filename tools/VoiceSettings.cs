// VoiceSettings: what is chosen for speaking (Settings > Voice): "voice" in settings.json. Shared by MadomakaseHelper, MadomakaseSettings and mado. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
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

    public static object Of(Dictionary<string, object> s, string what) { return Json.Get(Json.Get(s, Key), what); }
    public static bool On(Dictionary<string, object> s) { return Json.Bool(Of(s, "on"), false); }
    public static bool Sorts(Dictionary<string, object> s) { return Json.Bool(Of(s, "sort"), true); }
    public static bool Commands(Dictionary<string, object> s) { return Json.Bool(Of(s, "commands"), true); }
    public static bool Changes(Dictionary<string, object> s) { return Json.Bool(Of(s, "change"), true); }
    // how long the engine stays in memory after it was used; 0: until the switch is off
    public static int Minutes(Dictionary<string, object> s) { int m = Json.Int(Of(s, "minutes"), 5); return MinuteChoices.Contains(m) ? m : 5; }
    public static string Model(Dictionary<string, object> s) { return Of(s, "model") as string ?? "standard"; }

    // ---- the language, for Whisper; the other models find it out by themselves. "auto": so does Whisper
    public static readonly string[] Languages = { "auto", "de", "en", "fr", "es", "it", "pt", "nl", "pl", "cs", "sk", "hu", "ro", "sv", "da", "no", "fi", "el", "tr", "uk", "ru", "ar", "he", "hi", "ja", "ko", "zh" };
    public static string Language(Dictionary<string, object> s) { string l = Of(s, "language") as string; return Languages.Contains(l) ? l : "auto"; }
    // as the people call it who speak it
    public static string LanguageName(string l)
    {
        if (l == "auto") return Lang.X("Automatic");
        string n = new CultureInfo(l).NativeName;
        int more = n.IndexOf(" (", StringComparison.Ordinal);
        if (more > 0) n = n.Substring(0, more);
        return char.ToUpperInvariant(n[0]) + n.Substring(1);
    }

    // ---- what becomes of a text before it is typed (VoiceText.cs)
    public static bool Fillers(Dictionary<string, object> s) { return Json.Bool(Of(s, "fillers"), true); }
    public static bool Signs(Dictionary<string, object> s) { return Json.Bool(Of(s, "signs"), false); }
    // Write: how it is written; Heard: what the recognition makes of it, several with a comma. None: only large and small letters are put right
    public sealed class Name { public string Write = "", Heard = ""; }
    public const int MostNames = 200;
    public static List<Name> Names(Dictionary<string, object> s)
    {
        return Json.List(Of(s, "words")).Select(w => new Name { Write = One(Json.Get(w, "write"), 60), Heard = One(Json.Get(w, "heard"), 300) }).Where(w => w.Write != "").Take(MostNames).ToList();
    }
    public static void SetNames(IEnumerable<Name> all) { Set("words", all.Select(n => (object)new Dictionary<string, object> { { "write", One(n.Write, 60) }, { "heard", One(n.Heard, 300) } }).ToList()); }
    public static string One(object text, int most) { string t = Regex.Replace(Regex.Replace(text as string ?? "", @"\p{C}", " "), @"\s+", " ").Trim(); return t.Length > most ? t.Substring(0, most).Trim() : t; }
    // Whisper takes names into account that it gets as a text before the sound
    public static string Prompt(Dictionary<string, object> s) { string t = string.Join(", ", Names(s).Select(n => n.Write)); return t == "" ? "" : (t.Length > 400 ? t.Substring(0, t.LastIndexOf(", ", 400, StringComparison.Ordinal)) : t) + "."; }

    public static Pair KeysOf(Dictionary<string, object> s) { string id = Of(s, "keys") as string; return Pairs.FirstOrDefault(p => p.Id == id) ?? Pairs[0]; }

    // Where it shows that it listens: the small popup, the widget on the bar in its place, or both. The widget being there is the setting itself
    public static readonly string[] Places = { "popup", "bar", "both" };
    public static string Place(Dictionary<string, object> s) { return !BarConfig.OnBar(Key) ? "popup" : Json.Bool(Of(s, "both"), false) ? "both" : "bar"; }
    public static void SetPlace(string place)
    {
        Set("both", place == "both");
        BarConfig.Show(Key, place != "popup", "left");                                     // what was done needs room: in the middle all others would jump aside
        BarConfig.Write();
    }

    // The bar pulses while it listens: not, a line at its edge, or all of it
    public static readonly string[] Pulses = { "off", "line", "bar" };
    public static string Pulse(Dictionary<string, object> s) { string p = Of(s, "pulse") as string; return Pulses.Contains(p) ? p : "off"; }
    public static void SetPulse(string pulse) { Set("pulse", pulse); BarConfig.Write(); }

    // A short press of the keys starts it, too, and the next one ends it. Off: nothing is recorded because somebody touched the keys
    public static bool Tap(Dictionary<string, object> s) { return Json.Bool(Of(s, "tap"), true); }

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
