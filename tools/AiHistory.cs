// AiHistory: the earlier conversations of the bar's AI popup, one file each in %LOCALAPPDATA%\MadomakaseHelper\ai-history, with
// the screenshots that were asked about. The popup lists them (Ctrl+H), Settings > AI switches it off and deletes them all.
//
// They stay on this PC. The newest 200 are kept. Names are numbers made here; one from outside is checked before it gets
// near a path. Shared by MadomakaseHelper (AiLaunch.cs) and MadomakaseSettings (AiPage). C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

public static class AiHistory
{
    const int Most = 200, Search = 3000;                       // conversations; characters of each that the popup looks through

    static string Base { get { return Path.GetDirectoryName(HelperSettings.FilePath); } }
    public static string Folder { get { return Path.Combine(Base, "ai-history"); } }
    static string IndexFile { get { return Path.Combine(Base, "ai-history.json"); } }

    public static string NewId() { return DateTime.Now.ToString("yyyyMMddHHmmssfff", System.Globalization.CultureInfo.InvariantCulture); }
    public static bool IdOk(string id) { return id != null && Regex.IsMatch(id, @"\A[0-9]{17}\z"); }
    public static bool PictureOk(string name) { return name != null && Regex.IsMatch(name, @"\A[0-9]{17}-[0-9]{1,3}\.png\z"); }

    static string FileOf(string id) { return Path.Combine(Folder, id + ".json"); }
    public static string PictureFile(string name) { return Path.Combine(Folder, name); }

    public static bool Keep(Dictionary<string, object> s) { return Json.Bool(Json.Get(Json.Get(s, Ai.Key), "history"), true); }
    public static void SetKeep(Dictionary<string, object> s, bool on)
    {
        var c = Json.Obj(Json.Get(s, Ai.Key)) ?? new Dictionary<string, object>();
        if (on) c.Remove("history"); else c["history"] = false;
        s[Ai.Key] = c;
    }

    static IEnumerable<string> Ids()
    {
        if (!Directory.Exists(Folder)) return new string[0];
        return Directory.GetFiles(Folder, "*.json").Select(Path.GetFileNameWithoutExtension).Where(IdOk);
    }
    public static int Count { get { try { return Ids().Count(); } catch { return 0; } } }

    // o: the conversation as it is in ai-answer.json
    public static void Save(Dictionary<string, object> o)
    {
        string id = Json.Get(o, "id") as string;
        if (!IdOk(id)) return;
        try
        {
            Directory.CreateDirectory(Folder);
            Json.WriteFile(FileOf(id), o);
            foreach (var old in Ids().OrderByDescending(i => File.GetLastWriteTimeUtc(FileOf(i))).Skip(Most).ToList()) Delete(old);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    public static Dictionary<string, object> Load(string id)
    {
        if (!IdOk(id)) return null;
        try { return Json.ReadFile(FileOf(id)); } catch { return null; }
    }

    // the name for the next picture of a conversation
    public static string NextPicture(string id)
    {
        Directory.CreateDirectory(Folder);
        for (int i = 1; i < 1000; i++) if (!File.Exists(PictureFile(id + "-" + i + ".png"))) return id + "-" + i + ".png";
        throw new IOException("too many pictures");
    }

    public static void DeletePictures(string id)
    {
        if (!IdOk(id) || !Directory.Exists(Folder)) return;
        foreach (var f in Directory.GetFiles(Folder, id + "-*.png")) try { File.Delete(f); } catch { }
    }

    public static void Delete(string id)
    {
        if (!IdOk(id)) return;
        try { File.Delete(FileOf(id)); } catch { }
        DeletePictures(id);
    }

    // all but the one in the popup, whose pictures are still needed
    public static void DeleteAll(string current)
    {
        foreach (var id in Ids().ToList()) if (id == current) try { File.Delete(FileOf(id)); } catch { } else Delete(id);
        if (Directory.Exists(Folder)) foreach (var f in Directory.GetFiles(Folder, "*.png")) if (!IdOk(current) || !Path.GetFileName(f).StartsWith(current, StringComparison.Ordinal)) try { File.Delete(f); } catch { }
        try { File.Delete(IndexFile); } catch { }
    }

    // what the popup lists, the newest first: title, tool, time, and the beginning of it to search in
    public static void WriteIndex()
    {
        var list = new List<object>();
        foreach (var id in Ids().OrderByDescending(i => File.GetLastWriteTimeUtc(FileOf(i))))
        {
            var o = Load(id);
            if (o == null) continue;
            var turns = Json.List(Json.Get(o, "before")).ToList();
            if (!string.IsNullOrEmpty(Json.Get(o, "question") as string)) turns.Add(o);
            if (turns.Count == 0) continue;
            string all = string.Join("\n", turns.Select(t => Json.Get(t, "question") + "\n" + Json.Get(t, "text")));
            string title = Regex.Replace(Json.Get(turns[0], "question") as string ?? "", @"\s+", " ").Trim();
            list.Add(new Dictionary<string, object> { { "id", id }, { "title", title.Length > 120 ? title.Substring(0, 120) : title }, { "by", Json.Get(turns[turns.Count - 1], "by") }, { "turns", turns.Count },
                { "when", File.GetLastWriteTime(FileOf(id)).ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture) }, { "find", all.Length > Search ? all.Substring(0, Search) : all } });
        }
        Json.WriteFile(IndexFile, new Dictionary<string, object> { { "at", DateTime.UtcNow.ToString("o") }, { "list", list } });
    }
}
