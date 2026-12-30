// Plop: the sound when a notification comes, a task is due or an answer of the AI widget is ready. Which one, how loud and whether at
// all: Settings > Sound, kept as "sounds" in settings.json. "Plop" is made here and needs no file: a tone that slides up quickly and dies
// away, like a drop. The others are files in the folder sounds, public domain (see the README there). Shared by the helper and Settings.
// C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

static class Plop
{
    [DllImport("winmm.dll")] static extern bool PlaySound(byte[] wave, IntPtr module, uint flags);
    const int Rate = 44100;
    const string Key = "sounds";

    // the file's name is the first one
    public static readonly string[] Ids = { "plop", "polite", "taptap", "glass", "whistle", "chord", "calm", "glisten" };
    public static readonly string[] Names = { "Plop", "Polite", "Tap tap", "Glass", "Whistle", "Chord", "Calm", "Glisten" };

    public static bool Mute(Dictionary<string, object> s) { return Json.Bool(Json.Get(Json.Get(s, Key), "mute"), false); }
    public static int Volume(Dictionary<string, object> s) { return Math.Max(0, Math.Min(100, Json.Int(Json.Get(Json.Get(s, Key), "volume"), 100))); }
    public static string Tone(Dictionary<string, object> s) { string t = Json.Get(Json.Get(s, Key), "tone") as string; return Ids.Contains(t) ? t : Ids[0]; }
    // alarms and timers (Timers.cs) have their own: they ring although notifications are muted
    public static int AlarmVolume(Dictionary<string, object> s) { return Math.Max(10, Math.Min(100, Json.Int(Json.Get(Json.Get(s, Key), "alarm_volume"), 100))); }
    public static string AlarmTone(Dictionary<string, object> s) { string t = Json.Get(Json.Get(s, Key), "alarm_tone") as string; return Ids.Contains(t) ? t : "chord"; }
    public static void Set(string what, object value)
    {
        var s = HelperSettings.Load();
        var d = Json.Obj(Json.Get(s, Key)) ?? new Dictionary<string, object>();
        d[what] = value;
        s[Key] = d;
        HelperSettings.Save(s);
    }

    // Something wants to be noticed: not while the sounds or the notifications are silent. Waits until it is over, a second or two at most
    public static void Ring() { var s = HelperSettings.Load(); if (!Mute(s) && !Notices.Silent(s)) Play(Tone(s), Volume(s)); }

    // Windows' own volume for its sounds comes on top
    public static void Play(string tone, int volume)
    {
        if (volume <= 0) return;
        PlaySound(Wave(tone, volume), IntPtr.Zero, 0x200006);                                // SYSTEM | MEMORY | NODEFAULT
    }

    public static byte[] Wave(string tone, int volume)
    {
        int rate = Rate;
        short[] what = null;
        if (tone != Ids[0]) try { what = Read(Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "sounds", tone + ".wav"), out rate); } catch { }
        if (what == null) { rate = Rate; what = Made(); }                                    // its file is gone: rather the plop than nothing
        // the ear hears half as loud where a quarter is left
        double loud = Math.Min(100, volume) / 100.0;
        loud *= loud;
        // silence before it: a sound device that slept swallows the first moment
        int before = rate * 80 / 1000, after = rate * 100 / 1000, all = before + what.Length + after;
        var m = new MemoryStream();
        var w = new BinaryWriter(m);
        w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + all * 2); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
        w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write(Encoding.ASCII.GetBytes("data")); w.Write(all * 2);
        for (int i = 0; i < all; i++) w.Write((short)(i < before || i >= before + what.Length ? 0 : what[i - before] * loud));
        return m.ToArray();
    }

    static short[] Made()
    {
        var all = new short[Rate * 140 / 1000];
        double turn = 0;
        for (int i = 0; i < all.Length; i++)
        {
            double t = i / (double)Rate;
            turn += 2 * Math.PI * (300 + 420 * Math.Min(1, t / 0.07)) / Rate;
            // it swells for 6 ms and ends at zero, or it would click
            all[i] = (short)(Math.Sin(turn) * Math.Min(1, t / 0.006) * Math.Exp(-t * 32) * Math.Min(1, (all.Length - i) / (Rate * 0.02)) * 0.35 * short.MaxValue);
        }
        return all;
    }

    // our own files only: one channel, 16 bit, five seconds at most
    static short[] Read(string file, out int rate)
    {
        rate = 0;
        if (new FileInfo(file).Length > 2000000) return null;
        var b = File.ReadAllBytes(file);
        if (b.Length < 46 || Encoding.ASCII.GetString(b, 0, 4) != "RIFF" || Encoding.ASCII.GetString(b, 8, 8) != "WAVEfmt " || BitConverter.ToInt16(b, 20) != 1 || BitConverter.ToInt16(b, 22) != 1 || BitConverter.ToInt16(b, 34) != 16) return null;
        rate = BitConverter.ToInt32(b, 24);
        if (rate < 8000 || rate > 96000) return null;
        for (int at = 20 + BitConverter.ToInt32(b, 16); at > 0 && at + 8 <= b.Length; )
        {
            int size = BitConverter.ToInt32(b, at + 4);
            if (size < 0 || size > b.Length - at - 8) return null;
            if (Encoding.ASCII.GetString(b, at, 4) != "data") { at += 8 + size + size % 2; continue; }
            var all = new short[Math.Min(size / 2, rate * 5)];
            Buffer.BlockCopy(b, at + 8, all, 0, all.Length * 2);
            return all;
        }
        return null;
    }
}
