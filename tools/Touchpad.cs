// Touchpad: swipes on a laptop's precision touchpad.
//   three fingers left / right / up / down    focus the window to the right / left / below / above
//   four fingers left / right                 next / previous workspace, empty ones too, from 1 to 10 without wrapping
// Like natural scrolling: windows and workspaces move with the fingers, so a swipe to the left brings the next one.
// Windows has only fixed actions for these swipes, so the helper reads the touchpad's own reports (raw input, next to
// Windows: pointer, scrolling and two-finger gestures are not touched) and recognises them itself. Windows' three- and
// four-finger swipes are switched off meanwhile and put back when this is (settings.json "touchpad_swipes", on by
// default). Reports only come while fingers are on the touchpad; nothing runs without one or while a game is in front.
// Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

// Finds swipes in the positions of the fingers (in mm). One swipe per touch: fires once all fingers have moved far
// enough the same way, then waits until they are lifted.
public class SwipeRecognizer
{
    public struct Contact { public int Id; public double X, Y; }
    const double Distance = 12, Straight = 1.6;               // mm; how much longer than sideways
    const int Gap = 250;                                      // ms without a report: the fingers are gone

    readonly Action<int, string> swipe;                       // fingers, "left" / "right" / "up" / "down"
    readonly Dictionary<int, Contact> from = new Dictionary<int, Contact>();
    bool done;
    int last;

    public SwipeRecognizer(Action<int, string> onSwipe) { swipe = onSwipe; }

    public void Frame(List<Contact> contacts, int time)
    {
        if (unchecked(time - last) > Gap) { from.Clear(); done = false; }
        last = time;
        if (contacts.Count == 0) { from.Clear(); done = false; return; }
        if (done) return;
        // another finger came or went: start again from here
        if (contacts.Count != from.Count || contacts.Any(c => !from.ContainsKey(c.Id)))
        {
            from.Clear();
            foreach (var c in contacts) from[c.Id] = c;
            return;
        }
        if (contacts.Count != 3 && contacts.Count != 4) return;
        double dx = contacts.Average(c => c.X - from[c.Id].X), dy = contacts.Average(c => c.Y - from[c.Id].Y);
        bool across = Math.Abs(dx) > Math.Abs(dy);
        double way = across ? dx : dy, side = across ? dy : dx;
        if (Math.Abs(way) < Distance || Math.Abs(way) < Straight * Math.Abs(side)) return;
        // a pinch or a resting finger is no swipe: every finger goes along
        if (contacts.Any(c => (across ? c.X - from[c.Id].X : c.Y - from[c.Id].Y) * Math.Sign(way) < Math.Abs(way) * 0.4)) return;
        done = true;
        swipe(contacts.Count, across ? (way > 0 ? "right" : "left") : (way > 0 ? "down" : "up"));
    }
}

static class Touchpad
{
    public const string Key = "touchpad_swipes", SavedKey = "touchpad_windows";

    [StructLayout(LayoutKind.Sequential)] struct RAWINPUTDEVICE { public ushort page, usage; public uint flags; public IntPtr hwnd; }
    [StructLayout(LayoutKind.Sequential)] struct DEVICELIST { public IntPtr device; public uint type; }
    [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] d, uint n, uint size);
    [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr h, uint cmd, byte[] data, ref uint size, uint header);
    [DllImport("user32.dll")] static extern uint GetRawInputDeviceList([Out] DEVICELIST[] list, ref uint n, uint size);
    [DllImport("user32.dll")] static extern uint GetRawInputDeviceInfo(IntPtr device, uint cmd, byte[] data, ref uint size);
    [DllImport("hid.dll")] static extern int HidP_GetCaps(byte[] pre, byte[] caps);
    [DllImport("hid.dll")] static extern int HidP_GetValueCaps(int type, byte[] caps, ref ushort n, byte[] pre);
    [DllImport("hid.dll")] static extern int HidP_GetUsageValue(int type, ushort page, ushort link, ushort usage, out uint value, byte[] pre, byte[] report, uint len);
    [DllImport("hid.dll")] static extern int HidP_GetUsages(int type, ushort page, ushort link, ushort[] usages, ref uint n, byte[] pre, byte[] report, uint len);

    const int WM_INPUT = 0xFF, HIDP_OK = 0x00110000;
    const uint RIM_TYPEHID = 2, RID_INPUT = 0x10000003, RIDI_PREPARSED = 0x20000005, RIDI_INFO = 0x2000000b;
    const uint RIDEV_INPUTSINK = 0x100, RIDEV_REMOVE = 1;
    const ushort Digitizer = 0x0D, TouchpadUsage = 5, Tip = 0x42, ContactId = 0x51, ContactCount = 0x54, Desktop = 1, AxisX = 0x30, AxisY = 0x31;

    static Action<string> log = delegate { };
    static Action<int, string> action;
    static Sink sink;
    static bool wanted, reading;

    // Call on the UI thread (message loop). onSwipe runs on a worker thread.
    public static void Start(Action<string> logger, Action<int, string> onSwipe)
    {
        log = logger ?? delegate { };
        action = onSwipe;
        sink = new Sink();
        Fullscreen.Changed += delegate { Read(); };
        LoadSettings();
    }

    // settings.json changed, or at start
    public static void LoadSettings()
    {
        if (sink == null) return;
        try
        {
            bool present = Present(), on = HelperSettings.Flag(HelperSettings.Load(), Key, true);
            wanted = on && present;
            if (present) WindowsSwipes(!on);
            Read();
        }
        catch (Exception e) { log(ErrorLog.Add("touchpad", e)); }
    }

    static void Read()
    {
        bool now = wanted && !Fullscreen.Now;
        if (now == reading) return;
        var d = new[] { new RAWINPUTDEVICE { page = Digitizer, usage = TouchpadUsage, flags = now ? RIDEV_INPUTSINK : RIDEV_REMOVE, hwnd = now ? sink.Handle : IntPtr.Zero } };
        if (RegisterRawInputDevices(d, 1, (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICE)))) reading = now;
        log("touchpad: " + (reading ? "reading swipes" : "not reading"));
    }

    // is there a precision touchpad?
    public static bool Present()
    {
        uint n = 0, size = (uint)Marshal.SizeOf(typeof(DEVICELIST));
        GetRawInputDeviceList(null, ref n, size);
        if (n == 0) return false;
        var list = new DEVICELIST[n];
        if (GetRawInputDeviceList(list, ref n, size) == uint.MaxValue) return false;
        foreach (var d in list.Where(x => x.type == RIM_TYPEHID))
        {
            var info = new byte[32];                          // RID_DEVICE_INFO: size, type, vendor, product, version, usage page, usage
            uint len = 32;
            BitConverter.GetBytes(32).CopyTo(info, 0);
            if (GetRawInputDeviceInfo(d.device, RIDI_INFO, info, ref len) == uint.MaxValue) continue;
            if (BitConverter.ToUInt16(info, 20) == Digitizer && BitConverter.ToUInt16(info, 22) == TouchpadUsage) return true;
        }
        return false;
    }

    // ---------------------------------------------------------------- Windows' own swipes
    // "Three-finger gestures" / "Four-finger gestures" > Swipes in Windows' touchpad settings: 0 = nothing. What was set
    // before is kept in settings.json. Windows may only notice at the next sign-in.
    static readonly string[] Values = { "ThreeFingerSlideEnabled", "FourFingerSlideEnabled" };

    static void WindowsSwipes(bool on)
    {
        var s = HelperSettings.Load();
        var saved = Json.Obj(Json.Get(s, SavedKey));
        if (on == (saved == null)) return;                    // already as wanted
        using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\PrecisionTouchPad"))
        {
            if (!on)
            {
                saved = Values.ToDictionary(v => v, v => (object)Convert.ToInt64(k.GetValue(v, -1)));      // -1: was not set
                s[SavedKey] = saved;
                HelperSettings.Save(s);
                foreach (var v in Values) k.SetValue(v, 0, RegistryValueKind.DWord);
            }
            else
            {
                foreach (var v in Values)
                {
                    int old = Json.Int(Json.Get(saved, v), -1);
                    if (old == -1) k.DeleteValue(v, false); else k.SetValue(v, old, RegistryValueKind.DWord);
                }
                s.Remove(SavedKey);
                HelperSettings.Save(s);
            }
        }
        log("touchpad: Windows' three- and four-finger swipes " + (on ? "back on" : "off"));
    }

    // ---------------------------------------------------------------- reports
    sealed class Sink : NativeWindow
    {
        public Sink() { CreateHandle(new CreateParams { Parent = new IntPtr(-3) /* message-only */ }); }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_INPUT) { try { Input(m.LParam); } catch (Exception e) { log(ErrorLog.Add("touchpad", e)); } }
            base.WndProc(ref m);
        }
    }

    // a touchpad: where its reports have the fingers
    sealed class Pad
    {
        public byte[] Pre;
        public List<ushort> Fingers = new List<ushort>();     // link collections with a contact id
        public ushort CountLink;
        public double MmX, MmY;                               // mm per unit
        public List<SwipeRecognizer.Contact> Frame = new List<SwipeRecognizer.Contact>();
        public int Missing;                                   // contacts of this frame still to come in further reports
        public SwipeRecognizer Swipes;
    }

    static readonly Dictionary<IntPtr, Pad> pads = new Dictionary<IntPtr, Pad>();

    static Pad Open(IntPtr device)
    {
        Pad pad;
        if (pads.TryGetValue(device, out pad)) return pad;
        pads[device] = null;                                  // not usable, unless the rest works
        uint size = 0;
        GetRawInputDeviceInfo(device, RIDI_PREPARSED, null, ref size);
        if (size == 0) return null;
        pad = new Pad { Pre = new byte[size], Swipes = new SwipeRecognizer(OnSwipe) };
        if (GetRawInputDeviceInfo(device, RIDI_PREPARSED, pad.Pre, ref size) == uint.MaxValue) return null;
        var caps = new byte[64];                              // HIDP_CAPS
        if (HidP_GetCaps(pad.Pre, caps) != HIDP_OK) return null;
        ushort n = BitConverter.ToUInt16(caps, 48);           // NumberInputValueCaps
        const int Size = 72;                                  // HIDP_VALUE_CAPS
        var values = new byte[n * Size];
        if (n == 0 || HidP_GetValueCaps(0, values, ref n, pad.Pre) != HIDP_OK) return null;
        for (int i = 0; i < n; i++)
        {
            int at = i * Size;
            ushort page = BitConverter.ToUInt16(values, at), link = BitConverter.ToUInt16(values, at + 6), usage = BitConverter.ToUInt16(values, at + 56);
            if (page == Digitizer && usage == ContactId) pad.Fingers.Add(link);
            if (page == Digitizer && usage == ContactCount) pad.CountLink = link;
            if (page == Desktop && usage == AxisX && pad.MmX == 0) pad.MmX = Millimetres(values, at, 100);
            if (page == Desktop && usage == AxisY && pad.MmY == 0) pad.MmY = Millimetres(values, at, 60);
        }
        if (pad.Fingers.Count == 0 || pad.MmX <= 0 || pad.MmY <= 0) { log("touchpad: no finger positions in its reports"); return null; }
        log("touchpad: " + pad.Fingers.Count + " finger(s) per report, " + pad.MmX.ToString("0.0000") + " x " + pad.MmY.ToString("0.0000") + " mm per unit");
        pads[device] = pad;
        return pad;
    }

    // mm per logical unit, from the physical size the touchpad reports; a typical size when it reports none
    public static double Millimetres(byte[] caps, int at, double typical)
    {
        int exponent = BitConverter.ToInt32(caps, at + 32) & 15, unit = BitConverter.ToInt32(caps, at + 36) & 0xFF;
        double logical = (double)BitConverter.ToInt32(caps, at + 44) - BitConverter.ToInt32(caps, at + 40);
        double physical = (double)BitConverter.ToInt32(caps, at + 52) - BitConverter.ToInt32(caps, at + 48);
        if (logical <= 0) return 0;
        double mm = physical * Math.Pow(10, exponent > 7 ? exponent - 16 : exponent) * (unit == 0x11 ? 10 : unit == 0x13 ? 25.4 : 0);
        return (mm >= 20 && mm <= 400 ? mm : typical) / logical;
    }

    static void Input(IntPtr handle)
    {
        uint size = 0, header = (uint)(8 + 2 * IntPtr.Size);
        GetRawInputData(handle, RID_INPUT, null, ref size, header);
        if (size <= header + 8) return;
        var raw = new byte[size];
        if (GetRawInputData(handle, RID_INPUT, raw, ref size, header) == uint.MaxValue || BitConverter.ToUInt32(raw, 0) != RIM_TYPEHID) return;
        var pad = Open(new IntPtr(IntPtr.Size == 8 ? BitConverter.ToInt64(raw, 8) : BitConverter.ToInt32(raw, 8)));
        if (pad == null) return;
        int length = BitConverter.ToInt32(raw, (int)header), count = BitConverter.ToInt32(raw, (int)header + 4);
        var report = new byte[length];
        for (int i = 0; i < count && header + 8 + (i + 1) * length <= raw.Length; i++)
        {
            Buffer.BlockCopy(raw, (int)header + 8 + i * length, report, 0, length);
            Report(pad, report);
        }
    }

    // One report holds some of the fingers; the first one of a frame says how many there are in all, the others say 0.
    static void Report(Pad pad, byte[] report)
    {
        uint len = (uint)report.Length, total, id, x, y;
        if (HidP_GetUsageValue(0, Digitizer, pad.CountLink, ContactCount, out total, pad.Pre, report, len) != HIDP_OK) return;
        if (total > 0) { pad.Frame.Clear(); pad.Missing = (int)total; }
        if (pad.Missing <= 0) return;
        foreach (ushort link in pad.Fingers)
        {
            if (pad.Missing-- <= 0) break;
            var pressed = new ushort[8];
            uint n = 8;
            if (HidP_GetUsages(0, Digitizer, link, pressed, ref n, pad.Pre, report, len) != HIDP_OK) continue;
            if (!pressed.Take((int)n).Contains(Tip)) continue;                                              // lifted just now
            if (HidP_GetUsageValue(0, Digitizer, link, ContactId, out id, pad.Pre, report, len) != HIDP_OK
                || HidP_GetUsageValue(0, Desktop, link, AxisX, out x, pad.Pre, report, len) != HIDP_OK
                || HidP_GetUsageValue(0, Desktop, link, AxisY, out y, pad.Pre, report, len) != HIDP_OK) continue;
            pad.Frame.Add(new SwipeRecognizer.Contact { Id = (int)id, X = x * pad.MmX, Y = y * pad.MmY });
        }
        if (pad.Missing <= 0) { pad.Missing = 0; pad.Swipes.Frame(pad.Frame.ToList(), Environment.TickCount); }
    }

    // natural scrolling: what comes into view lies on the side the fingers come from
    public static string Opposite(string direction)
    {
        return direction == "left" ? "right" : direction == "right" ? "left" : direction == "up" ? "down" : "up";
    }

    static void OnSwipe(int fingers, string direction)
    {
        log("touchpad: " + fingers + " fingers " + direction);
        ThreadPool.QueueUserWorkItem(delegate { try { action(fingers, direction); } catch (Exception e) { log(ErrorLog.Add("touchpad", e)); } });
    }
}
