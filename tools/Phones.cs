// Phones: the user's phones that may ask the AI in the sandbox of this PC (AiSandbox.cs), with the app of madomakase for Android. Not finished
// and not public: nothing says that there is such a thing until somebody types "mado phone on" ("phone": true in settings.json). Even then it is
// off until it is switched on in Settings > AI > Phones: then MadomakaseHelper listens on port 5235 (PhoneDoor.cs).
//
// - Only from a home network or a VPN, only over https: Set-PhoneDoor.ps1 prepares that with admin rights, once. Switched off, nobody
//   listens; the certificate stays, so that the phones know this PC when it is on again.
// - Each phone has a key of its own. It is shown once, in the code that connects the phone; here is only its checksum.
// - A phone can ask and see the files of the AI, no more: the rules of the sandbox are chosen on this PC.
//
// settings.json "phone": the parts are there; "phones": { "on" }.  phones.json: { "phones": [ { "id", "name", "key", "added" } ] }
// HKLM\SOFTWARE\madomakase: PhoneDoor = the version that is here, PhoneDoorCert = the SHA-256 of its certificate, PhoneDoorError.
// Shared by MadomakaseHelper, MadomakaseSettings (PhonePage.cs) and mado. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

public static class Phones
{
    public const int Port = 5235;
    public const string Key = "phones", WithPhone = "phone";
    const string CodeMark = "madoai1.";
    const int Most = 10;

    public sealed class Phone { public string Id = "", Name = "", Hash = ""; public DateTime Added; }

    // ---------------------------------------------------------------- on or off
    static string State(string name) { try { return Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\madomakase", name, null) as string ?? ""; } catch { return ""; } }
    public static string Installed { get { return State("PhoneDoor"); } }
    public static string Certificate { get { string c = State("PhoneDoorCert"); return Regex.IsMatch(c, @"\A[0-9a-f]{64}\z") ? c : ""; } }
    public static string Error { get { return State("PhoneDoorError"); } }

    // are its parts there at all? Without them nobody listens, whatever was switched on before
    public static bool There(Dictionary<string, object> s) { return Json.Bool(Json.Get(s, WithPhone), false); }
    public static void Show(bool on) { var s = HelperSettings.Load(); if (on) s[WithPhone] = true; else s.Remove(WithPhone); HelperSettings.Save(s); }
    // their names on the page AI
    public static readonly string[] Rows = { "Phones", "Add a phone", "Without the camera" };

    public static bool On(Dictionary<string, object> s) { return There(s) && Json.Bool(Json.Get(Json.Get(s, Key), "on"), false); }
    public static void Switch(bool on)
    {
        var s = HelperSettings.Load();
        if (on) s[Key] = new Dictionary<string, object> { { "on", true } }; else s.Remove(Key);
        HelperSettings.Save(s);
    }

    // ---------------------------------------------------------------- the phones
    static string FilePath { get { return Path.Combine(Path.GetDirectoryName(HelperSettings.FilePath), "phones.json"); } }
    static string Hash(string key) { using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(Encoding.ASCII.GetBytes(key))).Replace("-", "").ToLowerInvariant(); }

    public static List<Phone> All()
    {
        if (!File.Exists(FilePath)) return new List<Phone>();
        return Json.List(Json.Get(Json.ReadFile(FilePath), "phones")).Select(o =>
        {
            DateTime at;
            DateTime.TryParse(Json.Get(o, "added") as string, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out at);
            return new Phone { Id = Json.Get(o, "id") as string ?? "", Name = Json.Get(o, "name") as string ?? "", Hash = Json.Get(o, "key") as string ?? "", Added = at };
        }).Where(p => p.Id != "" && Regex.IsMatch(p.Hash, @"\A[0-9a-f]{64}\z")).ToList();
    }
    static void Save(List<Phone> all)
    {
        Json.WriteFile(FilePath, new Dictionary<string, object> { { "phones", all.Select(p => (object)new Dictionary<string, object> { { "id", p.Id }, { "name", p.Name }, { "key", p.Hash }, { "added", p.Added.ToString("o") } }).ToList() } });
    }

    // whose key is it? null: nobody's. header: "Bearer ..."
    public static Phone Who(string header)
    {
        var m = Regex.Match(header ?? "", @"\ABearer ([A-Za-z0-9_-]{43})\z");
        if (!m.Success) return null;
        string h = Hash(m.Groups[1].Value);
        return All().FirstOrDefault(p => p.Hash == h);
    }

    static byte[] Chance(int n) { var b = new byte[n]; using (var r = RandomNumberGenerator.Create()) r.GetBytes(b); return b; }
    static string Text(byte[] b) { return Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_'); }

    // The code for a new phone: where this PC is, the key, the certificate. It is not kept
    public static string Add(string name, List<string> addresses, string certificate)
    {
        name = Regex.Replace(name ?? "", @"[\x00-\x1f\x7f]+", " ").Trim();
        if (name == "") throw new InvalidOperationException("Give the phone a name first");
        if (name.Length > 40) name = name.Substring(0, 40);
        if (certificate == "") throw new InvalidOperationException("Switch it on first");
        if (addresses.Count == 0) throw new InvalidOperationException("This PC is in no home network and no VPN");
        var all = All();
        if (all.Any(p => p.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase))) throw new InvalidOperationException("There is a phone with this name already");
        if (all.Count >= Most) throw new InvalidOperationException("There are too many phones");
        string key = Text(Chance(32));
        all.Add(new Phone { Id = BitConverter.ToString(Chance(4)).Replace("-", "").ToLowerInvariant(), Name = name, Hash = Hash(key), Added = DateTime.UtcNow });
        Save(all);
        return CodeMark + Text(Encoding.UTF8.GetBytes(Json.Write(new Dictionary<string, object> { { "a", addresses.Take(6).Select(a => (object)(a + ":" + Port)).ToList() }, { "k", key }, { "c", certificate }, { "n", Environment.MachineName } })));
    }

    // it can ask no more, at once
    public static void Remove(string id) { var all = All(); if (all.RemoveAll(p => p.Id == id) > 0) Save(all); }
    public static void Forget() { try { File.Delete(FilePath); } catch (IOException) { } }
}
