// Bluetooth: the state behind the bar's Bluetooth widget (Zebar has no Bluetooth provider), and switching the radio.
//
// Uses Windows' own Bluetooth API (Windows.Devices.Radios / Enumeration, from System32\WinMetadata, present on every
// Windows 10 / 11). Nothing is polled: the radio's StateChanged event and two device watchers (paired classic and
// paired Bluetooth LE devices, with their "connected" property) report changes, and BarState writes them to
// state.json: { "radio": "on" | "off", "connected": [device names] }, or null without a Bluetooth radio.
//
//   OmarchyHelper.exe --bluetooth on|off|toggle      switch the radio (right-click on the bar widget)
//
// Built with /define:BLUETOOTH and references to Windows.Devices.winmd, Windows.Foundation.winmd, System.Runtime.dll and
// System.Runtime.InteropServices.WindowsRuntime.dll (see install.ps1); without them the stub at the end is compiled and the
// widget stays hidden.
// Part of OmarchyHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
#if BLUETOOTH
using Windows.Foundation;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;

static class Bluetooth
{
    const string IsConnected = "System.Devices.Aep.IsConnected";
    class Device { public string Name; public bool Connected; }

    static readonly object gate = new object();
    static readonly Dictionary<string, Device> devices = new Dictionary<string, Device>();
    static readonly List<DeviceWatcher> watchers = new List<DeviceWatcher>();      // keep them alive
    static Radio radio;
    static Action<string> log = delegate { };

    public static void Start(Action<string> logger)
    {
        log = logger ?? delegate { };
        ThreadPool.QueueUserWorkItem(delegate
        {
            try { Watch(); }
            catch (Exception e) { log("bluetooth: " + e.Message); BarState.SetBluetooth(null, new string[0]); }
        });
    }

    // waits for a WinRT operation without System.Runtime.WindowsRuntime (not on every PC); 10 s at most
    static T Wait<T>(IAsyncOperation<T> op)
    {
        for (int i = 0; i < 1000 && op.Status == AsyncStatus.Started; i++) Thread.Sleep(10);
        return op.Status == AsyncStatus.Completed ? op.GetResults() : default(T);
    }

    static Radio FindRadio()
    {
        var radios = Wait(Radio.GetRadiosAsync());
        return radios == null ? null : radios.FirstOrDefault(r => r.Kind == RadioKind.Bluetooth);
    }

    static void Watch()
    {
        radio = FindRadio();
        if (radio == null) { BarState.SetBluetooth(null, new string[0]); log("bluetooth: no radio"); return; }
        radio.StateChanged += (r, o) => Publish();
        var props = new[] { IsConnected };
        foreach (var selector in new[] { BluetoothDevice.GetDeviceSelectorFromPairingState(true), BluetoothLEDevice.GetDeviceSelectorFromPairingState(true) })
        {
            var w = DeviceInformation.CreateWatcher(selector, props);
            w.Added += (s, d) =>
            {
                lock (gate) devices[d.Id] = new Device { Name = d.Name, Connected = Flag(d.Properties) };
                Publish();
            };
            w.Updated += (s, u) =>
            {
                lock (gate)
                {
                    Device x; object v;
                    if (devices.TryGetValue(u.Id, out x) && u.Properties.TryGetValue(IsConnected, out v) && v is bool) x.Connected = (bool)v;
                }
                Publish();
            };
            w.Removed += (s, u) => { lock (gate) devices.Remove(u.Id); Publish(); };
            watchers.Add(w);
            w.Start();
        }
        Publish();
    }

    static bool Flag(IReadOnlyDictionary<string, object> p)
    {
        object v;
        return p != null && p.TryGetValue(IsConnected, out v) && v is bool && (bool)v;
    }

    static void Publish()
    {
        var r = radio;
        if (r == null) return;
        bool on = r.State == RadioState.On;
        List<string> names;
        lock (gate) names = on ? devices.Values.Where(d => d.Connected && !string.IsNullOrEmpty(d.Name)).Select(d => d.Name).Distinct().ToList() : new List<string>();
        BarState.SetBluetooth(on ? "on" : "off", names);
    }

    // --bluetooth on|off|toggle (separate process)
    public static int Set(string what)
    {
        var r = FindRadio();
        if (r == null) return 1;
        bool on = what == "on" || (what == "toggle" && r.State != RadioState.On);
        Wait(Radio.RequestAccessAsync());
        return Wait(r.SetStateAsync(on ? RadioState.On : RadioState.Off)) == RadioAccessStatus.Allowed ? 0 : 1;
    }
}
#else
// built without the Windows Bluetooth API: no state, the bar hides the widget
static class Bluetooth
{
    public static void Start(Action<string> logger) { BarState.SetBluetooth(null, new string[0]); }
    public static int Set(string what) { return 1; }
}
#endif
