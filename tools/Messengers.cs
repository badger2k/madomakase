// Messengers: WhatsApp, Signal and Telegram for the bar's Messages widget: is one here, does Windows get its notifications, and
// the links (whatsapp:, sgnl:, tg:) that open a chat in it. Nothing here signs in anywhere, reads chats or sends anything: the
// programs do that themselves.
// Shared by MadomakaseHelper (Messages.cs) and MadomakaseSettings (Extras.cs). C# 5, ASCII only.
using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

public static class Messengers
{
    public sealed class App
    {
        public string Id, Name, Scheme;
        public string Sender;                                    // the name Windows knows its notifications by; null: ask Windows
    }

    public static readonly App[] All =
    {
        new App { Id = "whatsapp", Name = "WhatsApp", Scheme = "whatsapp" },
        new App { Id = "signal", Name = "Signal", Scheme = "sgnl", Sender = "org.whispersystems.signal-desktop" },
        new App { Id = "telegram", Name = "Telegram", Scheme = "tg", Sender = "Telegram.TelegramDesktop" },
    };

    public static App Find(string id) { return All.FirstOrDefault(a => a.Id == id); }

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    static extern int AssocQueryString(uint flags, int what, string name, string extra, StringBuilder found, ref uint length);
    const uint IsProtocol = 0x1000;
    const int Executable = 2, AppId = 21;

    static string Handler(string scheme, int what)
    {
        uint n = 1024;
        var b = new StringBuilder(1024);
        return AssocQueryString(IsProtocol, what, scheme, null, b, ref n) == 0 ? b.ToString() : "";
    }

    // Is there a program for its links? The same question for one from the Store and any other, wherever it is installed.
    public static bool Here(App a) { return Handler(a.Scheme, Executable) != "" || Handler(a.Scheme, AppId) != ""; }
    public static bool Here(string id) { var a = Find(id); return a != null && Here(a); }

    // Why no new messages of it can show: "windows": its notifications are off in Windows; "app": it never gave Windows one, as
    // Telegram does until that is switched on in it. "": nothing known against it.
    public static string Quiet(App a)
    {
        string sender = a.Sender ?? Handler(a.Scheme, AppId);
        if (sender == "") return "";
        try
        {
            using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Notifications\Settings\" + sender))
            {
                if (k == null) return a.Id == "telegram" ? "app" : "";
                return k.GetValue("Enabled") as int? == 0 ? "windows" : "";
            }
        }
        catch { return ""; }
    }

    // What goes into a link: a phone number with its country code (+49170..., 0049170...), for Telegram also @name. null: neither.
    public static string Clean(string id, string s)
    {
        s = (s ?? "").Trim();
        if (id == "telegram" && Regex.IsMatch(s, @"^@?[A-Za-z][A-Za-z0-9_]{3,31}\z")) return "@" + s.TrimStart('@');
        if (!Regex.IsMatch(s, @"^(\+|00)[0-9 ()/.\-]{6,30}\z")) return null;
        string digits = Regex.Replace(s.Replace("(0)", ""), "[^0-9]", "");                      // +49 (0)170: the 0 is only for calls within the country
        if (!s.StartsWith("+", StringComparison.Ordinal)) digits = digits.Substring(2);
        return Regex.IsMatch(digits, @"^[1-9][0-9]{6,14}\z") ? "+" + digits : null;
    }

    public const int Longest = 2000;                             // Windows takes no longer links

    // to: as Clean gives it. The text only waits in the chat; sending it is up to the user. Signal has no link with a text.
    public static string Link(App a, string to, string text)
    {
        text = (text ?? "").Trim();
        string number = to.TrimStart('+');
        if (a.Id == "signal") return "sgnl://signal.me/#p/+" + number;
        if (a.Id == "whatsapp") return "whatsapp://send?phone=" + number + (text == "" ? "" : "&text=" + Uri.EscapeDataString(text));
        if (text.StartsWith("@", StringComparison.Ordinal)) text = " " + text;                    // Telegram would call a bot
        return "tg://resolve?" + (to[0] == '@' ? "domain=" + to.Substring(1) : "phone=" + number) + (text == "" ? "" : "&text=" + Uri.EscapeDataString(text));
    }
}
