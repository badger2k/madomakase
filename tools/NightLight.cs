// NightLight: Windows' own Night Light (Settings > System > Display) for the bar's widget: on / off and strength.
//
//   MadomakaseHelper.exe --night-light on | off | toggle | <0-100>     a number sets the strength and switches it on
//
// Windows has no public interface for it. It keeps both in the registry (CloudStore) as small binary records and
// applies a changed record at once, also one written by somebody else:
//   43 42 01 00 0A 02 01 00 2A 06 <time> 2A 2B 0E <length> <content> 00 00 00
// <time> is in seconds and has to be newer than the last one, otherwise Windows puts its own record back. The content
// ("43 42 01 00" and fields, Microsoft's Bond compact binary) of the state record has field 0 while it is on; that of
// the settings record has the colour temperature in field 40: 6500 K = strength 0, 1200 K = 100, none = Windows'
// default of 48. Its other fields (the schedule) are kept. A record without content (43 42 01 00 0A 00 26 <time> 00) is one
// that was never set, or reset. Anything that looks different is left alone.
//
// The running helper waits for changes of the two records, whoever made them (Windows' quick settings, the schedule),
// and writes night-light.json next to settings.json, which the widget reads: {"on":true,"strength":48}
// Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

static class NightLight
{
    const string Store = @"Software\Microsoft\Windows\CurrentVersion\CloudStore\Store\DefaultAccount\Current\";
    const string StateKey = Store + @"default$windows.data.bluelightreduction.bluelightreductionstate\windows.data.bluelightreduction.bluelightreductionstate";
    const string SettingsKey = Store + @"default$windows.data.bluelightreduction.settings\windows.data.bluelightreduction.settings";
    const int DefaultStrength = 48, Coldest = 6500, PerPercent = 53, TemperatureField = 40, Int16Type = 15;

    static readonly byte[] Head = { 0x43, 0x42, 1, 0, 0x0A, 2, 1, 0, 0x2A, 6 }, Middle = { 0x2A, 0x2B, 0x0E }, Content = { 0x43, 0x42, 1, 0 }, Empty = { 0x43, 0x42, 1, 0, 0x0A, 0 };
    // what Windows has before anything was changed: no schedule, its hours 21:00 and 7:00
    static readonly byte[] NoState = { 0x43, 0x42, 1, 0, 0 };
    static readonly byte[] NoSettings = { 0x43, 0x42, 1, 0, 0xCA, 0x14, 0x0E, 0x15, 0, 0xCA, 0x1E, 0x0E, 7, 0, 0xCA, 0x32, 0, 0xCA, 0x3C, 0, 0 };

    // ---------------------------------------------------------------- records
    sealed class Record { public long Time; public byte[] Data; }

    static ulong ReadNumber(byte[] d, ref int at)
    {
        ulong v = 0;
        for (int shift = 0; shift < 64; shift += 7)
        {
            byte b = d[at++];
            v |= (ulong)(b & 127) << shift;
            if (b < 128) return v;
        }
        throw new InvalidDataException("number");
    }

    static IEnumerable<byte> Number(ulong v)
    {
        for (; v >= 128; v >>= 7) yield return (byte)(v & 127 | 128);
        yield return (byte)v;
    }

    static bool At(byte[] d, int at, byte[] part) { return at + part.Length <= d.Length && d.Skip(at).Take(part.Length).SequenceEqual(part); }

    // Throws when the record does not look as described above.
    static Record Read(string key, byte[] none)
    {
        byte[] d;
        using (var k = Registry.CurrentUser.OpenSubKey(key)) d = k == null ? null : k.GetValue("Data") as byte[];
        if (d == null || d.Length == 0) return new Record { Data = none };
        int at = Empty.Length;
        if (At(d, 0, Empty))                                                      // nothing set: Windows' defaults
        {
            long since = at < d.Length && d[at++] == 0x26 ? (long)ReadNumber(d, ref at) : 0;
            return new Record { Time = since, Data = none };
        }
        if (!At(d, 0, Head)) throw new InvalidDataException("unknown record");
        at = Head.Length;
        long time = (long)ReadNumber(d, ref at);
        if (!At(d, at, Middle)) throw new InvalidDataException("unknown record");
        at += Middle.Length;
        int length = (int)ReadNumber(d, ref at);
        if (length < Content.Length + 1 || at + length > d.Length || !At(d, at, Content)) throw new InvalidDataException("unknown content");
        return new Record { Time = time, Data = d.Skip(at).Take(length).ToArray() };
    }

    static void Write(string key, Record old, IEnumerable<byte> content)
    {
        var data = content.ToArray();
        long now = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
        var all = Head.Concat(Number((ulong)Math.Max(now, old.Time + 1))).Concat(Middle).Concat(Number((ulong)data.Length)).Concat(data).Concat(new byte[3]);
        using (var k = Registry.CurrentUser.CreateSubKey(key)) k.SetValue("Data", all.ToArray(), RegistryValueKind.Binary);
    }

    // ---------------------------------------------------------------- fields of a content
    static void Field(byte[] d, ref int at, out int id, out int type)
    {
        byte b = d[at++];
        type = b & 31;
        id = b >> 5;
        if (id == 6) id = d[at++];
        else if (id == 7) { id = d[at] | d[at + 1] << 8; at += 2; }
    }

    static void Skip(byte[] d, ref int at, int type)
    {
        switch (type)
        {
            case 2: case 3: case 14: at++; return;                               // bool, 8 bit
            case 4: case 5: case 6: case 15: case 16: case 17: ReadNumber(d, ref at); return;
            case 7: at += 4; return;
            case 8: at += 8; return;
            case 9: { int n = (int)ReadNumber(d, ref at); at += n; return; }
            case 10:
                while (d[at] != 0) { int id, t; Field(d, ref at, out id, out t); Skip(d, ref at, t); }
                at++;
                return;
            default: throw new InvalidDataException("field type " + type);
        }
    }

    // Where the temperature field starts and ends; both the place for it when there is none (fields are in order).
    static void FindTemperature(byte[] d, out int start, out int end, out int kelvin)
    {
        int at = Content.Length;
        kelvin = 0;
        while (d[at] != 0)
        {
            int id, type;
            start = at;
            Field(d, ref at, out id, out type);
            if (id > TemperatureField) { end = start; return; }
            if (id == TemperatureField)
            {
                if (type != Int16Type) throw new InvalidDataException("temperature type " + type);
                ulong v = ReadNumber(d, ref at);
                kelvin = (int)(v >> 1) ^ -(int)(v & 1);
                end = at;
                return;
            }
            Skip(d, ref at, type);
        }
        start = end = at;
    }

    // ---------------------------------------------------------------- on / off, strength
    static bool IsOn(Record state) { return (state.Data[Content.Length] & 31) == 16 && state.Data[Content.Length] >> 5 == 0; }

    static int Strength(Record settings)
    {
        int start, end, kelvin;
        FindTemperature(settings.Data, out start, out end, out kelvin);
        if (kelvin == 0) return DefaultStrength;
        return Math.Max(0, Math.Min(100, (int)Math.Round((Coldest - kelvin) / (double)PerPercent)));
    }

    static void SetOn(bool on)
    {
        var old = Read(StateKey, NoState);
        if (IsOn(old) == on) return;
        var c = Content.AsEnumerable();
        if (on) c = c.Concat(new byte[] { 0x10, 0 });
        c = c.Concat(new byte[] { 0xD0, 0x0A, 2, 0xC6, 0x14 }).Concat(Number((ulong)DateTime.UtcNow.ToFileTimeUtc())).Concat(new byte[1]);
        Write(StateKey, old, c);
    }

    static void SetStrength(int percent)
    {
        var old = Read(SettingsKey, NoSettings);
        int start, end, kelvin;
        FindTemperature(old.Data, out start, out end, out kelvin);
        int want = Coldest - PerPercent * Math.Max(0, Math.Min(100, percent));
        if (kelvin == want) return;
        Write(SettingsKey, old, old.Data.Take(start).Concat(new byte[] { 0xCF, TemperatureField }).Concat(Number((ulong)want * 2)).Concat(old.Data.Skip(end)));
    }

    // --night-light (a process of its own, started by the widget)
    public static int Command(string what)
    {
        using (var one = new Mutex(false, @"Local\MadomakaseHelper.NightLight"))        // a slider sends several in a row
        {
            bool mine = false;
            try
            {
                try { mine = one.WaitOne(3000); } catch (AbandonedMutexException) { mine = true; }
                int percent;
                if (what == "on") SetOn(true);
                else if (what == "off") SetOn(false);
                else if (what == "toggle") SetOn(!IsOn(Read(StateKey, NoState)));
                else if (int.TryParse(what, out percent)) { SetStrength(percent); SetOn(true); }
                else return 2;
                Publish();
                return 0;
            }
            catch { return 1; }
            finally { if (mine) one.ReleaseMutex(); }
        }
    }

    // ---------------------------------------------------------------- for the bar
    static string FilePath { get { return Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "night-light.json"); } }

    // Returns the text written, or why there is none (the widget then only opens Windows' settings).
    static string Publish()
    {
        string json;
        try { json = "{\"on\":" + (IsOn(Read(StateKey, NoState)) ? "true" : "false") + ",\"strength\":" + Strength(Read(SettingsKey, NoSettings)) + "}"; }
        catch (Exception e) { json = "{\"error\":\"" + e.GetType().Name + "\"}"; }
        for (int i = 0; i < 5; i++)
            try
            {
                if (!File.Exists(FilePath) || File.ReadAllText(FilePath) != json) File.WriteAllText(FilePath, json, new UTF8Encoding(false));
                break;
            }
            catch (IOException) { Thread.Sleep(20); }                                 // the bar is reading it
            catch { break; }
        return json;
    }

    [DllImport("advapi32.dll")] static extern int RegNotifyChangeKeyValue(SafeRegistryHandle key, bool subtree, uint filter, SafeWaitHandle done, bool asynchronous);
    const uint REG_NOTIFY_CHANGE_LAST_SET = 4;

    public static void Start(Action<string> log)
    {
        var t = new Thread(delegate() { Watch(log); }) { IsBackground = true, Name = "night light", Priority = ThreadPriority.BelowNormal };
        t.Start();
    }

    static void Watch(Action<string> log)
    {
        string last = null;
        while (true)
        {
            bool waiting = false;
            try
            {
                using (var state = Registry.CurrentUser.OpenSubKey(StateKey))
                using (var settings = Registry.CurrentUser.OpenSubKey(SettingsKey))
                using (var changed = new AutoResetEvent(false))
                {
                    foreach (var k in new[] { state, settings })
                        if (k != null && RegNotifyChangeKeyValue(k.Handle, false, REG_NOTIFY_CHANGE_LAST_SET, changed.SafeWaitHandle, true) == 0) waiting = true;
                    string now = Publish();                                          // after asking: no change is missed
                    if (now != last) log("night light: " + now);
                    last = now;
                    // a minute at most: the records can be created, or replaced, later
                    if (waiting) changed.WaitOne(60000);
                }
            }
            catch (Exception e) { if (last != e.Message) log(ErrorLog.Add("night light", e)); last = e.Message; waiting = false; }
            if (!waiting) Thread.Sleep(10000);
        }
    }
}
