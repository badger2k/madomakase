// Fader: makes windows without the focus see-through, or keeps them solid, each as SeeThrough.cs says.
//
// Alacritty's windows are see-through with the focus as well, as set in Settings > Terminal (Terminals.Opacity says why here);
// without the focus they fade from there, by as much as the others do.
// Of all others the window with the focus is always solid. So is, unless it was asked for with Win+O, a window that looks like a game in
// "borderless windowed" mode: one that fills its monitor without being maximised, or has no frame at all. A window that
// was never see-through is not touched; one that was made see-through here and is not to be any more gets rid of the
// "layered" style as well, with which Windows cannot show a game's pictures directly.
// Alacritty without its window bar also gets its border back here (Frame).
// Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

static class Fader
{
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll", SetLastError = true)] static extern int SetWindowLong(IntPtr h, int i, int v);
    [DllImport("user32.dll")] static extern bool GetLayeredWindowAttributes(IntPtr h, out uint key, out byte alpha, out uint flags);
    [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct MARGINS { public int Left, Right, Top, Bottom; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out RECT r);
    [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref MARGINS m);
    const int GWL_EXSTYLE = -20, WS_EX_LAYERED = 0x80000;
    const uint LWA_ALPHA = 2;

    static Action<string> log = delegate { };
    static readonly object gate = new object();
    static readonly Dictionary<IntPtr, int> done = new Dictionary<IntPtr, int>();      // percent; 100: solid
    static readonly HashSet<IntPtr> framed = new HashSet<IntPtr>();
    static volatile Dictionary<string, object> settings;

    public static void Start(Action<string> logger)
    {
        log = logger ?? delegate { };
        try { using (new InTurn("Config")) if (SeeThrough.TakeOver()) { GlazeIpc.Command("wm-reload-config"); log("see-through: taken over from GlazeWM"); } } catch (Exception e) { log(ErrorLog.Add("see-through", e)); }
        settings = HelperSettings.Load();
        // a game comes to the front: what it is now counts, it may have been an ordinary window before
        Fullscreen.Changed += game => { if (game) ThreadPool.QueueUserWorkItem(delegate { try { Update(GlazeIpc.Monitors()); } catch (Exception e) { log(ErrorLog.Add("see-through", e)); } }); };
    }

    // settings.json changed; the caller has the windows looked at again
    public static void LoadSettings() { if (settings != null) settings = HelperSettings.Load(); }

    // after every change in GlazeWM, with what it answered to "query monitors" (any thread)
    public static void Update(List<object> monitors)
    {
        var s = settings;
        if (s == null || monitors.Count == 0) return;
        int opacity = SeeThrough.Opacity(s), alacritty = Terminals.Opacity(s);
        bool changed = false;
        lock (gate)
        {
            var seen = new HashSet<IntPtr>();
            foreach (var ws in monitors.SelectMany(m => Json.List(Json.Get(m, "children"))))
            {
                string name = Json.Get(ws, "name") as string;
                bool here = SeeThrough.Workspace(s, name);
                foreach (var w in Windows(ws))
                {
                    var h = new IntPtr(Convert.ToInt64(Json.Get(w, "handle") ?? 0L));
                    if (h == IntPtr.Zero || !seen.Add(h)) continue;
                    bool? own = SeeThrough.Window(s, h);
                    bool see = own ?? (here && !SeeThrough.Bare(h));
                    int want = see && !Json.Bool(Json.Get(w, "hasFocus"), false) ? opacity : 100;
                    if (string.Equals(Json.Get(w, "processName") as string, "alacritty", StringComparison.OrdinalIgnoreCase))
                    {
                        bool bare = SeeThrough.Bare(h);
                        Frame(h, !bare);
                        // solid with Win+O, on the whole screen, and maximised: other windows would show through, not the wallpaper
                        if (alacritty < 100 && own != false && !bare && !IsZoomed(h)) { want = Math.Max(20, alacritty * want / 100); see = true; }
                    }
                    try { changed |= Make(h, want, see, Json.Get(w, "id") as string); } catch (Exception e) { log(ErrorLog.Add("see-through", e)); }
                }
            }
            framed.RemoveWhere(h => !seen.Contains(h));
            foreach (var h in done.Keys.Where(h => !seen.Contains(h)).ToList())
            {
                // let go by GlazeWM, but still there
                if (done[h] != 100 && IsWindow(h)) Make(h, 100, false, null);
                done.Remove(h);
            }
        }
        if (changed) Scroller.Repaint();
        Forget(s);
    }

    public static IEnumerable<object> Windows(object container)
    {
        foreach (var c in Json.List(Json.Get(container, "children")))
            if (Json.Get(c, "type") as string == "window") yield return c; else foreach (var w in Windows(c)) yield return w;
    }

    // Windows draws the border GlazeWM colours only around a window with a frame, and Alacritty without its bar has none: one
    // pixel of it is enough, and lies under what Alacritty draws. Not on the whole screen.
    static void Frame(IntPtr h, bool on)
    {
        RECT all, inside;
        if (on == framed.Contains(h) || !GetWindowRect(h, out all) || !GetClientRect(h, out inside)) return;
        if (on && inside.Bottom < all.Bottom - all.Top) return;                      // with its bar: it has a frame
        var m = new MARGINS { Top = on ? 1 : 0 };
        if (DwmExtendFrameIntoClientArea(h, ref m) != 0) return;
        if (on) framed.Add(h); else framed.Remove(h);
    }

    // For the uninstaller: a window with a frame that is see-through as a whole, which is how it is done here
    public static void Solid(IntPtr h)
    {
        int ex = GetWindowLong(h, GWL_EXSTYLE);
        uint key, flags;
        byte alpha;
        if ((ex & WS_EX_LAYERED) == 0 || SeeThrough.Bare(h) || !GetLayeredWindowAttributes(h, out key, out alpha, out flags) || flags != LWA_ALPHA || alpha == 255) return;
        if (SetLayeredWindowAttributes(h, 0, 255, LWA_ALPHA)) SetWindowLong(h, GWL_EXSTYLE, ex & ~WS_EX_LAYERED);
    }

    // see: it is one that fades when it has no focus; only then it stays ready for that while it is solid
    static bool Make(IntPtr h, int percent, bool see, string id)
    {
        int ex = GetWindowLong(h, GWL_EXSTYLE), before;
        bool layered = (ex & WS_EX_LAYERED) != 0, known = done.TryGetValue(h, out before);
        uint key, flags = 0;
        byte alpha = 255, want = (byte)Math.Round(percent * 2.55);
        // a window that draws its own transparency: not ours
        if (layered && !GetLayeredWindowAttributes(h, out key, out alpha, out flags)) return false;
        if (!layered && percent == 100) { done[h] = 100; return false; }
        if (layered && (flags & LWA_ALPHA) == 0) alpha = 255;
        bool strip = layered && percent == 100 && !see && (flags & ~LWA_ALPHA) == 0 && (known || alpha != 255);
        if (!strip && layered && alpha == want) { done[h] = percent; return false; }
        bool ok = true;
        if (!layered) { SetWindowLong(h, GWL_EXSTYLE, ex | WS_EX_LAYERED); ok = (GetWindowLong(h, GWL_EXSTYLE) & WS_EX_LAYERED) != 0; }
        if (ok) ok = SetLayeredWindowAttributes(h, 0, want, LWA_ALPHA);
        if (ok && strip) SetWindowLong(h, GWL_EXSTYLE, ex & ~WS_EX_LAYERED);
        // a program with more rights than this one: GlazeWM may
        if (!ok && id != null && !(known && before == percent)) ok = GlazeIpc.Command("--id " + id + " set-transparency --opacity " + percent + "%");
        done[h] = percent;
        return ok;
    }

    // windows that are gone are taken off the list in settings.json
    static void Forget(Dictionary<string, object> s)
    {
        var own = Json.Obj(Json.Get(s, SeeThrough.WindowsKey));
        if (own == null || own.Keys.All(Alive)) return;
        var now = HelperSettings.Load();
        own = Json.Obj(Json.Get(now, SeeThrough.WindowsKey));
        if (own == null) return;
        foreach (var k in own.Keys.Where(k => !Alive(k)).ToList()) own.Remove(k);
        if (own.Count == 0) now.Remove(SeeThrough.WindowsKey); else now[SeeThrough.WindowsKey] = own;
        try { HelperSettings.Save(now); } catch (IOException e) { log(ErrorLog.Add("see-through", e)); }         // the next time then
    }

    static bool Alive(string name)
    {
        long h;
        return long.TryParse(name.Split('-')[0], out h) && IsWindow(new IntPtr(h)) && SeeThrough.WindowName(new IntPtr(h)) == name;
    }

    // ---------------------------------------------------------------- --toggle-see-through window | workspace (a process of its own)
    public static int Toggle(string what)
    {
        var s = HelperSettings.Load();
        foreach (var m in GlazeIpc.Monitors().Where(m => Json.Bool(Json.Get(m, "hasFocus"), false)))
        {
            var ws = MonitorLayout.Shown(m);
            string name = Json.Get(ws, "name") as string;
            long monitor = Convert.ToInt64(Json.Get(m, "handle") ?? 0L);
            int number;
            int.TryParse(name, out number);
            if (name == null) return 1;
            bool on;
            if (what == "workspace")
            {
                on = !SeeThrough.Workspace(s, name);
                SeeThrough.SetWorkspace(s, name, on);
            }
            else
            {
                var w = Windows(ws).FirstOrDefault(x => Json.Bool(Json.Get(x, "hasFocus"), false));
                if (w == null) return 1;
                var h = new IntPtr(Convert.ToInt64(Json.Get(w, "handle") ?? 0L));
                bool otherwise = SeeThrough.Workspace(s, name) && !SeeThrough.Bare(h);
                on = !(SeeThrough.Window(s, h) ?? otherwise);
                SeeThrough.SetWindow(s, h, on, otherwise);
            }
            HelperSettings.Save(s);
            LayoutToast.TellSeeThrough(on, what == "workspace" ? (number - 1) % MonitorLayout.PerMonitor + 1 : 0, monitor);
            return 0;
        }
        return 1;
    }
}
