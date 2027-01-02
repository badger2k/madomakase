// Mic: all microphones of the PC off and on at once, for the bar's microphone and a shortcut.
//
//   MadomakaseHelper.exe --mic mute | unmute | toggle     toggle also says so in a notice (for a shortcut)
//
// It is Windows' own mute of each device, so programs get silence from all of them, and Windows keeps it over a restart. Nothing
// is ever recorded here. The running helper hears from Windows when one is muted, comes or goes. While all are off, one that is
// plugged in is switched off as well; none is ever switched on but by the command.
// mic.json next to settings.json is for the widget: {"count":2,"muted":true}; muted: there are some, and all of them are off.
// Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

static class Mic
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class DeviceEnumerator { }
    [StructLayout(LayoutKind.Sequential)] struct PropertyKey { public Guid Id; public int Pid; }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, int states, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        [PreserveSig] int RegisterEndpointNotificationCallback(IMMNotificationClient client);
    }
    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection { [PreserveSig] int GetCount(out int count); [PreserveSig] int Item(int index, out IMMDevice device); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        [PreserveSig] int OpenPropertyStore(int access, out IntPtr store);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IAudioEndpointVolumeCallback notify);
        [PreserveSig] int UnregisterControlChangeNotify(IAudioEndpointVolumeCallback notify);
        [PreserveSig] int GetChannelCount(out int count);
        [PreserveSig] int SetMasterVolumeLevel(float db, ref Guid context);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid context);
        [PreserveSig] int GetMasterVolumeLevel(out float db);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(int channel, float db, ref Guid context);
        [PreserveSig] int SetChannelVolumeLevelScalar(int channel, float level, ref Guid context);
        [PreserveSig] int GetChannelVolumeLevel(int channel, out float db);
        [PreserveSig] int GetChannelVolumeLevelScalar(int channel, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }
    [ComVisible(true), Guid("657804FA-D6AD-4496-8A60-352752AF4F89"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAudioEndpointVolumeCallback { [PreserveSig] int OnNotify(IntPtr data); }
    [ComImport, Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMNotificationClient
    {
        [PreserveSig] int OnDeviceStateChanged([MarshalAs(UnmanagedType.LPWStr)] string id, int state);
        [PreserveSig] int OnDeviceAdded([MarshalAs(UnmanagedType.LPWStr)] string id);
        [PreserveSig] int OnDeviceRemoved([MarshalAs(UnmanagedType.LPWStr)] string id);
        [PreserveSig] int OnDefaultDeviceChanged(int flow, int role, [MarshalAs(UnmanagedType.LPWStr)] string id);
        [PreserveSig] int OnPropertyValueChanged([MarshalAs(UnmanagedType.LPWStr)] string id, PropertyKey key);
    }

    static string FilePath { get { return Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "mic.json"); } }

    // those that are plugged in and on in Windows, by their name for Windows
    static Dictionary<string, IAudioEndpointVolume> All(IMMDeviceEnumerator en)
    {
        var all = new Dictionary<string, IAudioEndpointVolume>();
        IMMDeviceCollection found;
        int n;
        if (en.EnumAudioEndpoints(1 /* recording */, 1 /* active */, out found) != 0) return all;
        found.GetCount(out n);
        for (int i = 0; i < n; i++)
        {
            IMMDevice d;
            string id;
            object o;
            var volume = typeof(IAudioEndpointVolume).GUID;
            if (found.Item(i, out d) == 0 && d.GetId(out id) == 0 && d.Activate(ref volume, 23, IntPtr.Zero, out o) == 0) all[id] = (IAudioEndpointVolume)o;
        }
        return all;
    }
    static bool Off_(IAudioEndpointVolume v) { bool m; return v.GetMute(out m) == 0 && m; }
    static bool Set(IAudioEndpointVolume v, bool mute) { var none = Guid.Empty; return v.SetMute(mute, ref none) >= 0; }

    public static bool Off { get { return off; } }                // as the bar shows it

    // The speaker Windows uses now: how loud it was, and how it should be. False: there is none
    public static bool Speaker(int? to, bool? mute, out int was, out bool muted)
    {
        was = 0; muted = false;
        IMMDevice d;
        object o;
        var kind = typeof(IAudioEndpointVolume).GUID;
        if (((IMMDeviceEnumerator)new DeviceEnumerator()).GetDefaultAudioEndpoint(0, 1, out d) != 0 || d.Activate(ref kind, 23, IntPtr.Zero, out o) != 0) return false;
        var v = (IAudioEndpointVolume)o;
        float level;
        if (v.GetMasterVolumeLevelScalar(out level) != 0) return false;
        was = (int)Math.Round(level * 100); muted = Off_(v);
        var none = Guid.Empty;
        if (to != null) v.SetMasterVolumeLevelScalar(Math.Max(0, Math.Min(100, to.Value)) / 100f, ref none);
        if (mute != null) Set(v, mute.Value);
        return true;
    }

    // --mic (a process of its own); works without the running helper, too
    public static int Command(string what)
    {
        if (what != "mute" && what != "unmute" && what != "toggle") return 2;
        var all = All((IMMDeviceEnumerator)new DeviceEnumerator()).Values.ToList();
        bool mute = what == "mute" || what == "toggle" && !all.All(Off_), done = true;
        foreach (var v in all) done &= Set(v, mute);
        if (all.Count == 0) { if (what == "toggle") LayoutToast.Tell("No microphone", "Windows knows none that is plugged in"); return 1; }
        if (!done) LayoutToast.Tell("Not every microphone could be switched", "Look in Windows' sound settings");
        else if (what == "toggle") LayoutToast.Tell(mute ? "Microphones off" : "Microphones on", mute ? "All of them" : "Programs can hear you");
        return done ? 0 : 1;
    }

    // ---------------------------------------------------------------- the running helper
    static readonly object gate = new object();
    static Action<string> log = delegate { };
    static IMMDeviceEnumerator devices;
    static Dictionary<string, IAudioEndpointVolume> known = new Dictionary<string, IAudioEndpointVolume>();
    static readonly Changes changes = new Changes();
    static Timer soon;
    static bool off;                                               // all are: stays so while none is there
    static volatile bool came;

    public static void Start(Action<string> logger)
    {
        log = logger ?? delegate { };
        soon = new Timer(delegate { Look(); });
        came = true;
        // on a thread of the pool: Windows calls back on threads of its own
        ThreadPool.QueueUserWorkItem(delegate
        {
            try { devices = (IMMDeviceEnumerator)new DeviceEnumerator(); devices.RegisterEndpointNotificationCallback(changes); } catch (Exception e) { log(ErrorLog.Add("microphones", e)); return; }
            Look();
        });
    }

    // Windows' calls must return at once, and come several at a time
    sealed class Changes : IMMNotificationClient, IAudioEndpointVolumeCallback
    {
        static int Soon(int ms) { try { soon.Change(ms, Timeout.Infinite); } catch { } return 0; }
        static int Came() { came = true; return Soon(150); }
        public int OnNotify(IntPtr data) { return Soon(30); }
        public int OnDeviceStateChanged(string id, int state) { return Came(); }
        public int OnDeviceAdded(string id) { return Came(); }
        public int OnDeviceRemoved(string id) { return Came(); }
        public int OnDefaultDeviceChanged(int flow, int role, string id) { return 0; }
        public int OnPropertyValueChanged(string id, PropertyKey key) { return 0; }
    }

    static void Look()
    {
        lock (gate)
            try
            {
                if (devices == null) return;
                if (came)
                {
                    came = false;
                    var now = All(devices);
                    foreach (var gone in known.Keys.Where(k => !now.ContainsKey(k)).ToList()) { try { known[gone].UnregisterControlChangeNotify(changes); } catch { } known.Remove(gone); }
                    foreach (var one in now.Where(x => !known.ContainsKey(x.Key)))
                    {
                        if (off && !Off_(one.Value)) log("microphones: a new one, off like the others: " + (Set(one.Value, true) ? "done" : "failed"));
                        one.Value.RegisterControlChangeNotify(changes);
                        known[one.Key] = one.Value;
                    }
                }
                if (known.Count > 0) off = known.Values.All(Off_);
                Publish("{\"count\":" + known.Count + ",\"muted\":" + (known.Count > 0 && off ? "true" : "false") + "}");
            }
            catch (Exception e) { log(ErrorLog.Add("microphones", e)); }
    }

    static void Publish(string json) { BarState.Write(FilePath, json); }
}
