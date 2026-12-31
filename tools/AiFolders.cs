// AiFolders: the files of the AI, for another device of the user (AiDoor.cs): what is there, one from there, one to there. It is the same
// that the AI sees in its sandbox: its folder, and the others it was given. Only to look at and to take where the AI may only read.
//   GET /files?in=&path=                { "v": 1, "items": [ { "name", "dir": true } | { "name", "size", "at" } ], "all": false if there are more,
//                                         "write", "folders": [ { "in", "write" } ] }       at: milliseconds since 1970
//   GET /file?in=&path=                 the file
//   PUT /file?in=&path=[&replace=1]     409: there is one with this name already
// "in" is empty for the first folder, else the name of another one as the AI knows it; "path" is in there, with "/". What went wrong stands in
// "error", in English.
// The AI can put links into these folders, also while we look. None is followed: the system itself opens nothing behind one (Linux), or each
// folder on the way is held open, so that nothing can take its place, and is looked at first (Windows).
// C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

public static class Files
{
    const long Most = 500L << 20, Spare = 1L << 30;                                     // the largest file; what stays free on the disk
    const int MostItems = 2000;
    static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    // Code: that of http
    public sealed class No : Exception { public readonly int Code; public No(int code, string why) : base(why) { Code = code; } }
    static No Missing { get { return new No(404, "This is not there any more"); } }

    // log: what was done
    public static void Handle(Call c, AiSandbox.Rules rules, Action<string> log)
    {
        try
        {
            if (c.What == "GET /files") { c.End(200, List(rules, c.Of("in"), c.Of("path"))); return; }
            if (c.What == "GET /file")
                using (var f = Read(rules, c.Of("in"), c.Of("path")))
                {
                    long n = f.Length;
                    var to = c.Send("application/octet-stream", n);
                    var b = new byte[81920];
                    // one that grows meanwhile: as much as was said
                    for (int k; n > 0 && (k = f.Read(b, 0, (int)Math.Min(b.Length, n))) > 0; n -= k) to.Write(b, 0, k);
                    to.Close();
                }
            else
            {
                Write(rules, c.Of("in"), c.Of("path"), c.Of("replace") == "1", c.Length, () => c.Body(c.Length));
                c.End(200, new Dictionary<string, object>());
            }
            log(c.What == "GET /file" ? "took a file" : "added a file");
        }
        catch (No e) { c.End(e.Code, new Dictionary<string, object> { { "error", e.Message } }); }
        catch (UnauthorizedAccessException) { c.End(403, new Dictionary<string, object> { { "error", "The server may not do this in that folder" } }); }
    }

    // ---------------------------------------------------------------- which one
    public static Dictionary<string, string> Query(string q)
    {
        var all = new Dictionary<string, string>();
        foreach (string p in (q ?? "").TrimStart('?').Split('&')) { int i = p.IndexOf('='); if (i > 0) all[p.Substring(0, i)] = Uri.UnescapeDataString(p.Substring(i + 1)); }
        return all;
    }

    sealed class Place { public string Folder; public bool Write; }
    static Place Find(AiSandbox.Rules r, string name)
    {
        if (r.Folder == "") throw new No(403, "This PC belongs to nobody on the server, so it has no files there");
        if (name == "") { Directory.CreateDirectory(r.Folder); return new Place { Folder = r.Folder, Write = r.Use == "change" }; }
        var more = r.More.FirstOrDefault(m => Name(m) == name);
        if (more == null) throw Missing;
        return new Place { Folder = more.Folder, Write = more.Write };
    }
    static string Name(AiSandbox.Place m) { return m.Inside.Substring(m.Inside.LastIndexOf('/') + 1); }

    // Those with a dot at the start belong to programs, not to people
    static bool Shown(string name) { return name.Length > 0 && name[0] != '.' && !name.Any(c => c < ' ' || c == 127 || c == '/' || c == '\\'); }
    // a name that Windows can have as well: it comes from there, and somebody will want it back
    static bool NameOk(string name)
    {
        return Shown(name) && name.Length <= 200 && name.IndexOfAny(new[] { '<', '>', ':', '"', '|', '?', '*' }) < 0 && name.TrimEnd('.', ' ') == name && !Regex.IsMatch(name, @"\A(con|prn|aux|nul|com[0-9]|lpt[0-9])(\.|\z)", RegexOptions.IgnoreCase);
    }
    static string[] Parts(string path)
    {
        var all = path == "" ? new string[0] : path.Split('/');
        if (all.Length > 40 || !all.All(Shown)) throw Missing;
#if !LINUX
        // "a:b" would be another stream of a, "a." is a
        if (!all.All(NameOk)) throw Missing;
#endif
        return all;
    }

    // ---------------------------------------------------------------- what is there
    public static Dictionary<string, object> List(AiSandbox.Rules r, string where, string path)
    {
        var place = Find(r, where);
        var items = new List<object>();
        bool all = true;
        using (var d = new Way(place.Folder, Parts(path)))
            foreach (var f in new DirectoryInfo(d.Path).EnumerateFileSystemInfos())
            {
                if (!Shown(f.Name) || (f.Attributes & (FileAttributes.ReparsePoint | FileAttributes.System | FileAttributes.Hidden)) != 0) continue;
                if (items.Count == MostItems) { all = false; break; }
                var file = f as FileInfo;
                try
                {
                    var one = new Dictionary<string, object> { { "name", f.Name } };
                    if (file == null) one["dir"] = true;
                    else { one["size"] = file.Length; one["at"] = (long)(f.LastWriteTimeUtc - Epoch).TotalMilliseconds; }
                    items.Add(one);
                }
                catch (IOException) { }                                                 // gone meanwhile
            }
        return new Dictionary<string, object> { { "v", 1 }, { "items", items }, { "all", all }, { "write", place.Write },
            { "folders", where == "" && path == "" ? r.More.Select(m => (object)new Dictionary<string, object> { { "in", Name(m) }, { "write", m.Write } }).ToList() : new List<object>() } };
    }

    // ---------------------------------------------------------------- from there and to there
    public static FileStream Read(AiSandbox.Rules r, string where, string path)
    {
        var parts = Parts(path);
        if (parts.Length == 0) throw Missing;
        using (var d = new Way(Find(r, where).Folder, parts.Take(parts.Length - 1))) return d.Open(parts.Last(), false, false);
    }

    // It is taken in whole first: nothing is lost when somebody hangs up in the middle
    public static void Write(AiSandbox.Rules r, string where, string path, bool replace, long length, Func<Stream> body)
    {
        var place = Find(r, where);
        if (!place.Write) throw new No(403, "This folder is only to read");
        var parts = Parts(path);
        if (parts.Length == 0 || !NameOk(parts.Last())) throw new No(400, "A file cannot have this name");
        if (length < 0 || length > Most) throw new No(413, "The file is too large: 500 MB at most");
        string part = Path.Combine(Path.GetTempPath(), "madomakase-file-" + Guid.NewGuid().ToString("N"));
        using (var d = new Way(place.Folder, parts.Take(parts.Length - 1)))
        {
            if (!replace && d.Has(parts.Last())) throw new No(409, "There is a file with this name already");
            if (Free(place.Folder) < length + Spare || Free(Path.GetTempPath()) < length + Spare) throw new No(507, "The disk of the server is full");
            using (var t = new FileStream(part, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.DeleteOnClose))
            {
                var from = body();
                var b = new byte[81920]; long got = 0;
                for (int n; got < length && (n = from.Read(b, 0, (int)Math.Min(b.Length, length - got))) > 0; got += n) t.Write(b, 0, n);
                if (got != length) throw new No(400, "The file did not come whole");
                t.Position = 0;
                using (var to = d.Open(parts.Last(), true, replace)) { to.SetLength(0); t.CopyTo(to); }
            }
        }
    }
    static long Free(string folder) { try { return new DriveInfo(folder).AvailableFreeSpace; } catch (ArgumentException) { return long.MaxValue; } catch (IOException) { return long.MaxValue; } }

    // ---------------------------------------------------------------- the way there, without any link
#if LINUX
    sealed class Way : IDisposable
    {
        const int Directory_ = 0x10000, NoBlock = 0x800, Close = 0x80000, WriteOnly = 1, Create = 0x40, Exclusive = 0x80;
        const int Exists = 17, IsFolder = 21, Loop = 40, NoRights = 13, ReadOnlyDisk = 30;
        [StructLayout(LayoutKind.Sequential)] struct How { public ulong Flags, Mode, Resolve; }
        [DllImport("libc", SetLastError = true, EntryPoint = "syscall")] static extern long OpenAt2(long call, long at, [MarshalAs(UnmanagedType.LPUTF8Str)] string path, ref How how, long size);
        [DllImport("libc", SetLastError = true, EntryPoint = "open")] static extern int OpenRoot([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);
        [DllImport("libc", SetLastError = true)] static extern int statx(int at, [MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags, uint mask, byte[] into);
        readonly SafeFileHandle folder;

        // beneath: nothing outside of the first folder; no links, not even those of /proc
        static SafeFileHandle Get(SafeFileHandle at, string path, int flags, int mode)
        {
            var how = new How { Flags = (ulong)(flags | Close | NoBlock), Mode = (ulong)mode, Resolve = 8 | 4 | 2 };
            long f = OpenAt2(437, at.DangerousGetHandle().ToInt64(), path, ref how, Marshal.SizeOf<How>());
            if (f >= 0) return new SafeFileHandle((IntPtr)f, true);
            int e = Marshal.GetLastPInvokeError();
            throw e == Exists ? new No(409, "There is a file with this name already") : e == NoRights || e == ReadOnlyDisk || e == IsFolder ? new No(403, "The server may not do this in that folder") : Missing;
        }
        public Way(string root, IEnumerable<string> parts)
        {
            int r = OpenRoot(root, Directory_ | Close);
            if (r < 0) throw Missing;
            folder = new SafeFileHandle((IntPtr)r, true);
            string path = string.Join("/", parts);
            if (path == "") return;
            try { var next = Get(folder, path, Directory_, 0); folder.Dispose(); folder = next; } catch { folder.Dispose(); throw; }
        }
        public string Path { get { return "/proc/self/fd/" + folder.DangerousGetHandle(); } }
        // also a link that leads nowhere
        public bool Has(string name) { return statx(folder.DangerousGetHandle().ToInt32(), name, 0x100, 1, new byte[256]) == 0; }
        public FileStream Open(string name, bool write, bool replace)
        {
            var f = !write ? Get(folder, name, 0, 0) : replace && Has(name) ? Get(folder, name, WriteOnly, 0) : Get(folder, name, WriteOnly | Create | Exclusive, 420 /* 0644 */);
            var about = new byte[256];
            // a file, and none of the things that only look like one
            if (statx(f.DangerousGetHandle().ToInt32(), "", 0x1000, 1, about) != 0 || (BitConverter.ToUInt16(about, 28) & 0xF000) != 0x8000) { f.Dispose(); throw Missing; }
            return new FileStream(f, write ? FileAccess.Write : FileAccess.Read, 1);
        }
        public void Dispose() { folder.Dispose(); }
    }
#else
    sealed class Way : IDisposable
    {
        const uint List_ = 1, GenericRead = 0x80000000, GenericWrite = 0x40000000, ShareRead = 1, ShareWrite = 2, New = 1, Existing = 3, OpenLink = 0x00200000, Folders = 0x02000000;
        const uint Surrogate = 0x20000000;                                                // the tag of what stands for something else: links of all kinds. Not that of OneDrive
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint how, uint flags, IntPtr like);
        [StructLayout(LayoutKind.Sequential)] struct Tag { public uint Attributes, Reparse; }
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetFileInformationByHandleEx(SafeFileHandle f, int what, out Tag tag, int size);
        readonly List<SafeFileHandle> held = new List<SafeFileHandle>();
        public string Path { get; private set; }

        static SafeFileHandle Get(string path, uint access, uint share, uint how, uint flags)
        {
            var f = CreateFileW(@"\\?\" + path, access, share, IntPtr.Zero, how, flags, IntPtr.Zero);
            if (!f.IsInvalid) return f;
            int e = Marshal.GetLastWin32Error();
            throw e == 80 || e == 183 ? new No(409, "There is a file with this name already") : e == 32 || e == 33 ? new No(423, "The file is in use on the server. Try again in a moment") : e == 5 ? new No(403, "The server may not do this in that folder") : Missing;
        }
        // Held without the right to delete it for others, it cannot be moved away, and neither can a folder above it
        void Hold(string path, bool folder)
        {
            var f = Get(path, List_, ShareRead | ShareWrite, Existing, OpenLink | Folders);
            held.Add(f);
            Tag t;
            if (!GetFileInformationByHandleEx(f, 9, out t, 8) || (t.Attributes & 0x400) != 0 && (t.Reparse & Surrogate) != 0 || (t.Attributes & 0x10) != 0 != folder) throw Missing;
        }
        public Way(string root, IEnumerable<string> parts)
        {
            // where that one is was chosen on this PC, also if by a link
            Path = System.IO.Path.GetFullPath(root).TrimEnd('\\');
            try { foreach (string p in parts) { Path += "\\" + p; Hold(Path, true); } } catch { Dispose(); throw; }
        }
        public bool Has(string name) { string p = Path + "\\" + name; try { using (Get(p, 0, 7, Existing, OpenLink | Folders)) return true; } catch (No e) { return e.Code != 404; } }
        public FileStream Open(string name, bool write, bool replace)
        {
            string p = Path + "\\" + name;
            if (write && !(replace && Has(name))) return new FileStream(Get(p, GenericWrite, ShareRead, New, 0), FileAccess.Write, 1);
            Hold(p, false);
            return new FileStream(Get(p, write ? GenericWrite : GenericRead, ShareRead | ShareWrite, Existing, 0), write ? FileAccess.Write : FileAccess.Read, 1);
        }
        public void Dispose() { foreach (var f in held) f.Dispose(); }
    }
#endif
}
