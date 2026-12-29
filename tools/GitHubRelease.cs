// GitHubRelease: the newest release of a project on GitHub, and downloads from it. Nothing is sent but the question itself.
// A download is only used if its checksum is the one GitHub has for it (SHA-256, "digest").
// Shared by MadomakaseHelper and MadomakaseSettings. C# 5 / .NET Framework 4.5, ASCII only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;

public sealed class GitHubRelease
{
    public sealed class Asset { public string Name, Url, Sha256, Api = ""; public long Size; }       // Api: its address there, which also works with a key

    public string Version = "", Notes = "", Page = "";
    public List<Asset> Assets = new List<Asset>();

    // For a project that is not public: gives its key. It goes to GitHub's API and nowhere else, also not to where a download is passed on to
    public static Func<string> Key;
    static string KeyFor(Uri u) { return Key == null || u.Host != "api.github.com" ? "" : Key() ?? ""; }

    static HttpWebRequest Request(string url)
    {
        var u = new Uri(url);
        if (u.Scheme != "https") throw new InvalidOperationException("not an https address");
        Trusted.Encrypt();
        var r = (HttpWebRequest)WebRequest.Create(u);
        r.UserAgent = "madomakase";                                  // GitHub wants a name
        r.Timeout = r.ReadWriteTimeout = 20000;
        string key = KeyFor(u);
        if (key != "") r.Headers["Authorization"] = "Bearer " + key;                            // .NET leaves it out when it is passed on
        return r;
    }

    // GitHub passes downloads on to another server: never to one without https
    static WebResponse Answer(HttpWebRequest r)
    {
        var a = r.GetResponse();
        if (a.ResponseUri.Scheme == "https") return a;
        a.Dispose();
        throw new InvalidDataException("the download left https");
    }

    // an answer of GitHub's API
    const int MostText = 16 << 20;
    public static object Get(string url)
    {
        var r = Request(url);
        r.Accept = "application/vnd.github+json";
        using (var answer = Answer(r))
        using (var from = answer.GetResponseStream())
        {
            var all = new MemoryStream();
            var part = new byte[65536];
            for (int n; (n = from.Read(part, 0, part.Length)) > 0; ) { all.Write(part, 0, n); if (all.Length > MostText) throw new InvalidDataException("GitHub's answer is larger than it should be"); }
            return Json.Parse(Encoding.UTF8.GetString(all.ToArray()));
        }
    }

    // A download without a checksum (GitHub has none for the archive of a commit): only over https, at most limit bytes.
    public static void Save(string url, string to, long limit, Action<long> progress)
    {
        string part = to + ".part";
        try
        {
            using (var answer = Answer(Request(url)))
            using (var from = answer.GetResponseStream())
            using (var file = File.Create(part))
            {
                var buffer = new byte[81920];
                long done = 0;
                for (int n; (n = from.Read(buffer, 0, buffer.Length)) > 0; )
                {
                    file.Write(buffer, 0, n);
                    done += n;
                    if (done > limit) throw new InvalidDataException("the download is larger than it should be");
                    if (progress != null) progress(done);
                }
            }
            File.Delete(to);
            File.Move(part, to);
        }
        finally { try { File.Delete(part); } catch { } }
    }

    // the newest one that is not a draft or a preview. project: "owner/name", or its address in GitHub's API
    public static GitHubRelease Latest(string project) { return Read(Get((project.StartsWith("https://") ? project : "https://api.github.com/repos/" + project + "/") + "releases/latest")); }

    public static GitHubRelease Read(object d)
    {
        var result = new GitHubRelease
        {
            Version = (Json.Get(d, "tag_name") as string ?? "").TrimStart('v', 'V'),
            Notes = Json.Get(d, "body") as string ?? "",
            Page = Json.Get(d, "html_url") as string ?? ""
        };
        foreach (var a in Json.List(Json.Get(d, "assets")))
        {
            string digest = Json.Get(a, "digest") as string ?? "";
            result.Assets.Add(new Asset
            {
                Name = Json.Get(a, "name") as string ?? "", Url = Json.Get(a, "browser_download_url") as string ?? "", Api = Json.Get(a, "url") as string ?? "",
                Size = Convert.ToInt64(Json.Get(a, "size") ?? 0L), Sha256 = digest.StartsWith("sha256:") ? digest.Substring(7).ToLowerInvariant() : ""
            });
        }
        return result;
    }

    // Is a newer than b? "0.6.10" is newer than "0.6.9", "0.6.1" than "0.6". Anything that is no version: no.
    public static bool Newer(string a, string b)
    {
        int[] x = Parts(a), y = Parts(b);
        if (x == null || y == null) return false;
        for (int i = 0; i < Math.Max(x.Length, y.Length); i++)
        {
            int p = i < x.Length ? x[i] : 0, q = i < y.Length ? y[i] : 0;
            if (p != q) return p > q;
        }
        return false;
    }

    static int[] Parts(string v)
    {
        int n;
        var p = (v ?? "").Trim().Split('.');
        return p.Any(s => !int.TryParse(s, out n) || n < 0) ? null : p.Select(int.Parse).ToArray();
    }

    // Downloads to a file that is only there, whole and checked, at the end. progress: percent.
    public static void Download(Asset a, string to, Action<int> progress)
    {
        if (a.Sha256.Length != 64) throw new InvalidDataException("GitHub has no checksum for " + a.Name);
        string part = to + ".part";
        bool mine = a.Api.StartsWith("https://", StringComparison.Ordinal) && KeyFor(new Uri(a.Api)) != "";
        var ask = Request(mine ? a.Api : a.Url);
        if (mine) ask.Accept = "application/octet-stream";
        try
        {
            using (var answer = Answer(ask))
            using (var from = answer.GetResponseStream())
            using (var sha = SHA256.Create())
            {
                long done = 0;
                int last = -1;
                using (var file = File.Create(part))
                {
                    var buffer = new byte[81920];
                    for (int n; (n = from.Read(buffer, 0, buffer.Length)) > 0; )
                    {
                        file.Write(buffer, 0, n);
                        sha.TransformBlock(buffer, 0, n, null, 0);
                        done += n;
                        if (done > a.Size) throw new InvalidDataException("the download is larger than it should be");
                        int percent = a.Size > 0 ? (int)(done * 100 / a.Size) : 0;
                        if (percent != last && progress != null) progress(last = percent);
                    }
                }
                sha.TransformFinalBlock(new byte[0], 0, 0);
                if (BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant() != a.Sha256) throw new InvalidDataException("the checksum of the download is wrong, it was deleted");
            }
            File.Delete(to);
            File.Move(part, to);
        }
        finally { try { File.Delete(part); } catch { } }
    }
}
