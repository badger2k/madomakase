// VoiceEngine: speech to text on this PC: nothing that is said leaves it. The engine is sherpa-onnx (Apache 2.0, with Microsoft's ONNX Runtime, MIT), the
// model NVIDIA's Parakeet TDT 0.6b v3 (CC BY 4.0), which knows 25 European languages and finds out by itself which one it hears.
//
//   MadomakaseHelper.exe --voice engine        listens to its standard input: a process of its own, as the model needs 1 GB of memory. That is
//                                              free again when it ends, and a fault in it cannot take the helper down
//
// In:  'A' length, sound (16 bit, 16000 a second, one channel); 'E' 0: that was all, answer; 'X' 0: forget it
// Out: 'R' 0: the model is loaded; 'T' length, the text (UTF-8); 'F' length, what went wrong. Lengths: 4 bytes, the lowest first.
// Long speech is taken in pieces, cut where it is quiet, while somebody still speaks: so the answer at the end is quick.
//
// Everything is in %LOCALAPPDATA%\madomakase-voice, about 690 MB, fetched once from Settings > Voice: checked by its checksum, from a second place when the
// first one is gone. Kept in no log and no file: neither the sound nor the text.
// Shared by MadomakaseHelper, MadomakaseSettings and mado. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

public static class VoiceEngine
{
    public const int Rate = 16000;
    public static string Folder { get { return Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(HelperSettings.FilePath)), "madomakase-voice"); } }
    static string At(string name) { return Path.Combine(Folder, name); }

    // ---------------------------------------------------------------- what it needs
    sealed class Part { public string Name; public long Size; public string[] Sums; }
    static Part P(string name, long size, params string[] sums) { return new Part { Name = name, Size = size, Sums = sums }; }
    // each place has its own build of some of them
    static readonly Part[] Parts = {
        P("onnxruntime.dll", 17, "7f66f939a881baf4f46a2216496798edf4a1429878b646d12674aa62f27d8a25"),
        P("sherpa-onnx-c-api.dll", 3, "86c7807d12982aa31c5cae57c686f30df9e5d5db4309b314d1efd5c873a8333c", "2729a0da3fbd20fb4e14e157f7cc0e00af848b55f04121319d445c138aeba214"),
        P("tokens.txt", 0, "d58544679ea4bc6ac563d1f545eb7d474bd6cfa467f0a6e2c1dc1c7d37e3c35d"),
        P("decoder.int8.onnx", 11, "0222a86147299d4dee90edf95b6d13827edb42ad8b7c9cf0b2582f030937c0b5"),
        P("joiner.int8.onnx", 6, "cbd02f3696e9944970111fb439d9c3fd365a80374565f13f2b9c7007d253fc98"),
        P("encoder.int8.onnx", 623, "75746d7d8c3c386eb12e4a853f97bc821c577f2635aba078777ed3466c5dfd2f", "d3b34b1c10a55f1346d8d7d9ab20e162ecda65dc128c3eb46cc80580d5e126ec"),
    };
    // Sum: of an archive; "" for one file of the model, which Parts checks
    sealed class Source { public string Url, File, Sum = ""; public long Size; }
    const string Model = "https://huggingface.co/csukuangfj/sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8/resolve/1b9656b62082e659d631466eedad15e7fa75b2e0/";
    static readonly Source[] Engines = {
        new Source { Url = "https://github.com/k2-fsa/sherpa-onnx/releases/download/v1.13.8/sherpa-onnx-v1.13.8-win-x64-shared-MT-Release-no-tts.tar.bz2", File = "engine.tar.bz2", Sum = "4b0a94f7b5c606b1b64a19a831c2127559e4b3d34e195465ebc7be73d9ed4783", Size = 23 },
        new Source { Url = "https://api.nuget.org/v3-flatcontainer/org.k2fsa.sherpa.onnx.runtime.win-x64/1.13.8/org.k2fsa.sherpa.onnx.runtime.win-x64.1.13.8.nupkg", File = "engine.zip", Sum = "2257c06893d1d90792ea3157606de33a51122d935b6913bed5442d2ffb9e9bd7", Size = 9 },
    };
    static readonly Source Second = new Source { Url = "https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models/sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8.tar.bz2", File = "model.tar.bz2", Sum = "45894326b0394a80b928be7f80dad937e94275acd0ebbd8de356c95f4d539f9d", Size = 466 };
    public const int Megabytes = 690;
    const string Mark = "ready.txt", Version = "1";                                          // all of it was checked

    // Windows on ARM: the helper runs there, but this engine is for x64
    public static bool Fits { get { return Environment.Is64BitOperatingSystem && !string.Equals(Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE"), "ARM64", StringComparison.OrdinalIgnoreCase); } }
    public static bool Ready { get { try { return File.ReadAllText(At(Mark)).Trim() == Version && Parts.All(p => File.Exists(At(p.Name))); } catch (IOException) { return false; } catch (UnauthorizedAccessException) { return false; } } }

    static bool Good(Part p, string file)
    {
        try { if (!File.Exists(file)) return false; using (var f = File.OpenRead(file)) using (var h = SHA256.Create()) return p.Sums.Contains(Hex(h.ComputeHash(f))); }
        catch (IOException) { return false; }
    }
    static string Hex(byte[] b) { return BitConverter.ToString(b).Replace("-", "").ToLowerInvariant(); }

    // the files of the model alone, without the engine: name and where it is
    public static Dictionary<string, string> ModelFiles() { return Parts.Skip(2).ToDictionary(p => p.Name, p => At(p.Name)); }

    // on a thread of its own; now: how far it is, in percent. What was there and is right is not fetched again
    public static void Install(Action<int> now, WaitHandle stop)
    {
        if (!Fits) throw new InvalidOperationException("This needs Windows for 64 bit processors of Intel or AMD");
        Directory.CreateDirectory(Folder);
        var drive = new DriveInfo(Path.GetPathRoot(Folder));
        if (drive.AvailableFreeSpace < 1300L << 20) throw new InvalidOperationException("There is not enough room on the disk: 1.3 GB are needed while it is set up");
        try { File.Delete(At(Mark)); } catch (IOException) { }
        long all = Engines[0].Size + Parts.Skip(2).Sum(p => p.Size), before = 0;
        Action<long, long> say = (done, most) => { if (stop.WaitOne(0)) throw new OperationCanceledException(); now((int)Math.Min(99, (before + Math.Min(done >> 20, most)) * 100 / all)); };

        if (!Parts.Take(2).All(p => Good(p, At(p.Name)))) Try(Engines, s => Archive(s, Parts.Take(2), n => say(n, Engines[0].Size)));
        before = Engines[0].Size;
        bool whole = false;
        foreach (var p in Parts.Skip(2).Reverse())                                            // the large one first: if its place is gone the archive has all
        {
            if (!whole && !Good(p, At(p.Name)))
                try { Single(Model + p.Name, p, n => say(n, p.Size)); }
                catch (OperationCanceledException) { throw; }
                catch (Exception) { Archive(Second, Parts.Skip(2), n => say(n * 4 / 3, 640)); whole = true; }
            before += p.Size;
        }
        foreach (var p in Parts) if (!Good(p, At(p.Name))) throw new InvalidDataException("A file is not what it should be: " + p.Name);
        File.WriteAllText(At(Mark), Version);
        now(100);
    }

    static void Try(Source[] from, Action<Source> what)
    {
        for (int i = 0; ; i++)
            try { what(from[i]); return; }
            catch (OperationCanceledException) { throw; }
            catch (Exception) { if (i == from.Length - 1) throw; }
    }

    static void Single(string url, Part p, Action<long> now)
    {
        string to = At(p.Name + ".new");
        try
        {
            GitHubRelease.Save(url, to, (p.Size + 20) << 20, now);
            if (!Good(p, to)) throw new InvalidDataException("the checksum is another one");
            File.Delete(At(p.Name));
            File.Move(to, At(p.Name));
        }
        finally { Gone(to); }
    }

    static void Archive(Source s, IEnumerable<Part> wanted, Action<long> now)
    {
        string file = At(s.File), into = At("unpack");
        try
        {
            GitHubRelease.Save(s.Url, file, (s.Size + 20) << 20, now);
            using (var f = File.OpenRead(file)) using (var h = SHA256.Create()) if (Hex(h.ComputeHash(f)) != s.Sum) throw new InvalidDataException("the checksum is another one");
            if (Directory.Exists(into)) Directory.Delete(into, true);
            Directory.CreateDirectory(into);
            if (s.File.EndsWith(".zip", StringComparison.Ordinal)) ZipFile.ExtractToDirectory(file, into);
            else
                using (var tar = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "tar.exe"), "-xf \"" + file + "\" -C \"" + into + "\"") { UseShellExecute = false, CreateNoWindow = true }))
                {
                    while (!tar.WaitForExit(300)) try { now(s.Size << 20); } catch (OperationCanceledException) { tar.Kill(); throw; }
                    if (tar.ExitCode != 0) throw new InvalidDataException("the archive could not be unpacked");
                }
            foreach (var p in wanted)
            {
                string found = Directory.GetFiles(into, p.Name, SearchOption.AllDirectories).FirstOrDefault(f => Good(p, f));
                if (found == null) throw new InvalidDataException(p.Name + " is missing in the archive");
                File.Delete(At(p.Name));
                File.Move(found, At(p.Name));
            }
        }
        finally { Gone(file); try { if (Directory.Exists(into)) Directory.Delete(into, true); } catch (IOException) { } }
    }
    static void Gone(string file) { try { File.Delete(file); } catch (IOException) { } catch (UnauthorizedAccessException) { } }

    // only what came from here; the helper has let go of it before (Voice.LoadSettings)
    public static void Remove()
    {
        if (!Directory.Exists(Folder)) return;
        for (int i = 0; ; i++)
            try { Directory.Delete(Folder, true); return; }
            catch (IOException) { if (i == 20) throw; Thread.Sleep(250); }
            catch (UnauthorizedAccessException) { if (i == 20) throw; Thread.Sleep(250); }
    }

    // ---------------------------------------------------------------- the engine itself
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibraryEx(string file, IntPtr none, uint flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Ansi, BestFitMapping = false, ThrowOnUnmappableChar = true)] static extern IntPtr GetProcAddress(IntPtr module, string name);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr FromOne(IntPtr a);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Ends(IntPtr a);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Takes(IntPtr stream, int rate, float[] samples, int count);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Decodes(IntPtr recognizer, IntPtr stream);
    static T Of<T>(IntPtr module, string name) where T : class
    {
        IntPtr p = GetProcAddress(module, "SherpaOnnx" + name);
        if (p == IntPtr.Zero) throw new InvalidDataException("the engine has no " + name);
        return (T)(object)Marshal.GetDelegateForFunctionPointer(p, typeof(T));
    }

    sealed class Ear
    {
        readonly IntPtr recognizer;
        readonly FromOne open, result; readonly Ends close, free; readonly Takes take; readonly Decodes decode;

        public Ear()
        {
            // Windows has an onnxruntime.dll of its own: ours is loaded first, with its whole path, and then counts for the other one
            foreach (var p in Parts.Take(2)) if (!Good(p, At(p.Name))) throw new InvalidDataException("the checksum is another one: " + p.Name);
            const uint onlyThere = 0x100 | 0x800;                                             // its own folder and Windows'
            if (LoadLibraryEx(At("onnxruntime.dll"), IntPtr.Zero, onlyThere) == IntPtr.Zero) throw new InvalidDataException("onnxruntime.dll: " + Marshal.GetLastWin32Error());
            IntPtr m = LoadLibraryEx(At("sherpa-onnx-c-api.dll"), IntPtr.Zero, onlyThere);
            if (m == IntPtr.Zero) throw new InvalidDataException("sherpa-onnx-c-api.dll: " + Marshal.GetLastWin32Error());
            open = Of<FromOne>(m, "CreateOfflineStream"); close = Of<Ends>(m, "DestroyOfflineStream"); take = Of<Takes>(m, "AcceptWaveformOffline");
            decode = Of<Decodes>(m, "DecodeOfflineStream"); result = Of<FromOne>(m, "GetOfflineStreamResult"); free = Of<Ends>(m, "DestroyOfflineRecognizerResult");
            // SherpaOnnxOfflineRecognizerConfig of version 1.13.8 (c-api.h): all empty but these. Another version of the engine: look there again
            IntPtr c = Marshal.AllocHGlobal(4096);
            for (int i = 0; i < 4096; i += 8) Marshal.WriteInt64(c, i, 0);
            Marshal.WriteInt32(c, 0, Rate); Marshal.WriteInt32(c, 4, 80);
            foreach (var x in new[] { new { Where = 8, Text = At("encoder.int8.onnx") }, new { Where = 16, Text = At("decoder.int8.onnx") }, new { Where = 24, Text = At("joiner.int8.onnx") }, new { Where = 104, Text = At("tokens.txt") },
                new { Where = 120, Text = "cpu" }, new { Where = 128, Text = "nemo_transducer" }, new { Where = 528, Text = "greedy_search" } }) Marshal.WriteIntPtr(c, x.Where, Utf8(x.Text));
            Marshal.WriteInt32(c, 112, Environment.ProcessorCount >= 6 ? 4 : 2);
            recognizer = Of<FromOne>(m, "CreateOfflineRecognizer")(c);
            if (recognizer == IntPtr.Zero) throw new InvalidDataException("the model could not be loaded");
        }

        static IntPtr Utf8(string s) { var b = Encoding.UTF8.GetBytes(s + "\0"); IntPtr p = Marshal.AllocHGlobal(b.Length); Marshal.Copy(b, 0, p, b.Length); return p; }

        public string Hear(float[] samples)
        {
            IntPtr s = open(recognizer), r = IntPtr.Zero;
            try
            {
                take(s, Rate, samples, samples.Length);
                decode(recognizer, s);
                r = result(s);
                IntPtr t = r == IntPtr.Zero ? IntPtr.Zero : Marshal.ReadIntPtr(r);
                if (t == IntPtr.Zero) return "";
                int n = 0; while (Marshal.ReadByte(t, n) != 0) n++;
                var b = new byte[n]; Marshal.Copy(t, b, 0, n);
                return Encoding.UTF8.GetString(b).Trim();
            }
            finally { if (r != IntPtr.Zero) free(r); close(s); }
        }
    }

    // ---- sound
    public const int Quiet = 130;                                                            // of 32768: what is never louder is no speech
    public static int Loudest(byte[] b, int length) { int most = 0; for (int i = 0; i + 1 < length; i += 2) most = Math.Max(most, Math.Abs((int)(short)(b[i] | b[i + 1] << 8))); return most; }

    // where to cut: the quietest tenth of a second between the 15th and the 25th second. In samples
    public static int Cut(IList<short> s)
    {
        const int part = Rate / 10;
        int best = 25 * Rate; double least = double.MaxValue;
        for (int at = 15 * Rate; at + part <= 25 * Rate; at += part)
        {
            double sum = 0;
            for (int i = at; i < at + part; i++) sum += Math.Abs((int)s[i]);
            if (sum < least) { least = sum; best = at + part / 2; }
        }
        return best;
    }

    // --voice engine
    public static int Serve()
    {
        var from = Console.OpenStandardInput(); var to = Console.OpenStandardOutput();
        try { using (var me = Process.GetCurrentProcess()) me.PriorityBoostEnabled = true; } catch (System.ComponentModel.Win32Exception) { }
        Ear ear;
        try { ear = new Ear(); } catch (Exception e) { Send(to, 'F', Encoding.UTF8.GetBytes(e.Message)); return 1; }
        Send(to, 'R', new byte[0]);
        var heard = new List<short>(30 * Rate);
        var text = new StringBuilder();
        Action<int> take = count =>
        {
            var f = new float[count];
            int most = 0;
            for (int i = 0; i < count; i++) { f[i] = heard[i] / 32768f; most = Math.Max(most, Math.Abs((int)heard[i])); }
            heard.RemoveRange(0, count);
            if (most <= Quiet || count < Rate / 5) return;
            string t = ear.Hear(f);
            if (t != "") text.Append(text.Length > 0 ? " " : "").Append(t);
        };
        for (;;)
        {
            char what; byte[] b;
            if (!Receive(from, out what, out b)) return 0;
            try
            {
                if (what == 'X') { heard.Clear(); text.Clear(); }
                else if (what == 'A') { for (int i = 0; i + 1 < b.Length; i += 2) heard.Add((short)(b[i] | b[i + 1] << 8)); if (heard.Count > 27 * Rate) take(Cut(heard)); }
                else if (what == 'E') { if (heard.Count > 0) take(heard.Count); string said = text.ToString(); text.Clear(); heard.Clear(); Send(to, 'T', Encoding.UTF8.GetBytes(said)); }
            }
            catch (Exception e) { heard.Clear(); text.Clear(); Send(to, 'F', Encoding.UTF8.GetBytes(e.Message)); }
        }
    }

    const int MostBytes = 4 << 20;
    static void Send(Stream to, char what, byte[] b) { var all = new byte[5 + b.Length]; all[0] = (byte)what; BitConverter.GetBytes(b.Length).CopyTo(all, 1); b.CopyTo(all, 5); to.Write(all, 0, all.Length); to.Flush(); }
    static bool Receive(Stream from, out char what, out byte[] b)
    {
        what = ' '; b = null;
        var head = new byte[5];
        if (!Fill(from, head)) return false;
        what = (char)head[0];
        int n = BitConverter.ToInt32(head, 1);
        if (n < 0 || n > MostBytes) return false;
        b = new byte[n];
        return Fill(from, b);
    }
    static bool Fill(Stream from, byte[] b) { for (int at = 0, n; at < b.Length; at += n) if ((n = from.Read(b, at, b.Length - at)) <= 0) return false; return true; }

    // ---------------------------------------------------------------- the other side: who wants a text
    // One process; it stays for the next time until somebody calls Stop. All calls from one thread at a time
    public sealed class Client : IDisposable
    {
        Process p;
        Stream to, from;
        public bool Alive { get { try { return p != null && !p.HasExited; } catch (InvalidOperationException) { return false; } } }

        public void Start()
        {
            if (Alive) return;
            Stop();
            p = Process.Start(new ProcessStartInfo(Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "MadomakaseHelper.exe"), "--voice engine") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true });
            to = p.StandardInput.BaseStream; from = p.StandardOutput.BaseStream;
            fresh = true;
        }
        bool fresh;                                                                          // it has not yet said that it is ready

        public void Sound(byte[] b) { Send(to, 'A', b); }
        public void Forget() { if (Alive) try { Send(to, 'X', new byte[0]); } catch (IOException) { Stop(); } }

        // waits for the text
        public string End()
        {
            Send(to, 'E', new byte[0]);
            for (;;)
            {
                char what; byte[] b;
                if (!Receive(from, out what, out b)) { Stop(); throw new IOException("the speech engine stopped"); }
                if (what == 'R' && fresh) { fresh = false; continue; }
                string said = Encoding.UTF8.GetString(b);
                if (what == 'T') return said;
                if (fresh) Stop();
                throw new IOException(said);
            }
        }

        public void Stop()
        {
            if (p == null) return;
            try { to.Dispose(); if (!p.WaitForExit(300)) p.Kill(); } catch (InvalidOperationException) { } catch (IOException) { } catch (System.ComponentModel.Win32Exception) { }
            p.Dispose(); p = null;
        }
        public void Dispose() { Stop(); }
    }
}
