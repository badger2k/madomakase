// MoonlightKeys: while a Moonlight stream has the focus, shortcuts with the Windows key go to the other PC (Settings > Windows).
//
// Moonlight can do this itself ("Capture system keyboard shortcuts"): it then takes Win, Ctrl and Alt before GlazeWM here sees
// them, so Win+L and all others only work on the other PC. But it is off at first, and then GlazeWM on this PC takes every
// shortcut it knows. So the setting is switched on in Moonlight, once: who switches it off there afterwards keeps it so.
// settings.json: "moonlight_keys" (on), "moonlight_keys_done": what was last written to Moonlight.
// Part of MadomakaseHelper and MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using Microsoft.Win32;

static class MoonlightKeys
{
    public const string Key = "moonlight_keys", DoneKey = "moonlight_keys_done";
    const string Value = "capturesyskeys";                       // Moonlight's: 0 never, 1 in fullscreen, 2 always
    public static string Place = @"Software\Moonlight Game Streaming Project\Moonlight";

    static int Now()
    {
        try { using (var k = Registry.CurrentUser.OpenSubKey(Place)) { int n; return k != null && int.TryParse(Convert.ToString(k.GetValue(Value)), out n) ? n : 0; } } catch { return 0; }
    }

    static bool Done(Dictionary<string, object> s) { return Json.Get(s, DoneKey) != null && HelperSettings.Flag(s, DoneKey, false) == HelperSettings.Flag(s, Key, true); }

    // what is true now, also when it was changed in Moonlight itself
    public static bool On(Dictionary<string, object> s) { return Done(s) ? Now() != 0 : HelperSettings.Flag(s, Key, true); }

    // chosen in Settings; the helper hears of it and writes it
    public static void Choose(bool on)
    {
        var s = HelperSettings.Load();
        s[Key] = on; s.Remove(DoneKey);
        HelperSettings.Save(s);
    }

    // At the helper's start, after a change in Settings and before a stream. Not while Moonlight runs: it would write its own
    // value over it; then the next time does it.
    public static void Apply()
    {
        var s = HelperSettings.Load();
        if (Done(s)) return;
        using (var k = Registry.CurrentUser.OpenSubKey(Place, true))
        {
            if (k == null) return;                               // never started here
            var running = Process.GetProcessesByName("Moonlight");
            foreach (var p in running) p.Dispose();
            if (running.Length > 0) return;
            bool on = HelperSettings.Flag(s, Key, true);
            if (on != (Now() != 0)) k.SetValue(Value, on ? 2 : 0, RegistryValueKind.DWord);       // "in fullscreen" stays
            s = HelperSettings.Load();
            s[DoneKey] = on;
            HelperSettings.Save(s);
        }
    }

    // for a stream that is started from here
    public static string Argument
    {
        get
        {
            try { Apply(); } catch { }
            return On(HelperSettings.Load()) && Now() == 0 ? " --capture-system-keys always" : "";
        }
    }
}
