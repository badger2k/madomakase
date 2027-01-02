// VoiceEngine: speech to text on this PC: nothing that is said leaves it. Five models, and what runs them (Models below):
// - sherpa-onnx (Apache 2.0, with Microsoft's ONNX Runtime, MIT), on the processor: NVIDIA's Parakeet TDT 0.6b v3 and its further training by Moondream
//   ("Ultra"), 25 European languages, and NVIDIA's small FastConformer for four of them (all CC BY 4.0). They find out by themselves what they hear
// - whisper.cpp (MIT, as built by Whisper.net), on the graphics card over Vulkan, so with those of NVIDIA, AMD and Intel: OpenAI's Whisper (MIT), 99 languages
//
//   MadomakaseHelper.exe --voice engine        listens to its standard input: a process of its own, as a model needs up to 1 GB of memory. That is
//                                              free again when it ends, and a fault in it cannot take the helper down. Which model and which
//                                              language: in its environment (Client.Start)
//
// In:  'A' length, sound (16 bit, 16000 a second, one channel); 'E' 0: that was all, answer; 'X' 0: forget it
// Out: 'R' 0: the model is loaded; 'T' length, the text (UTF-8); 'F' length, what went wrong. Lengths: 4 bytes, the lowest first.
// Long speech is taken in pieces, cut where it is quiet, while somebody still speaks: so the answer at the end is quick.
//
// Everything is in %LOCALAPPDATA%\madomakase-voice: the first model and sherpa-onnx in the folder itself, the others in one of their own. Fetched from
// Settings > Voice only, and checked by checksums. Kept in no log and no file: neither the sound nor the text.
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
using System.Text.RegularExpressions;
using System.Threading;

public static class VoiceEngine
{
    public const int Rate = 16000;
    public static string Folder { get { return Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(HelperSettings.FilePath)), "madomakase-voice"); } }

    // ---------------------------------------------------------------- what there is
    public sealed class Part { public string Name; public long Size; public string[] Sums; }   // Size: in MB
    static Part P(string name, long size, params string[] sums) { return new Part { Name = name, Size = size, Sums = sums }; }
    // Archive: one file with all of them, and its checksum; "": each file by itself, Url is where they are
    public sealed class Source { public string Url, Archive = "", Sum = ""; public long Size; public Part[] Parts; }
    // files that belong together, and the places that have them: the second one is for the day on which the first one is gone
    public class Set
    {
        public string Sub = ""; public Source[] From;
        public string At(string name) { return Path.Combine(Sub == "" ? Folder : Path.Combine(Folder, Sub), name); }
        public bool Here { get { return From.Any(f => f.Parts.All(p => File.Exists(At(p.Name)))); } }
        public long Size { get { return From[0].Archive == "" ? From[0].Parts.Sum(p => p.Size) : From[0].Size; } }
    }
    // Whisper: needs a graphics card. Languages: how many. Megabytes: on the disk
    public sealed class Model : Set
    {
        public string Id, Name, Hint; public bool Whisper; public int Megabytes; public Set Engine;
        public bool Ready { get { try { return File.ReadAllText(At(Mark)).Trim() == Version && Here && Engine.Here; } catch (IOException) { return false; } catch (UnauthorizedAccessException) { return false; } } }
    }
    const string Mark = "ready.txt", Version = "1";                                          // all of it was checked

    const string Releases = "https://github.com/k2-fsa/sherpa-onnx/releases/download/", Face = "https://huggingface.co/";
    // each place has its own build of some of them
    static readonly Part[] SherpaParts = {
        P("onnxruntime.dll", 17, "7f66f939a881baf4f46a2216496798edf4a1429878b646d12674aa62f27d8a25"),
        P("sherpa-onnx-c-api.dll", 3, "86c7807d12982aa31c5cae57c686f30df9e5d5db4309b314d1efd5c873a8333c", "2729a0da3fbd20fb4e14e157f7cc0e00af848b55f04121319d445c138aeba214") };
    static readonly Set Sherpa = new Set { From = new[] {
        new Source { Url = Releases + "v1.13.8/sherpa-onnx-v1.13.8-win-x64-shared-MT-Release-no-tts.tar.bz2", Archive = "engine.tar.bz2", Sum = "4b0a94f7b5c606b1b64a19a831c2127559e4b3d34e195465ebc7be73d9ed4783", Size = 23, Parts = SherpaParts },
        new Source { Url = "https://api.nuget.org/v3-flatcontainer/org.k2fsa.sherpa.onnx.runtime.win-x64/1.13.8/org.k2fsa.sherpa.onnx.runtime.win-x64.1.13.8.nupkg", Archive = "engine.zip", Sum = "2257c06893d1d90792ea3157606de33a51122d935b6913bed5442d2ffb9e9bd7", Size = 9, Parts = SherpaParts } } };
    // in the order in which they have to be loaded
    static readonly Set Vulkan = new Set { Sub = "whisper", From = new[] {
        new Source { Url = "https://api.nuget.org/v3-flatcontainer/whisper.net.runtime.vulkan/1.9.6/whisper.net.runtime.vulkan.1.9.6.nupkg", Archive = "whisper.zip", Sum = "d2fcb589269d1a70ae164f1402adba977aad3504579dfb50fe993674527be11e", Size = 37, Parts = new[] {
            P("ggml-base-whisper.dll", 1, "c93203d665cc1dff6d8a30887780f714dbad488dff35e77bb69d7580c6507bc3"), P("ggml-cpu-whisper.dll", 1, "06fc010ea462f92024dc15e60d83566be7b9349033009d26e0b5764934df25b6"),
            P("ggml-vulkan-whisper.dll", 39, "c580e2310b6bd5b5e76b07830abf2347014cda6008f6d51ee74ca20119955239"), P("ggml-whisper.dll", 1, "33ba7c112cc450dcc8a10678bc155f8acc8988938522c43986ef27f20fdad34e"),
            P("whisper.dll", 1, "8292f1e4134e2983d341d3d4a5cc666807793bc8e1136eee0756ffd23ac54006") } } } };

    static readonly Part[] V3 = {                                                              // the large one first: if its place is gone the archive has all
        P("encoder.int8.onnx", 623, "75746d7d8c3c386eb12e4a853f97bc821c577f2635aba078777ed3466c5dfd2f", "d3b34b1c10a55f1346d8d7d9ab20e162ecda65dc128c3eb46cc80580d5e126ec"),
        P("joiner.int8.onnx", 6, "cbd02f3696e9944970111fb439d9c3fd365a80374565f13f2b9c7007d253fc98"), P("decoder.int8.onnx", 11, "0222a86147299d4dee90edf95b6d13827edb42ad8b7c9cf0b2582f030937c0b5"),
        P("tokens.txt", 0, Tokens) };
    const string Tokens = "d58544679ea4bc6ac563d1f545eb7d474bd6cfa467f0a6e2c1dc1c7d37e3c35d";
    static readonly Part UltraJoiner = P("joiner.int8.onnx", 6, "8a71aaccfdba3d451775507a889afd2257d2e754463fd81095a8c8f290f924c2"), UltraDecoder = P("decoder.int8.onnx", 11, "1fab98fe6c12aded87d2da66272cc9e148d0a0044ce3850a12fe56302ec4a922");
    const string Ggml = Face + "ggerganov/whisper.cpp/resolve/5359861c739e955e79d9a303bcbc70fb988958b1/";

    public static readonly Model[] Models = {
        new Model { Id = "standard", Name = "Standard", Hint = "Parakeet v3: 25 European languages, needs no graphics card", Megabytes = 690, Engine = Sherpa, From = new[] {
            new Source { Url = Face + "csukuangfj/sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8/resolve/1b9656b62082e659d631466eedad15e7fa75b2e0/", Parts = V3 },
            new Source { Url = Releases + "asr-models/sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8.tar.bz2", Archive = "model.tar.bz2", Sum = "45894326b0394a80b928be7f80dad937e94275acd0ebbd8de356c95f4d539f9d", Size = 466, Parts = V3 } } },
        new Model { Id = "accurate", Name = "More accurate", Hint = "Parakeet Ultra: the same languages, as large and as fast, fewer mistakes in tests, newer", Sub = "ultra", Megabytes = 690, Engine = Sherpa, From = new[] {
            new Source { Url = Face + "csukuangfj/sherpa-onnx-nemo-parakeet-tdt-0.6b-ultra-int8/resolve/4b0343cafa24552cee726dedd0c36d7aaf97d87d/", Parts = new[] { P("encoder.int8.onnx", 623, "11c856ea0e80397aeff33bdb14ff80e7adf67d331da1797626a9c57b16aa1250"), UltraJoiner, UltraDecoder, P("tokens.txt", 0, Tokens) } },
            new Source { Url = Releases + "asr-models/sherpa-onnx-nemo-parakeet-tdt-0.6b-ultra-int8.tar.bz2", Archive = "model.tar.bz2", Sum = "daf0c8a415d98707b4d0815387d9fce02449725710f7447062578a5dd823d50b", Size = 466, Parts = new[] {
                P("encoder.int8.onnx", 41, "8acac1919699fbb0e1d10bb60fd502e41929e3850c739534cbc5a6a451720c22"), P("encoder.int8.weights", 583, "db43529de7127784ec7caddc94e1fe59bedd9571ac27efbd249d6ffb14e9b53d"), UltraJoiner, UltraDecoder, P("tokens.txt", 0, Tokens) } } } },
        // only one place has this one. If it is gone there are the others
        new Model { Id = "small", Name = "Small", Hint = "FastConformer: German, English, Spanish and French. Needs a quarter of the memory, for older PCs and notebooks", Sub = "small", Megabytes = 155, Engine = Sherpa, From = new[] {
            new Source { Url = Releases + "asr-models/sherpa-onnx-nemo-fast-conformer-transducer-en-de-es-fr-14288-int8.tar.bz2", Archive = "model.tar.bz2", Sum = "69416bd0845a8c1e78a110e7a6434fcf94af0c0c905d4d4d288e42d7b013af74", Size = 102, Parts = new[] {
                P("encoder.int8.onnx", 126, "96239f9b95c3aa7cd142b33bb3accaaef9c47299354aa33911192ce0ec05ef6d"), P("joiner.int8.onnx", 3, "769f5e03d0e76bf4c3a9caf2e31e4d815bd476ede8ffc73e07d145998c2004ac"),
                P("decoder.int8.onnx", 5, "035a047b0cbb3419ac3baa02ec9c15dee0fbc1954395c3f3d15602d8ee24d177"), P("tokens.txt", 0, "29effa220ddd8fcae96d2d6c78c2e24de4cd9dfaa4ceb86d54dc3d22259c1f93") } } } },
        new Model { Id = "whisper", Name = "Whisper Turbo", Hint = "OpenAI's Whisper on the graphics card: 99 languages", Sub = "turbo", Whisper = true, Megabytes = 590, Engine = Vulkan, From = new[] {
            new Source { Url = Ggml, Parts = new[] { P("ggml-large-v3-turbo-q5_0.bin", 547, "394221709cd5ad1f40c46e6031ca61bce88931e6e088c188294c6d5a55ffa7e2") } } } },
        new Model { Id = "whisper-large", Name = "Whisper Large", Hint = "The largest Whisper: slower than Turbo, better with rare languages and bad sound", Sub = "large", Whisper = true, Megabytes = 1070, Engine = Vulkan, From = new[] {
            new Source { Url = Ggml, Parts = new[] { P("ggml-large-v3-q5_0.bin", 1031, "d75795ecff3f83b5faa89d1900604ad8c780abd5739fae406de19f23ecd98ad1") } } } } };

    public static Model Find(string id) { return Models.FirstOrDefault(m => m.Id == id); }
    // the chosen one; if that is not here any more another one that is, so that the keys still do something. null: none is here
    public static Model Chosen(Dictionary<string, object> s) { var m = Find(VoiceSettings.Model(s)); return m != null && m.Ready ? m : Models.FirstOrDefault(x => x.Ready); }

    // ---- the graphics card with the most memory of its own, and how much that is in GB. Windows keeps that for its driver
    public static double Graphics(out string name)
    {
        name = ""; double most = 0;
        try
        {
            using (var all = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                foreach (string k in all == null ? new string[0] : all.GetSubKeyNames().Where(x => x.Length == 4 && x.All(char.IsDigit)).ToArray())
                    try
                    {
                        using (var one = all.OpenSubKey(k))
                        {
                            object o = one == null ? null : one.GetValue("HardwareInformation.qwMemorySize");
                            double gb = o is long ? (long)o / 1073741824.0 : 0;
                            if (gb > most) { most = gb; name = one.GetValue("DriverDesc") as string ?? ""; }
                        }
                    }
                    catch (System.Security.SecurityException) { }
        }
        catch (System.Security.SecurityException) { } catch (UnauthorizedAccessException) { }
        return most;
    }
    public const double Enough = 3.5;                                                        // "4 GB"
    public static bool HasVulkan { get { return File.Exists(Path.Combine(Environment.SystemDirectory, "vulkan-1.dll")); } }

    // Windows on ARM: the helper runs there, but this engine is for x64
    public static bool Fits { get { return Environment.Is64BitOperatingSystem && !string.Equals(Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE"), "ARM64", StringComparison.OrdinalIgnoreCase); } }
    public static bool Ready { get { return Models.Any(m => m.Ready); } }

    static bool Good(Part p, string file)
    {
        try { if (!File.Exists(file)) return false; using (var f = File.OpenRead(file)) using (var h = SHA256.Create()) return p.Sums.Contains(Hex(h.ComputeHash(f))); }
        catch (IOException) { return false; }
    }
    static string Hex(byte[] b) { return BitConverter.ToString(b).Replace("-", "").ToLowerInvariant(); }

    // the files of the first model alone, for the phones: name and where it is. None: it is not here
    public static Dictionary<string, string> ModelFiles() { var m = Models[0]; return m.Ready ? m.From[0].Parts.ToDictionary(p => p.Name, p => m.At(p.Name)) : new Dictionary<string, string>(); }

    // on a thread of its own; now: how far it is, in percent. What was there and is right is not fetched again
    public static void Install(Model model, Action<int> now, WaitHandle stop)
    {
        if (!Fits) throw new InvalidOperationException("This needs Windows for 64 bit processors of Intel or AMD");
        if (model.Whisper && !HasVulkan) throw new InvalidOperationException("Whisper needs a graphics card with a driver for Vulkan. The driver of its maker brings that");
        Directory.CreateDirectory(Folder);
        double need = Math.Ceiling(model.Megabytes * 19 / 1024.0) / 10;
        if (new DriveInfo(Path.GetPathRoot(Folder)).AvailableFreeSpace < need * (1 << 30)) throw new InvalidOperationException(string.Format(Lang.X("There is not enough room on the disk: {0} GB are needed while it is set up"), need));
        try { File.Delete(model.At(Mark)); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        long all = model.Engine.Size + model.Size, before = 0;
        foreach (var set in new[] { model.Engine, model })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(set.At("x")));
            if (!set.From.Any(f => f.Parts.All(p => Good(p, set.At(p.Name))))) Fetch(set, mb => { if (stop.WaitOne(0)) throw new OperationCanceledException(); now((int)Math.Min(99, (before + Math.Min(mb, set.Size)) * 100 / all)); });
            before += set.Size;
        }
        // the first time a graphics card has to translate the programs for it: some 15 seconds, better now than at the first word
        if (model.Whisper) using (var c = new Client()) { c.Start(model, "auto"); c.Sound(new byte[Rate]); c.End(); }
        File.WriteAllText(model.At(Mark), Version);
        now(100);
    }

    // mb: how far it is
    static void Fetch(Set set, Action<long> mb)
    {
        for (int i = 0; ; i++)
            try
            {
                var from = set.From[i];
                if (from.Archive != "") Archive(set, from, n => mb(from.Size == 0 ? 0 : (n >> 20) * set.Size / from.Size));
                else
                {
                    long before = 0;
                    foreach (var p in from.Parts) { if (!Good(p, set.At(p.Name))) Single(set, from.Url + p.Name, p, n => mb(before + (n >> 20))); before += p.Size; }
                }
                foreach (var p in from.Parts) if (!Good(p, set.At(p.Name))) throw new InvalidDataException("A file is not what it should be: " + p.Name);
                return;
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception) { if (i == set.From.Length - 1) throw; }
    }

    static void Single(Set set, string url, Part p, Action<long> now)
    {
        string to = set.At(p.Name + ".new");
        try
        {
            GitHubRelease.Save(url, to, (p.Size + 20) << 20, now);
            if (!Good(p, to)) throw new InvalidDataException("the checksum is another one");
            File.Delete(set.At(p.Name));
            File.Move(to, set.At(p.Name));
        }
        finally { Gone(to); }
    }

    static void Archive(Set set, Source s, Action<long> now)
    {
        string file = set.At(s.Archive), into = set.At("unpack");
        try
        {
            GitHubRelease.Save(s.Url, file, (s.Size + 20) << 20, now);
            using (var f = File.OpenRead(file)) using (var h = SHA256.Create()) if (Hex(h.ComputeHash(f)) != s.Sum) throw new InvalidDataException("the checksum is another one");
            if (Directory.Exists(into)) Directory.Delete(into, true);
            Directory.CreateDirectory(into);
            if (s.Archive.EndsWith(".zip", StringComparison.Ordinal)) ZipFile.ExtractToDirectory(file, into);
            else
                using (var tar = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "tar.exe"), "-xf \"" + file + "\" -C \"" + into + "\"") { UseShellExecute = false, CreateNoWindow = true }))
                {
                    while (!tar.WaitForExit(300)) try { now(s.Size << 20); } catch (OperationCanceledException) { tar.Kill(); throw; }
                    if (tar.ExitCode != 0) throw new InvalidDataException("the archive could not be unpacked");
                }
            foreach (var p in s.Parts)
            {
                string found = Directory.GetFiles(into, p.Name, SearchOption.AllDirectories).FirstOrDefault(f => Good(p, f));
                if (found == null) throw new InvalidDataException(p.Name + " is missing in the archive");
                File.Delete(set.At(p.Name));
                File.Move(found, set.At(p.Name));
            }
        }
        finally { Gone(file); try { if (Directory.Exists(into)) Directory.Delete(into, true); } catch (IOException) { } }
    }
    static void Gone(string file) { try { File.Delete(file); } catch (IOException) { } catch (UnauthorizedAccessException) { } }

    static void Patiently(Action what)
    {
        for (int i = 0; ; i++)
            try { what(); return; }
            catch (IOException) { if (i == 20) throw; Thread.Sleep(250); }
            catch (UnauthorizedAccessException) { if (i == 20) throw; Thread.Sleep(250); }
    }
    // one model; what runs it goes with the last one that needs it. The helper has let go of it before (Voice.LoadSettings)
    public static void Remove(Model model)
    {
        if (!Models.Any(m => m != model && m.Ready)) { Remove(); return; }
        foreach (var set in new[] { (Set)model }.Concat(Models.Any(m => m != model && m.Ready && m.Engine == model.Engine) ? new Set[0] : new[] { model.Engine }))
            if (set.Sub != "") { if (Directory.Exists(set.At(""))) Patiently(() => Directory.Delete(set.At(""), true)); }
            else foreach (string f in set.From.SelectMany(x => x.Parts).Select(p => p.Name).Concat(set == model ? new[] { Mark } : new string[0]).Distinct()) Patiently(() => File.Delete(set.At(f)));
    }

    // only what came from here; the helper has let go of it before (Voice.LoadSettings)
    public static void Remove() { if (Directory.Exists(Folder)) Patiently(() => Directory.Delete(Folder, true)); }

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

    abstract class Ear { public abstract string Hear(float[] samples); }
    static IntPtr Utf8(string s) { var b = Encoding.UTF8.GetBytes(s + "\0"); IntPtr p = Marshal.AllocHGlobal(b.Length); Marshal.Copy(b, 0, p, b.Length); return p; }
    static string Text(IntPtr t)
    {
        if (t == IntPtr.Zero) return "";
        int n = 0; while (Marshal.ReadByte(t, n) != 0) n++;
        var b = new byte[n]; Marshal.Copy(t, b, 0, n);
        return Encoding.UTF8.GetString(b).Trim();
    }
    // each with its whole path, and its friends only from its own folder and Windows'
    static IntPtr Load(Set set, Part p)
    {
        if (!Good(p, set.At(p.Name))) throw new InvalidDataException("the checksum is another one: " + p.Name);
        IntPtr m = LoadLibraryEx(set.At(p.Name), IntPtr.Zero, 0x100 | 0x800);
        if (m == IntPtr.Zero) throw new InvalidDataException(p.Name + ": " + Marshal.GetLastWin32Error());
        return m;
    }

    sealed class SherpaEar : Ear
    {
        readonly IntPtr recognizer;
        readonly FromOne open, result; readonly Ends close, free; readonly Takes take; readonly Decodes decode;

        public SherpaEar(Model model)
        {
            // Windows has an onnxruntime.dll of its own: ours is loaded first and then counts for the other one
            IntPtr m = IntPtr.Zero;
            foreach (var p in SherpaParts) m = Load(Sherpa, p);
            open = Of<FromOne>(m, "CreateOfflineStream"); close = Of<Ends>(m, "DestroyOfflineStream"); take = Of<Takes>(m, "AcceptWaveformOffline");
            decode = Of<Decodes>(m, "DecodeOfflineStream"); result = Of<FromOne>(m, "GetOfflineStreamResult"); free = Of<Ends>(m, "DestroyOfflineRecognizerResult");
            // SherpaOnnxOfflineRecognizerConfig of version 1.13.8 (c-api.h): all empty but these. Another version of the engine: look there again
            IntPtr c = Marshal.AllocHGlobal(4096);
            for (int i = 0; i < 4096; i += 8) Marshal.WriteInt64(c, i, 0);
            Marshal.WriteInt32(c, 0, Rate); Marshal.WriteInt32(c, 4, 80);
            foreach (var x in new[] { new { Where = 8, Text = model.At("encoder.int8.onnx") }, new { Where = 16, Text = model.At("decoder.int8.onnx") }, new { Where = 24, Text = model.At("joiner.int8.onnx") }, new { Where = 104, Text = model.At("tokens.txt") },
                new { Where = 120, Text = "cpu" }, new { Where = 128, Text = "nemo_transducer" }, new { Where = 528, Text = "greedy_search" } }) Marshal.WriteIntPtr(c, x.Where, Utf8(x.Text));
            Marshal.WriteInt32(c, 112, Environment.ProcessorCount >= 6 ? 4 : 2);
            recognizer = Of<FromOne>(m, "CreateOfflineRecognizer")(c);
            if (recognizer == IntPtr.Zero) throw new InvalidDataException("the model could not be loaded");
        }

        public override string Hear(float[] samples)
        {
            IntPtr s = open(recognizer), r = IntPtr.Zero;
            try
            {
                take(s, Rate, samples, samples.Length);
                decode(recognizer, s);
                r = result(s);
                // what it has no sign for
                return Regex.Replace(r == IntPtr.Zero ? "" : Text(Marshal.ReadIntPtr(r)), @"\s*<unk>", "").Trim();
            }
            finally { if (r != IntPtr.Zero) free(r); close(s); }
        }
    }

    // whisper.h of whisper.cpp 96ec4d98 (Whisper.net 1.9.6): a struct that goes over by value is a pointer to a copy here. Another version: look there again
    sealed class WhisperEar : Ear
    {
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr Defaults();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr Start(int way);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr Opens(byte[] file, IntPtr how);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Runs(IntPtr context, IntPtr how, float[] samples, int count);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Counts(IntPtr context);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr Says(IntPtr context, int part);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Logs(int level, IntPtr text, IntPtr mine);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Silent(Logs to, IntPtr mine);
        static readonly Logs Nobody = delegate { };                                           // what it writes is not kept
        readonly IntPtr context, how;
        readonly Runs run; readonly Counts count; readonly Says says;
        readonly string prompt;

        static T Fn<T>(IntPtr m, string name) where T : class
        {
            IntPtr p = GetProcAddress(m, "whisper_" + name);
            if (p == IntPtr.Zero) throw new InvalidDataException("the engine has no " + name);
            return (T)(object)Marshal.GetDelegateForFunctionPointer(p, typeof(T));
        }

        // words: names as they are written, which helps it
        public WhisperEar(Model model, string language, string words)
        {
            IntPtr m = IntPtr.Zero;
            foreach (var p in Vulkan.From[0].Parts) m = Load(Vulkan, p);
            Fn<Silent>(m, "log_set")(Nobody, IntPtr.Zero);
            string file = model.At(model.From[0].Parts[0].Name);
            context = Fn<Opens>(m, "init_from_file_with_params")(Encoding.UTF8.GetBytes(file + "\0"), Fn<Defaults>(m, "context_default_params_by_ref")());
            if (context == IntPtr.Zero) throw new InvalidDataException("the model could not be loaded");
            run = Fn<Runs>(m, "full"); count = Fn<Counts>(m, "full_n_segments"); says = Fn<Says>(m, "full_get_segment_text");
            how = Fn<Start>(m, "full_default_params_by_ref")(0);
            // two values that are known: the places below are right
            if (Text(Marshal.ReadIntPtr(how, 104)) != "en" || Math.Abs(BitConverter.ToSingle(BitConverter.GetBytes(Marshal.ReadInt32(how, 132)), 0) - 2.4f) > 0.01) throw new InvalidDataException("another version of whisper.dll");
            Marshal.WriteInt32(how, 4, Environment.ProcessorCount >= 6 ? 4 : 2);
            Marshal.WriteByte(how, 21, 1); Marshal.WriteByte(how, 22, 1);                     // each piece for itself, without times
            Marshal.WriteByte(how, 25, 0); Marshal.WriteByte(how, 114, 1);                    // nothing on the screen; no "[music]"
            Marshal.WriteIntPtr(how, 104, Utf8(language));
            prompt = words;
            if (words != "") Marshal.WriteIntPtr(how, 72, Utf8(words));
            Hear(new float[Rate]);                                                            // the graphics card gets ready
        }

        public override string Hear(float[] samples)
        {
            // below one second it takes nothing
            if (samples.Length < Rate * 11 / 10) Array.Resize(ref samples, Rate * 11 / 10);
            int wrong = run(context, how, samples, samples.Length);
            if (wrong != 0) throw new InvalidDataException("whisper: " + wrong);
            var all = new StringBuilder();
            for (int i = 0, n = count(context); i < n; i++) all.Append(Text(says(context, i))).Append(" ");
            return Real(all.ToString().Trim(), prompt);
        }
    }

    // where it heard only noise Whisper writes what stood below the films it learned from, or the words it was given
    public static string Real(string text, string prompt)
    {
        string bare = text.Trim().TrimEnd('.', '!', ' ');
        if (prompt != "" && string.Equals(bare, prompt.TrimEnd('.'), StringComparison.OrdinalIgnoreCase)) return "";
        return Regex.IsMatch(bare, @"\A(?:(?:untertitel(?:ung)?|subtitles?|captions?)\b.*|(?:thanks|thank you)(?: so much| very much)? for (?:watching|listening)|(?:vielen )?dank(?:e)? f\u00fcrs? (?:zuschauen|zusehen|zuh\u00f6ren)|(?:please )?(?:like and )?subscribe.*|copyright .*|\W*)\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) ? "" : text;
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
        try
        {
            string wants = Environment.GetEnvironmentVariable(ModelVariable) ?? "", language = wants.Contains("|") ? wants.Substring(wants.IndexOf('|') + 1) : "auto";
            var s = HelperSettings.Load();
            var model = Find(wants.Split('|')[0]) ?? Chosen(s);
            if (model == null) throw new InvalidDataException("the model could not be loaded");
            ear = model.Whisper ? (Ear)new WhisperEar(model, Regex.IsMatch(language, @"\A[a-z]{2,3}\z") ? language : "auto", VoiceSettings.Prompt(s)) : new SherpaEar(model);
        }
        catch (Exception e) { Send(to, 'F', Encoding.UTF8.GetBytes(e.Message)); return 1; }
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

    const string ModelVariable = "MADOMAKASE_VOICE";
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

        string runs = "";                                                                    // what it was started with

        static string Wanted(Dictionary<string, object> s) { var m = Chosen(s); return m == null ? "" : m.Id + "|" + (m.Whisper ? VoiceSettings.Language(s) + "|" + VoiceSettings.Prompt(s) : "auto"); }
        // another model, language or list of names was chosen meanwhile
        public bool Old(Dictionary<string, object> s) { return Alive && Wanted(s) != runs; }

        public void Start() { Start(Wanted(HelperSettings.Load())); }
        public void Start(Model model, string language) { Start(model.Id + "|" + language); }
        void Start(string wanted)
        {
            if (Alive && wanted == runs) return;
            Stop();
            var how = new ProcessStartInfo(Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "MadomakaseHelper.exe"), "--voice engine") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true };
            how.EnvironmentVariables[ModelVariable] = string.Join("|", wanted.Split('|').Take(2));
            p = Process.Start(how);
            runs = wanted;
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
