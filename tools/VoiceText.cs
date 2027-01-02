// VoiceText: what becomes of a text before it is typed (Voice.cs), as chosen in Settings > Voice: names as they are written, no "uh", and signs that
// were said ("comma", "new line"). Nothing here does anything. Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

public static class VoiceText
{
    const RegexOptions Any = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    // for everything that was said, also for a task or a question
    public static string Clean(string text, Dictionary<string, object> s)
    {
        text = Names(text, VoiceSettings.Names(s));
        return VoiceSettings.Fillers(s) ? Fillers(text) : text;
    }

    // ---- names. Whole words only, with any sign or none between them: the recognition writes "Mado, Makase", too
    public static string Names(string text, List<VoiceSettings.Name> names)
    {
        foreach (var n in names)
            foreach (string heard in n.Heard.Split(',').Concat(new[] { n.Write }).Select(h => h.Trim()).Where(h => h.Any(char.IsLetterOrDigit)).OrderByDescending(h => h.Length))
            {
                string p = string.Join(@"[\s,.\-]{1,3}", Regex.Split(heard, @"[\s\-]+").Where(w => w != "").Select(Regex.Escape));
                text = Regex.Replace(text, @"(?<![\w])" + p + @"(?![\w])", m => n.Write, Any);
            }
        return text;
    }

    // ---- "uh". In German "um" and "er" are words, so those only where the recognition set them apart
    // Words that stand twice only when somebody looks for the next one. Not "die die", "that that", "sehr sehr": those can be meant
    const string Twice = "ich|du|wir|und|oder|aber|dass|ob|wenn|weil|ein|eine|einen|zu|zum|zur|im|mit|von|vom|f\u00fcr|auf|ist|es|i|we|you|and|or|but|if|because|a|an|the|to|of|with|for|from|at|is|it|my";
    public static string Fillers(string text)
    {
        string was = text;
        text = Regex.Replace(text, @"(?<![\w-])(?:\u00e4h+m*|\u00f6h+m*|eh+m+|uh+m*|erm+|hm+|mhm)(?![\w-])[,.\u2026]*\s*", "", Any);
        text = Regex.Replace(text, @"(?<=\A|[.,!?]\s*)(?:um|er)[,\u2026]\s*", "", Any);
        text = Regex.Replace(text, @"(?<![\w-])(" + Twice + @")(?:,?\s+\1)+(?![\w-])", "$1", Any);
        if (text == was) return text;
        text = Regex.Replace(Regex.Replace(text, @"\s+([,.!?;:])", "$1"), @",(?=[,.!?;:])", "");
        text = Regex.Replace(text, @"\A[\s,.;:]+", "");
        // the sentence began with it
        text = Regex.Replace(text, @"(\A|[.!?]\s+)(\p{Ll})", m => m.Groups[1].Value + (m.Index == 0 && !char.IsUpper(was.TrimStart()[0]) ? m.Groups[2].Value : m.Groups[2].Value.ToUpperInvariant()));
        return Regex.Replace(text, " {2,}", " ").Trim();
    }

    // ---- signs that were said
    sealed class Sign { public string Say, Write; public bool Ends, Open, Tight; }            // Ends: a sentence begins behind it; Open: no space behind it; Tight: none on both sides
    static readonly Sign[] All = {
        new Sign { Say = "neuer absatz|neue absatz|new paragraph", Write = "\n\n", Ends = true }, new Sign { Say = "neue zeile|neuer zeile|zeilenumbruch|new line|newline|line break", Write = "\n", Ends = true },
        new Sign { Say = "fragezeichen|question mark", Write = "?", Ends = true }, new Sign { Say = "ausrufezeichen|ausrufungszeichen|exclamation mark|exclamation point", Write = "!", Ends = true },
        new Sign { Say = "doppelpunkt|colon", Write = ":" }, new Sign { Say = "semikolon|strichpunkt|semicolon", Write = ";" }, new Sign { Say = "komma|comma", Write = "," },
        new Sign { Say = "punkt|full stop|period", Write = ".", Ends = true }, new Sign { Say = "gedankenstrich|dash", Write = " \u2013" }, new Sign { Say = "bindestrich|hyphen", Write = "-", Tight = true }, new Sign { Say = "schr\u00e4gstrich|slash", Write = "/", Tight = true },
        new Sign { Say = "klammer auf|open bracket|open parenthesis", Write = " (", Open = true }, new Sign { Say = "klammer zu|close bracket|close parenthesis", Write = ")" },
        new Sign { Say = "anf\u00fchrungszeichen auf|open quotes?|open quotation marks?", Write = " \"", Open = true }, new Sign { Say = "anf\u00fchrungszeichen zu|close quotes?|close quotation marks?", Write = "\"" } };
    // "a comma", "the period of", "an diesem Punkt": then the word itself is meant
    const string Word = @"(?<!\b(?:der|den|dem|des|die|das|ein|eine|einen|einem|einer|kein|keine|keinen|dieser|diesen|diesem|diese|jeder|jeden|jedem|mein|dein|sein|ihr|unser|erste[rn]?|zweite[rn]?|letzte[rn]?|n\u00e4chste[rn]?|wichtige[rn]?|gute[rn]?|am|zum|beim|vom|im|pro|a|an|the|this|that|my|your|no|each|every|one|first|last|next|which|good|of|per|in) )";
    // a small word that the recognition wrote large because it took the pause for the end of a sentence
    const string Small = "ich|du|er|wir|ihr|es|man|und|oder|aber|denn|dass|ob|wenn|weil|wie|was|wer|wo|wann|warum|der|die|das|dem|den|ein|eine|einen|nicht|auch|noch|so|dann|da|als|f\u00fcr|mit|von|in|auf|zu|the|a|an|and|or|but|if|because|that|which|who|how|what|when|where|why|we|you|he|she|they|it|not|so|then|to|for|with|in|on|of|this|there|my|your";

    public static string Signs(string text)
    {
        foreach (var s in All)
        {
            var sign = s;
            string more = s.Write == "." ? @"(?=\s*(?:\z|[,.!?;:]|\n|\p{Lu}))" : "";               // "period" and "Punkt" are words like any other in the middle of a sentence
            text = Regex.Replace(text, @"(?<before>[ \t]*[,.;:!?]*)[ \t]*(?:(?<=\s|\A|[,.;:!?]))" + Word + @"(?-i:(?i:" + s.Say + @"))(?!\w|-\w)" + more + @"(?<after>[,.;:!?]*)[ \t]*(?<next>\w*)", m =>
            {
                string before = m.Groups["before"].Value.Trim(), after = m.Groups["after"].Value, next = m.Groups["next"].Value;
                bool start = m.Index == 0, last = m.Index + m.Length == text.Length && next == "";
                // the end of the sentence before "new line", or before a bracket, was meant; a comma was only the pause
                string keep = sign.Write[0] == '\n' || sign.Open ? (before == "," ? "" : before) : "";
                bool cut = (before + after).IndexOfAny(new[] { '.', '!', '?' }) >= 0;
                if (next != "")
                    if (sign.Ends) next = char.ToUpperInvariant(next[0]) + next.Substring(1);
                    else if (cut && Regex.IsMatch(next, @"\A(?:" + Small + @")\z", Any) && next != "I") next = next.ToLowerInvariant();
                string write = sign.Write;
                if (start) write = write.TrimStart(' ');
                string gap = last || sign.Open || sign.Tight || sign.Write[0] == '\n' ? "" : next == "" ? "" : " ";
                // "...) was heard": the sentence went on, or the end of it was behind the sign
                string end = next == "" && !sign.Ends && after.IndexOfAny(new[] { '.', '!', '?' }) >= 0 && (sign.Write == ")" || sign.Write == "\"") ? after.Substring(after.IndexOfAny(new[] { '.', '!', '?' }), 1) : "";
                return keep + write + end + gap + next;
            }, Any);
        }
        text = Regex.Replace(text, @"[ \t]*\n[ \t]*", "\n");
        return Regex.Replace(text, @"([,;:])(?=[.!?])", "").TrimEnd(' ');
    }
}
