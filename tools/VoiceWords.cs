// VoiceWords: what somebody said (Voice.cs), sorted: a text to type, a task, a timer, an alarm, an event, a question for the AI, a command, or a wish
// what to do with the text that is marked. And times as they are spoken ("half past nine", "halb zehn", "heute Abend um 8", "9.30 Uhr")
// written the way the readers of tasks, timers, alarms and events know them (Remind.cs, Timers.cs, CalendarEdit.cs). English and German.
//
// Only the first words decide, and only where they can hardly begin a sentence of a text: "Task: ...", "Timer 10 minutes", "Remind me ...". Some
// need the pause behind them, which the engine writes as a comma or a full stop: "Ask, ..." but not "Ask him ...". Wrong all the same: the notice has
// "As text". Nothing here does anything; it is the same for what a phone sends (PhoneDoor.cs).
// Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

public static class VoiceWords
{
    // Kind: text, task, aitask, timer, alarm, event, ask, command, own (Command: its id), unknown (a command nobody knows), change. Text: what it is about; When: the time of a task in
    // words; Command, With: see Commands. Maybe: a change only if a text is marked, else it is a text like any other
    public sealed class Said { public string Kind = "text", Text = "", When = "", Command = "", With = ""; public bool Maybe; }

    const RegexOptions Any = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    const string Pause = @"\s*[,.:;!?]+\s*", Gap = @"(?:\s*[,.:;!?]+\s*|\s+)";
    static Match M(string s, string p) { return Regex.Match(s, p, Any); }
    static bool Has(string s, string p) { return Regex.IsMatch(s, p, Any); }
    static string R(string s, string p, string by) { return Regex.Replace(s, p, by, Any); }
    static string R(string s, string p, MatchEvaluator by) { return Regex.Replace(s, p, by, Any); }
    static string Plain(string s) { return Regex.Replace(Regex.Replace(s ?? "", @"\p{C}", " "), @"\s+", " ").Trim(); }

    // mine: the user's own commands, and what is changed about those that are built in (VoiceOwn.cs)
    public static Said Sort(string said, DateTime now, bool sort, bool commands, bool change, VoiceOwn.Mine mine = null)
    {
        said = Plain(said);
        if (mine == null) return Sorted(said, now, sort, commands, change, null);
        string bare = VoiceOwn.Bare(said);
        if (commands) foreach (var c in mine.Own) if (c.Alone && VoiceOwn.Ways(c.Say).Any(w => VoiceOwn.Bare(w) == bare)) return new Said { Kind = "own", Command = c.Id, Text = said };
        // a further word for one that is built in: as if that one had been said
        foreach (var b in VoiceOwn.All)
        {
            string[] more; Match m;
            if (!b.Word || !mine.More.TryGetValue(b.Id, out more) || !(m = M(said, "^(?:" + Words(more) + ")" + Gap)).Success || said.Length == m.Length) continue;
            var w = Sorted(b.Canon + said.Substring(m.Length), now, sort, commands, change, mine);
            if (b.Id == "computer" ? w.Kind == "command" || w.Kind == "own" || w.Kind == "unknown" : w.Kind == b.Id) return mine.Off.Contains(w.Kind) ? new Said { Text = said } : w;
        }
        var s = Sorted(said, now, sort, commands, change, mine);
        return mine.Off.Contains(s.Kind) ? new Said { Text = said } : s;
    }
    static string Words(IEnumerable<string> ways) { return string.Join("|", ways.Select(w => string.Join(@"[\s,.\-]{1,3}", Regex.Split(w, @"[\s\-]+").Where(x => x != "").Select(Regex.Escape)))); }

    // one of the user's own, behind "Computer": the same letters; near: or nearly
    static VoiceOwn.Command Own(string said, VoiceOwn.Mine mine, bool near)
    {
        string bare = VoiceOwn.Bare(said);
        if (mine == null || bare.Length < 2) return null;
        var all = mine.Own.SelectMany(c => VoiceOwn.Ways(c.Say).Select(w => new { c, far = Steps(bare, VoiceOwn.Bare(w)), long_ = VoiceOwn.Bare(w).Length })).OrderBy(x => x.far).ToList();
        var best = all.FirstOrDefault();
        if (best == null || best.far > (near ? best.long_ / 6 : 0)) return null;
        return best.far > 0 && all.Count(x => x.far == best.far && x.c != best.c) > 0 ? null : best.c;
    }
    static Said Command(string said, VoiceOwn.Mine mine)
    {
        if (mine == null) return Command(said);
        Func<VoiceOwn.Command, Said> his = c => c == null ? null : new Said { Kind = "own", Command = c.Id, Text = End(said) };
        var own = his(Own(said, mine, false));
        if (own != null) return own;
        Said w = null;
        foreach (var b in VoiceOwn.All)
        {
            string[] more; Match m;
            if (b.Word || !mine.More.TryGetValue(b.Id, out more) || !(m = M(said, "^(?:" + Words(more) + ")(?=\\W|$)")).Success) continue;
            w = Command(b.Canon + " " + said.Substring(m.Length).Trim(' ', ',', '.', '!'));
            if (w != null && BuiltIn(w) == b.Id) break;
            w = null;
        }
        w = w ?? Command(said);
        // "night light off" is near to one's own "night light on", but means the other thing
        return w == null ? his(Own(said, mine, true)) : mine.Off.Contains(BuiltIn(w)) ? null : w;
    }
    static string BuiltIn(Said w) { return w.Command == "mute" ? "volume" : w.Command == "settings" ? "open" : w.Command; }

    static Said Sorted(string said, DateTime now, bool sort, bool commands, bool change, VoiceOwn.Mine mine)
    {
        var text = new Said { Text = said };
        if (said == "") return text;
        Match m;
        if (sort)
        {
            string rest = null;
            // before "task", as that begins it, too: "Task for the AI, ...", "KI-Aufgabe, ...", "Send to AI, ..."
            if ((m = M(said, "^(?:please |bitte )?(?:(?:new |neue |neuer |neuen )?(?:(?:ai|a\\.i\\.|k[a-z]?|kai|k\\.i\\.)[ -]?(?:tasks?|aufgaben?|auftrag|job)|(?:task|aufgabe|auftrag|job),? (?:for|to|an|f\u00fcr) " + AiName + ")|(?:send|schicke?|sende?)(?: this| das)?(?: to| an)? " + AiName + "|(?:send|schicke?|sende?) an " + AiName + ")(?:" + Gap + ")")).Success && said.Length > m.Length)
            { var t = AiTask(said.Substring(m.Length), now, false); if (t != null) return t; }
            // "Ask the AI every day at 8 how ...": the time comes first, so it is when to ask, and not a part of the question
            if ((m = M(said, "^(?:ask|frage?t?)(?: mal)? " + AiName + Gap)).Success && said.Length > m.Length)
            { var t = AiTask(said.Substring(m.Length), now, true); if (t != null) return t; }
            // "Task force", "Aufgabe der Woche" begin a text
            if ((m = M(said, "^(?:(?:new |neue |neuer |weitere )?(?:tasks?|aufgaben?|to-?do|todos?|reminder|erinnerung)" + Pause + "|(?:new task|neue aufgabe) |task (?!forces?\\b|managers?\\b|bars?\\b|lists?\\b|is\\b|was\\b|and\\b|or\\b|of\\b|for\\b)|aufgabe (?!ist\\b|war\\b|wird\\b|de[rsnm]\\b|die\\b|eines?r?\\b|von\\b|vom\\b|f\u00fcr\\b|und\\b|oder\\b|\\d))")).Success) rest = said.Substring(m.Length);
            else if ((m = M(said, "^(?:please |bitte )?(?:remind me|erinner[en]? mich)(?: please| bitte)?" + Gap)).Success) rest = said.Substring(m.Length);
            if (rest != null) { var t = Task(rest, now); if (t != null) return t; }

            if ((m = M(said, "^(?:please |bitte )?(?:(?:set|start|make|stelle?|starte?|mache?)(?: me| mir)? )?(?:(?:a|an|the|einen|eine|den) )?(?:new |neuen? )?(?:(?<n>[\\w-]+?)[ -])?(?<t>timer|taima)(?:" + Gap + "|$)")).Success)
            { var t = Timer(said.Substring(m.Length), m.Groups["n"].Value); if (t != null) return t; }

            if ((m = M(said, "^(?:please |bitte )?(?:(?:set|make|stelle?|mache?)(?: me| mir)? )?(?:(?:a|an|the|einen|den) )?(?:new |neuen? )?(?:alarm|wecker|wecke(?! mich))(?:" + Gap + ")|^(?:please |bitte )?(?:wake me(?: up)?|wecke? mich)(?: please| bitte)?(?:" + Gap + ")")).Success)
            { var t = Alarm(said.Substring(m.Length)); if (t != null) return t; }

            if ((m = M(said, "^(?:new |neuer |neuen? |neues )?(?:event|appointment|termin|ereignis|calendar|kalender)(?<p>" + Pause + "| )")).Success)
            { var t = Event(said.Substring(m.Length), now, m.Groups["p"].Value.Trim() != ""); if (t != null) return t; }

            if ((m = M(said, "^(?:ask|fragen?|fragt|question)" + Pause + "|^(?:ask|frage?t?)(?: mal)? " + AiName + Gap
                + "|^(?:ask|question) (?=(?:what|who|whose|how|when|where|why|which)\\b)|^(?:frage?) (?=(?:was|wer|wen|wem|wessen|wie|wie ?viele?|wann|wo|woher|wohin|warum|wieso|weshalb|welche[rsmn]?)\\b)")).Success && said.Length > m.Length)
                return new Said { Kind = "ask", Text = Big(said.Substring(m.Length)) };
        }
        if (commands && (m = M(said, "^(?:hey |okay |ok )?(?:computer|desktop|madomakase|(?<u>mado|mato|mardo|motto|m\u00e4del))(?<p>" + Gap + ")")).Success && said.Length > m.Length)
        {
            // the name is no word of a language, and the engine writes one that sounds like it: that counts only before a command
            var c = Command(said.Substring(m.Length), mine);
            if (c != null) return c;
            if (m.Groups["p"].Value.Trim() != "" && !m.Groups["u"].Success) return new Said { Kind = "unknown", Text = said.Substring(m.Length).TrimEnd('.', '!', ' ') };
        }
        if (change)
        {
            if ((m = M(said, "^(?:change|edit|\u00e4ndern|\u00e4ndere|\u00e4nderung|bearbeiten?)" + Pause)).Success && said.Length > m.Length) return new Said { Kind = "change", Text = Big(said.Substring(m.Length)) };
            if (said.Length <= 160 && Has(said, Wish)) return new Said { Kind = "change", Text = said, Maybe = true };
        }
        return text;
    }

    // what can be said to a marked text without "Change" before it
    const string This = "(?:this|that|it|(?:this|the) (?:text|paragraph|sentence|section|list|part|e-?mail)|das|dies|diesen?|es|(?:den|diesen) (?:text|absatz|satz|abschnitt|teil)|die liste|die (?:e-?)?mail)";
    const string Wish = "^(?:please |bitte )?(?:"
        + "make " + This + " .{2,}|(?:re)?(?:write|phrase|word) " + This + "\\b.*|(?:shorten|summari[sz]e|simplify|improve|polish|correct|fix|expand|translate|format) " + This + "\\b.*"
        + "|(?:fix|correct|check) (?:the )?(?:spelling|grammar|typos|mistakes|errors)\\b.*|translate (?:in)?to .{3,}|turn " + This + " into .{2,}"
        + "|mache?t? " + This + " (?-i:[a-z\u00e4\u00f6\u00fc]).+|(?:schreib|formulier|formuliere?|schreibe?)t? " + This + " .{2,}|(?:k\u00fcrze?|verbessere?|vereinfache?|korrigiere?|\u00fcbersetze?|erweitere?|formatiere?|fasse?)t? " + This + "\\b.*"
        + "|(?:korrigiere?|pr\u00fcfe?|verbessere?) (?:die )?(?:rechtschreibung|grammatik|fehler|tippfehler)\\b.*|\u00fcbersetze? ins? .{3,})$";

    static string Big(string s) { s = s.Trim(); return s == "" ? s : char.ToUpper(s[0], CultureInfo.CurrentCulture) + s.Substring(1); }
    static string End(string s) { return s.Trim().TrimEnd('.', '!', ',', ';', ':', '?', ' '); }

    // ---------------------------------------------------------------- tasks
    static Said Task(string rest, DateTime now)
    {
        rest = Times(End(rest), now).Trim(' ', ',');
        // "remind me to ...", "erinnere mich an ..."; also behind the time: "in 10 minutes to ..."
        rest = R(rest, "^(?:to|about|of|that|an|ans|daran|dass|ob)(?:,| ) ?", "");
        if (rest == "") return null;
        string when, left = Remind.Understood(rest, false, now, out when);
        if (when == "")
        {
            // in the middle, as in German: "den Zahnarzt morgen um 9 Uhr anrufen". The longest part that is a time
            var w = rest.Split(' ');
            for (int n = Math.Min(6, w.Length - 1); n > 0 && when == ""; n--)
                for (int i = 0; i + n <= w.Length && when == ""; i++)
                {
                    string part = string.Join(" ", w.Skip(i).Take(n)), other = string.Join(" ", w.Take(i).Concat(w.Skip(i + n))), found;
                    if (i > 0 && Has(w[i - 1], "^(?:by|for|until|till|from|since|before|after|the|this|next|last|of|f\u00fcr|bis|von|seit|vor|nach|ab|de[rnms]|die|das|zum|zur)$")) continue;
                    // a day alone only at an end: "buy the friday paper"
                    if (!Has(part, "\\d|^(?:tomorrow|morgen|today|heute|every|jede|t\u00e4glich|daily)") && i > 0 && i + n < w.Length) continue;
                    string kept = Remind.Understood("x " + part.TrimEnd(','), false, now, out found);
                    if (found != "" && kept == "x") { when = found; left = other; }
                }
        }
        left = R(left.Trim(' ', ','), "^(?:to|about|of|that|an|ans|daran|dass)(?:,| ) ?", "");
        left = R(left, "(?:,| )(?:daran|on|at|am|um|an)$", "").Trim(' ', ',');
        return left == "" ? null : new Said { Kind = "task", Text = Big(left), When = when };
    }

    // "die K", "die KE", "die KD": what the models make of "KI" now and then
    const string AiName = "(?:the |die |den |der |my |meine[rn]? )?(?:ai|a\\.i\\.|ki|k\\.i\\.|(?<=\\bdie )(?:k[a-z]?|kai|kia|key)|claude|codex|gemini|assistant|assistent(?:en)?)\\b";
    // For the AI the words stay as they were said, but for the time. first: only with a time, and only one at the start
    static Said AiTask(string rest, DateTime now, bool first)
    {
        string when, timed = Times(End(rest), now).Trim(' ', ','), left = Remind.Understood(timed, true, now, out when).Trim(' ', ',');
        if (when != "" && first && !timed.EndsWith(left, StringComparison.Ordinal)) when = "";
        if (when == "") return first || End(rest) == "" ? null : new Said { Kind = "aitask", Text = Big(rest) };
        left = R(left, "^(?:to|that|dass|und|and)(?:,| ) ?", "");
        return left == "" ? null : new Said { Kind = "aitask", Text = Big(left), When = when };
    }

    // ---------------------------------------------------------------- timers and alarms
    static Said Timer(string rest, string name)
    {
        rest = Lengths(End(rest));
        const string unit = "(?:\\d{1,4} ?(?:hours?|stunden?|h)\\b)?[ ,]*(?:\\d{1,4} ?(?:minutes?|minuten?|min)\\b)?[ ,]*(?:\\d{1,4} ?(?:seconds?|sekunden?|sek)\\b)?";
        foreach (Match m in Regex.Matches(rest, "(?=\\d)" + unit, Any))
        {
            string span = m.Value.Trim(' ', ','), none;
            if (span == "" || Timers.Length(span, out none) <= 0 || none != "") continue;
            string a = R(rest.Substring(0, m.Index).Trim(' ', ','), "(?:^|[ ,]+)(?:for|f\u00fcr|auf|of|von|\u00fcber|to|in)$", ""), b = rest.Substring(m.Index + m.Length).Trim(' ', ',');
            string what = (a + " " + b).Trim();
            what = R(what, "^(?:(?:for|f\u00fcr|called|named|namens|mit dem namen)(?: |$))?(?:(?:the|my|die|den|das|meine?n?)(?: |$))?", "");
            if (Has(name, "^(?:a|an|the|einen|eine|den|new|neuen?|set|start|stelle?|starte?)?$")) name = "";
            return new Said { Kind = "timer", Text = Big(what != "" ? what : name), When = R(span, ",", "") };
        }
        return null;
    }

    static Said Alarm(string rest)
    {
        rest = R(rest, "^(\\d{1,2})[. ]?(\\d{2})(?= ?(?:uhr|am|pm|a\\.m|p\\.m)?\\.?$)", "$1:$2");
        rest = R(Times(End(rest), new DateTime(2000, 1, 1), true), " ?, ?", " ");
        rest = R(rest, "^(?:for|auf|to|f\u00fcr) ", "");
        rest = R(rest, "(?:^| )(?:tomorrow|today|morgen|heute)(?= |$)", " ").Trim();          // an alarm rings the next time it is that late
        rest = R(rest, "^(?:for|auf|to) ", "");
        string days, text, time = Timers.AlarmTime(rest, out days, out text);
        if (time == "") return null;
        text = R(text.Trim(' ', ','), "^(?:for|f\u00fcr|to|um|named|namens) ", "");
        return new Said { Kind = "alarm", Text = Big(text), When = time, With = days };
    }

    // ---------------------------------------------------------------- events
    static Said Event(string rest, DateTime now, bool sure)
    {
        rest = Big(Times(End(rest), now).Trim(' ', ','));
        var w = CalendarEdit.Read(rest, now, null);
        if (!w.Said || w.Title == "" || !sure && w.Day) return null;                         // "Termin am Freitag passt mir"
        return new Said { Kind = "event", Text = rest };
    }

    // ---------------------------------------------------------------- times as they are spoken
    static readonly Dictionary<string, int> numbers = Numbers();
    static readonly string Number = "(?:" + string.Join("|", numbers.Keys.OrderByDescending(k => k.Length)) + ")";
    static Dictionary<string, int> Numbers()
    {
        var all = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var en = "zero one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen".Split(' ');
        var de = "null eins zwei drei vier f\u00fcnf sechs sieben acht neun zehn elf zw\u00f6lf dreizehn vierzehn f\u00fcnfzehn sechzehn siebzehn achtzehn neunzehn".Split(' ');
        for (int i = 0; i < 20; i++) { all[en[i]] = i; all[de[i]] = i; }
        var tens = "twenty thirty forty fifty".Split(' '); var zig = "zwanzig drei\u00dfig vierzig f\u00fcnfzig".Split(' ');
        for (int t = 0; t < 4; t++)
            for (int i = 0; i < 10; i++)
            {
                int n = (t + 2) * 10 + i;
                if (i == 0) { all[tens[t]] = n; all[zig[t]] = n; } else { all[tens[t] + " " + en[i]] = all[tens[t] + "-" + en[i]] = n; all[(i == 1 ? "ein" : de[i]) + "und" + zig[t]] = n; }
            }
        all["zwo"] = 2; return all;
    }
    static int N(string s) { int n; return numbers.TryGetValue(s, out n) ? n : int.Parse(s, CultureInfo.InvariantCulture); }
    static readonly string Num = "(?:\\d{1,2}|" + Number + ")";
    static string Clock(int hour, int minute) { minute += hour * 60; minute = (minute + 1440) % 1440; return minute / 60 + ":" + (minute % 60).ToString("00"); }

    const string Unit = "(?:uhr|o'?clock|o\u2019clock|a\\.?m\\b|p\\.?m\\b|minut|stund|sekund|hour|second|tag|day|woche|week)";

    // numbers in words, where they belong to a time
    static string Digits(string s)
    {
        s = R(s, "\\b(" + Number + ")(?= (?:" + Number + "|\\d{1,2})? ?" + Unit + ")", m => N(m.Value).ToString());
        s = R(s, "\\b(" + Number + ")(?= ?" + Unit + ")", m => N(m.Value).ToString());
        s = R(s, "(?<=\\b(?:at|um|from|von|bis|until|till|gegen|ab|past|nach|vor|halb|half|uhr|alarm|wecker) )(" + Number + ")(?![\\w-])", m => N(m.Value).ToString());
        s = R(s, "(?<=\\b(?:um|at) )(" + Number + ")(?= (?:nach|vor|past|to|minuten|minutes)\\b)", m => N(m.Value).ToString());
        return R(s, "(?<=\\b(?:at|from|um|von) \\d{1,2} )(" + Number + ")(?![\\w-])", m => N(m.Value).ToString());          // at 9 thirty
    }

    // waking: for an alarm 5 is in the morning
    public static string Times(string s, DateTime now, bool waking = false)
    {
        s = " " + Lengths(Plain(s)) + " ";
        s = R(s, "(?<= from " + Num + "(?: thirty)? to )(" + Number + ")(?![\\w-])", m => N(m.Value).ToString());
        s = " " + Digits(s.Trim()) + " ";
        s = R(s, "\\b(a|p)\\.\\s?m\\b\\.?", "$1m");
        s = R(s, "(\\d) ?o['\u2019]?clock", "$1:00").Replace(":00:00", ":00");
        // half past nine, a quarter to ten, 10 past 8; halb zehn, Viertel nach neun, zehn nach acht
        s = R(s, " half(?: past)? (" + Num + ")(?!\\d|[:.]\\d)", m => " " + Clock(N(m.Groups[1].Value), 30));
        s = R(s, " (?:a )?quarter (past|after|to|before|of) (" + Num + ")(?!\\d|[:.]\\d)", m => " " + Clock(N(m.Groups[2].Value), Has(m.Groups[1].Value, "past|after") ? 15 : -15));
        s = R(s, " at (" + Num + ")(?: minutes)? (past|after|to|before) (" + Num + ")(?!\\d|[:.]\\d)", m => " at " + Clock(N(m.Groups[3].Value), Has(m.Groups[2].Value, "past|after") ? N(m.Groups[1].Value) : -N(m.Groups[1].Value)));
        s = R(s, " halb (" + Num + ")(?!\\d|[:.]\\d)", m => " " + Clock(N(m.Groups[1].Value), -30));
        s = R(s, " (?:ein )?viertel (nach|vor) (" + Num + ")(?!\\d|[:.]\\d)", m => " " + Clock(N(m.Groups[2].Value), Has(m.Groups[1].Value, "nach") ? 15 : -15));
        s = R(s, " dreiviertel (\\d{1,2})(?!\\d|[:.]\\d)", m => " " + Clock(N(m.Groups[1].Value), -15));
        s = R(s, " um (" + Num + ")(?: minuten)? (nach|vor) (" + Num + ")(?!\\d|[:.]\\d)", m => " um " + Clock(N(m.Groups[3].Value), Has(m.Groups[2].Value, "nach") ? N(m.Groups[1].Value) : -N(m.Groups[1].Value)));
        // 9.30, 9 Uhr 30, 9 30
        s = R(s, "(?<![\\d.,])(\\d{1,2})[.](\\d{2})(?= ?(?:uhr|am|pm)\\b)", "$1:$2");
        s = R(s, "(?<= (?:at|from|until|till|to|um|von|bis|gegen|ab|auf|for|-) )(\\d{1,2})[.](\\d{2})(?!\\d|[.]\\d)", "$1:$2");
        s = R(s, "(?<![\\d.:])(\\d{1,2}) uhr (?:und )?(\\d{1,2})(?!\\d|[.:]\\d|\\.? ?(?:minut|uhr|stund))", m => m.Groups[1].Value + ":" + N(m.Groups[2].Value).ToString("00"));
        s = R(s, "(?<= (?:at|from) )(\\d{1,2}) (\\d{2})(?!\\d|[.:]\\d)", "$1:$2");
        // "von 9 bis 10:30 Uhr" is how the reader of events knows it, too
        s = R(s, "\\b(?:at|um|am|zu) (?:noon|mittag)\\b|\\b(?:at|um) 12 (?:noon|uhr mittags)\\b", "at 12:00");
        s = R(s, "\\b(?:at|um) (?:midnight|mitternacht)\\b", "at 0:00");

        // days. In German the day after tomorrow is a word, but the tasks do not know it; a date suits them all
        Func<DateTime, string> date = d => d.Day + "." + d.Month + "." + (d.Year == now.Year ? "" : d.Year.ToString());
        s = R(s, "\\b(?:the )?day after tomorrow\\b|\\b\u00fcbermorgen\\b", date(now.AddDays(2)));
        string months = string.Join("|", Enumerable.Range(1, 12).SelectMany(i => new[] { Month("en-US", i), Month("de-DE", i) }).Distinct().OrderByDescending(x => x.Length));
        s = R(s, "(?<![\\d.:])(?:(?:on )?the )?(\\d{1,2})(?:\\.|st|nd|rd|th)? (?:of )?(" + months + ")(?:,? (20\\d\\d))?\\b", m => N(m.Groups[1].Value) + "." + MonthOf(m.Groups[2].Value) + "." + m.Groups[3].Value);
        s = R(s, "\\b(" + months + ") (?:the )?(\\d{1,2})(?:st|nd|rd|th)?(?![\\d:.]\\d)(?:,? (20\\d\\d))?\\b", m => N(m.Groups[2].Value) + "." + MonthOf(m.Groups[1].Value) + "." + m.Groups[3].Value);
        s = R(s, "(?<= )(?:vom|from) (?:the )?(?=\\d{1,2}\\.)", "");                            // vom 3. bis 10.8.
        string week = string.Join("|", Enumerable.Range(0, 7).SelectMany(i => new[] { "en-US", "de-DE" }.Select(c => new CultureInfo(c).DateTimeFormat.DayNames[i].ToLowerInvariant())).Distinct());
        s = R(s, "\\b(?:next|this|coming|n\u00e4chste[nr]?|kommende[nr]?|diese[nr]?) (?=(?:" + week + ")\\b)", "");
        s = R(s, "\\b(?:on|am) (?=(?:" + week + ")\\b)", "");

        // the part of the day says which 8 is meant
        int usual = 0;
        bool late = false, night = false;
        Func<string, string> part = p =>
        {
            p = p.ToLowerInvariant();
            bool noon = p.StartsWith("mittag", StringComparison.Ordinal), afternoon = p.Contains("noon") || p.Contains("nachmittag"), evening = p.StartsWith("even", StringComparison.Ordinal) || p.StartsWith("abend", StringComparison.Ordinal) || p.Contains("night") || p.StartsWith("nacht", StringComparison.Ordinal);
            late = afternoon || evening; night = p.Contains("night") || p.StartsWith("nacht", StringComparison.Ordinal); usual = noon ? 12 : afternoon ? 15 : evening ? 19 : 9;
            return "";
        };
        s = R(s, "\\btonight\\b", m => { part("evening"); return "today"; });
        s = R(s, "\\bthis (morning|afternoon|evening)\\b", m => { part(m.Groups[1].Value); return "today"; });
        s = R(s, "\\b(tomorrow|" + week + ") (morning|afternoon|evening|night)\\b", m => { part(m.Groups[2].Value); return m.Groups[1].Value; });
        s = R(s, "\\b(heute|morgen|" + week + "|\\d{1,2}\\.\\d{1,2}\\.) (fr\u00fch|morgens?|vormittags?|mittags?|nachmittags?|abends?|nachts?)\\b", m => { part(m.Groups[2].Value); return m.Groups[1].Value; });
        s = R(s, "\\b(?:every|each) (morning|afternoon|evening|night)\\b", m => { part(m.Groups[1].Value); return "every day"; });
        s = R(s, "\\bjeden (morgen|vormittag|mittag|nachmittag|abend)\\b|\\bjede (nacht)\\b", m => { part(m.Groups[1].Value + m.Groups[2].Value); return "jeden tag"; });
        s = R(s, "(?<=\\d(?: uhr)?) (?:in the (morning|afternoon|evening)|at (night)|(morgens|fr\u00fch|vormittags|nachmittags|abends|nachts)|am (abend|nachmittag|vormittag|morgen))\\b", m => { part(m.Groups[1].Value + m.Groups[2].Value + m.Groups[3].Value + m.Groups[4].Value); return ""; });
        bool any = false;
        {
            s = R(s, "(?<=\\b(?:at|um|from|until|till|von|bis|gegen|ab|(?<=\\b(?:from|at) \\d{1,2}(?::\\d\\d)? )to) )(\\d{1,2})(:\\d{2})?(?: uhr)?(?!\\d|[.:]\\d|\\s?(?:am|pm)\\b)|\\b(\\d{1,2})(:\\d{2})? uhr\\b|\\b(\\d{1,2})(:\\d{2})(?!\\d| ?(?:am|pm))", m =>
            {
                any = true;
                int h = N(m.Groups[1].Value + m.Groups[3].Value + m.Groups[5].Value);
                bool pm = usual == 0 ? !waking && h > 0 && h < 6 : night ? h > 5 : late;
                return (pm && h < 12 && h > 0 ? h + 12 : h) + (m.Groups[2].Value + m.Groups[4].Value + m.Groups[6].Value + ":00").Substring(0, 3);
            });
            if (usual > 0 && !any && !Has(s, "\\d ?(?:am|pm)\\b")) s = R(s, "\\b(today|tomorrow|heute|morgen|every day|jeden tag|" + week + "|\\d{1,2}\\.\\d{1,2}\\.)(?= )", "$1 " + usual + ":00");
        }
        return Plain(s);
    }

    static string Month(string culture, int i) { return new CultureInfo(culture).DateTimeFormat.GetMonthName(i).ToLowerInvariant(); }
    static int MonthOf(string name) { return Enumerable.Range(1, 12).First(i => new[] { Month("en-US", i), Month("de-DE", i) }.Contains(name.ToLowerInvariant())); }

    // "one and a half hours", "1,5 Stunden", "eine Stunde und 20 Minuten", "half an hour"
    static string Lengths(string s)
    {
        s = " " + s + " ";
        s = R(s, "\\b(?:(?:a|an|one|eine[rmn]?) )?(?:three quarters of an hour|dreiviertelstunde|dreiviertel stunde)\\b", "45 min");
        s = R(s, "\\b(?:(?:a|eine[rmn]?) )?(?:quarter of an hour|quarter hour|viertelstunde|viertel stunde)\\b", "15 min");
        s = R(s, "\\b(?:an|one|1) hour and (?:a half|30 minutes)\\b|\\b(?:anderthalb|eineinhalb|einundeinhalb) stunden\\b", "90 min");
        s = R(s, "\\b(" + Number + "|\\d{1,2}) and a half (hours?|minutes?)\\b", m => m.Groups[2].Value.ToLowerInvariant()[0] == 'h' ? N(m.Groups[1].Value) * 60 + 30 + " min" : N(m.Groups[1].Value) + " min 30 seconds");
        s = R(s, "\\b(" + Number + ")einhalb (stunden|minuten)\\b", m => m.Groups[2].Value.ToLowerInvariant()[0] == 's' ? N(m.Groups[1].Value) * 60 + 30 + " min" : N(m.Groups[1].Value) + " min 30 seconds");
        s = R(s, "\\b(\\d{1,2})[.,](\\d) ?(?:hours?|stunden?)\\b", m => N(m.Groups[1].Value) * 60 + N(m.Groups[2].Value) * 6 + " min");
        s = R(s, "\\b(?:half an hour|(?:a )?half hour|eine[rmn]? halben? stunde)\\b", "30 min");
        s = R(s, "\\b(?:an?|one|eine[rmn]?) (?=(?:hour|minute|stunde|second|sekunde)\\b)", "1 ");
        s = R(s, "\\b(" + Number + ")(?= (?:hours?|minutes?|seconds?|stunden?|minuten?|sekunden?)\\b)", m => N(m.Value).ToString());
        s = R(s, "(\\d+ ?(?:hours?|stunden?|minutes?|minuten?))(?:,? and |,? und |, )(?=\\d+ ?(?:min|sec|sek))", "$1 ");
        return Plain(s);
    }

    // ---------------------------------------------------------------- commands
    // Only these: nothing that deletes, sends, buys or closes something. Command: what it is, With: the rest (VoiceDo.cs does them)
    static Said C(string command, string with = "") { return new Said { Kind = "command", Command = command, With = with }; }
    static readonly string On = "(?:on|an|ein|einschalten|anschalten|aktivieren)", Off = "(?:off|aus|ausschalten|abschalten|deaktivieren)", Turn = "(?:(?:turn|switch|schalte?|mache?|stelle?)(?: the| das| die| den)? )?(?:(?:on|off) (?:the )?)?";

    // words for a page of Settings, both languages; the name of the page for mado open
    static readonly string[,] Pages = {
        { "themes", "themes?|themen|farben|colou?rs?|designs?" }, { "wallpaper", "wallpapers?|hintergrund(?:bild)?(?:er)?" }, { "bar", "bar|leiste" }, { "windows", "windows?|fenster" }, { "workspaces", "workspaces?|arbeitsbereiche?" },
        { "modes", "modes?|modus|modi" }, { "dock", "dock" }, { "terminal", "terminals?" }, { "ai", "ai|a\\.i\\.|ki|k[ed]|k\\.i\\.|artificial intelligence" }, { "sound", "sounds?|audio|ton|t\u00f6ne|lautst\u00e4rke|volume" },
        { "network", "network|netzwerk|internet|wi-?fi|wlan|w-lan" }, { "notifications", "notifications?|benachrichtigung(?:en)?|mitteilungen" }, { "calendar", "calendar|kalender" }, { "sync", "sync(?: devices)?|synchronisier(?:en|ung)|ger\u00e4te" },
        { "voice", "voice|speech|dictation|sprache|diktieren|diktat" }, { "keys", "keys|shortcuts?|keyboard|tastenk\u00fcrzel|tastatur" }, { "system", "system" }, { "software", "software|tools|programme|werkzeuge" }, { "updates", "updates?|aktualisierung(?:en)?" } };
    static readonly string[,] Popups = {
        { "ai", "(?:the )?(?:ai|ki|k[ed]|assistant|assistent(?:en)?)(?: widget)?" }, { "tasks", "(?:the |my |die |meine )?(?:tasks?|aufgaben?|to-?do(?: list|-liste)?)" }, { "calendar", "(?:the |my |den |meinen )?(?:calendar|kalender)" },
        { "timer", "(?:the |die |den )?(?:timers?|alarms?|wecker|stopwatch|stoppuhr)" }, { "contacts", "(?:the |my |die |meine )?(?:contacts|kontakte)" }, { "notifications", "(?:the |my |die |meine )?(?:notifications|benachrichtigungen)" },
        { "launcher", "(?:the |den )?(?:launcher|search|suche|starter)" } };

    // The name that is nearest to what was heard: the same letters, one that begins so, or at most one wrong letter in three. null: none is near
    public static string Nearest(string said, Dictionary<string, string> names)
    {
        Func<string, string> bare = t => new string(t.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
        string want = bare(said), best = null;
        if (want.Length < 2) return null;
        int least = int.MaxValue;
        foreach (var n in names)
            foreach (string t in new[] { bare(n.Value), bare(n.Key) })
            {
                if (t == want) return n.Key;
                int far = t.StartsWith(want, StringComparison.Ordinal) ? 1 : Steps(want, t);
                if (far <= (t.Length + 2) / 3 && far < least) { least = far; best = n.Key; }
            }
        return best;
    }
    static int Steps(string a, string b)
    {
        var d = Enumerable.Range(0, b.Length + 1).ToArray();
        for (int i = 1; i <= a.Length; i++)
            for (int j = 1, was = d[0]++; j <= b.Length; j++) { int now = d[j]; d[j] = Math.Min(Math.Min(d[j], d[j - 1]) + 1, was + (a[i - 1] == b[j - 1] ? 0 : 1)); was = now; }
        return d[b.Length];
    }

    public static Said Command(string said)
    {
        string s = Plain(End(said).ToLowerInvariant());
        s = R(s, "^(?:please |bitte )|(?: please| bitte)$", "");
        Match m;
        // night light, notifications, staying awake, microphones
        foreach (var sw in new[] { new[] { "night", "night ?light|nachtlicht|nacht-licht" }, new[] { "silent", "silent(?: mode)?|lautlos|do not disturb|don't disturb|stumm(?:modus)?|nicht st\u00f6ren|bitte nicht st\u00f6ren|ruhemodus" }, new[] { "awake", "stay awake|awake|wach(?: bleiben| halten)?|wachhalten" } })
        {
            if ((m = M(s, "^" + Turn + "(?:" + sw[1] + ")(?: (?<o>" + On + "|" + Off + "))?$")).Success)
                return C(sw[0], m.Groups["o"].Success ? Has(m.Groups["o"].Value, "^" + Off + "$") ? "off" : "on" : Has(s, "^(?:turn|switch) off") ? "off" : "on");
        }
        if (Has(s, "^(?:mute|turn off|switch off)(?: the)? (?:microphones?|mics?|mikrofone?)$|^(?:microphones?|mics?|mikrofone?) " + Off + "$|^(?:schalte?|mache?)(?: das| die| alle)? mikrofone? (?:aus|stumm)$")) return C("mic", "off");
        // sound
        if ((m = M(s, "^(?:(?:set|stelle?|mache?)(?: the| die)? )?(?:volume|sound|lautst\u00e4rke|ton)(?: to| at| auf)? (\\d{1,3}) ?(?:%|percent|prozent)?$")).Success && N(m.Groups[1].Value) <= 100) return C("volume", m.Groups[1].Value);
        if (Has(s, "^(?:(?:turn|mache?|stelle?)(?: the| die| den| das)? )?(?:volume|sound|music|musik|lautst\u00e4rke|ton|it|es)?(?: to)? ?(?:up|louder|lauter?|hoch|h\u00f6her)$|^(?:turn up|increase)(?: the)? (?:volume|sound|music)$")) return C("volume", "+10");
        if (Has(s, "^(?:(?:turn|mache?|stelle?)(?: the| die| den| das)? )?(?:volume|sound|music|musik|lautst\u00e4rke|ton|it|es)?(?: to)? ?(?:down|quieter|leiser?|runter|niedriger)$|^(?:turn down|lower)(?: the)? (?:volume|sound|music)$")) return C("volume", "-10");
        if (Has(s, "^(?:mute|stumm|ton aus|sound off|mute (?:the )?sound|schalte?(?: den)? ton (?:aus|stumm))$")) return C("mute", "on");
        if (Has(s, "^(?:unmute|ton an|sound on|schalte?(?: den)? ton (?:an|ein))$")) return C("mute", "off");
        // looks
        if (Has(s, "^(?:next|another|new|n\u00e4chste[sr]|andere[sr]|neue[sr])(?: wallpaper| background| hintergrundbild| hintergrund| bild)$|^(?:change|wechsle?)(?: the| das)? (?:wallpaper|background|hintergrundbild|hintergrund)$")) return C("wallpaper");
        const string theme = "(?:themes?|themen?|thema|team|zim|design|farben|colou?rs|modus|mode)";
        if (Has(s, "^(?:(?:use|switch to|change to|nimm|wechsle zu)(?: the| a| das| ein)? )?(?:dark|dunkles|dunkler|dunkle|dunkel)(?: " + theme + ")?$")) return C("theme", "dark");
        if (Has(s, "^(?:(?:use|switch to|change to|nimm|wechsle zu)(?: the| a| das| ein)? )?(?:light|bright|helles|heller|helle|hell)(?: " + theme + ")?$")) return C("theme", "light");
        if ((m = M(s, "^(?:(?:use|switch to|change to|change|set|nimm|wechsle zu|wechsle|stelle?)(?: the| das)? )?" + theme + "(?: to| auf| zu)? (?<n>[\\w -]{3,40})$")).Success || (m = M(s, "^(?:(?:use|switch to|nimm)(?: the| das)? )?(?<n>[\\w -]{3,40}) " + theme + "$")).Success) return C("theme", m.Groups["n"].Value);
        if (Has(s, "^(?:(?:next|other|n\u00e4chstes|anderes) layout|(?:change|switch|wechsle)(?: the| das)? layout|layout wechseln)$")) return C("layout");
        if (Has(s, "^(?:(?:take|make|mache?)(?: a| einen?)? )?(?:screenshot|screen shot|bildschirmfoto)(?: machen)?$")) return C("screenshot");
        if (Has(s, "^(?:lock|sperren?)(?: (?:the |my |den |meinen )?(?:pc|computer|screen|bildschirm|rechner))?$|^(?:pc|computer|bildschirm) sperren$")) return C("lock");
        if (Has(s, "^(?:stop|end|stoppe?|beende)(?: the| all| den| die| alle)? (?:timers?|alarms?|wecker)$|^(?:timer|wecker|alarm) (?:stop|stopp|aus|off|stoppen|beenden|ausschalten)$")) return C("quiet");
        // what opens
        const string open = "(?:open|show|\u00f6ffne|\u00f6ffnen|zeige?|go to|gehe? zu)(?: me| mir)? ";
        string left = R(s, "^" + open, ""), settings = null;
        bool asked = left != s;
        left = R(left, "^(?:the|die|das|den|my|meine) ", "");
        if (Has(left, "^(?:settings|einstellungen)$")) return C("settings");
        if ((m = M(left, "^(?:settings|einstellungen)(?: for| of| f\u00fcr| von| vom| zu| zum| zur)?(?: the| die| das| den| der)? (?<p>.+)$")).Success || (m = M(left, "^(?<p>.+?)[ -]?(?:settings|einstellungen)$")).Success) settings = m.Groups["p"].Value.Trim();
        if (settings != null) { for (int i = 0; i < Pages.GetLength(0); i++) if (Has(settings, "^(?:" + Pages[i, 1] + ")$")) return C("settings", Pages[i, 0]); return null; }
        if (asked) for (int i = 0; i < Popups.GetLength(0); i++) if (Has(left, "^(?:" + Popups[i, 1] + ")$")) return C("open", Popups[i, 0]);
        return null;
    }
}
