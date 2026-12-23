// Funky Launcher. Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Text;
using System.Text.RegularExpressions;

namespace FunkyLauncher.Tests;

/// <summary>
/// FL_SCRUB_SOURCES=&lt;the clean copy's root&gt;: takes our working marks (who decided, when) out of the comments of the
/// published sources. Only the text of a comment changes (after // in .cs, # in .ps1 and .py, inside &lt;!-- --&gt; in .xaml
/// and .csproj); code and strings are never touched. That the code is the same is proved by building the launcher before
/// and after: the two FunkyLauncher.dll must be equal byte for byte (tools\release-copy.ps1). DRAFT stays: it marks a text
/// that is not accepted yet and keeps stopping the release.
/// </summary>
internal static class SourceScrub
{
    private const string Who = @"(?:Funky|Main|Advisor|Legal|Copywriter|Design|Analyst|Accounting|Lawyer|Главн\w*|Советник\w*|Юридическ\w*|Копирайтер\w*|Дизайн\w*|Техник\w*)";
    // a day and a two-digit month ("17.12", "01.12"), never a version ("0.1.8", "1.5", "1.28.8")
    private const string Date = @"(?<![\d.])(?:0?[1-9]|[12]\d|3[01])\.(?:0[1-9]|1[0-2])(?![\d]|\.\d)";
    private const string ChatName = @"\bthe (?:GTA|GTA 5|Fallout 4|Starfield|Cyberpunk|Site|Bots|Support|News|Design|Ideas) chat\b";

    private static readonly (Regex Re, string To)[] Rules =
    {
        // "(Main 17.12)", "(Legal "Starfield", item 6; Funky "ок")", "(16.12)", "(the GTA chat 17.12)": the whole parenthesis
        (new(@"\s*\((?=[^()]*(?:\b" + Who + @"\b|" + Date + @"|" + ChatName + @"|\bчат))[^()]*\)"), ""),
        // "17.12 (Main): ", "Funky 16.12: ", "Main 17.12, ", "16.12: " at the start of a comment or after a sentence
        (new(@"(?<=^\s*|[.;:]\s|<summary>|<remarks>|"">)\s*(?:" + Who + @"\s*)?" + Date + @"(?:\s*\(\s*\))?\s*[:,]?\s*(?:" + Who + @"\s*[:,]\s*)?"), ""),
        // "Funky 16.12", "Main 17.12" anywhere else
        (new(@"\s*\b" + Who + @"\s*" + Date), ""),
        // "Main: ", "Legal, Copywriter: " left at the start
        (new(@"^\s*(?:" + Who + @"(?:\s*(?:,|and|\+)\s*" + Who + @")*\s*(?:chat\s*)?:\s*)"), ""),
        // a quote of Funky: "Funky «Да, делаем»", "Funky: «...»", "Funky "ок""
        (new(@"\s*\bFunky\s*:?\s*(?:«[^»]*»|""[^""]*"")"), ""),
        // "the GTA chat's", "the Site chat", "Main's", "the Copywriter's" (who did it) → neutral words
        (new(@"\bthe (?:GTA|GTA 5|Fallout 4|Starfield|Cyberpunk|Site|Bots|Support|News|Design) chat's\b"), "our"),
        (new(@"\bthe (?:GTA|GTA 5|Fallout 4|Starfield|Cyberpunk|Site|Bots|Support|News|Design) chat\b"), "we"),
        (new(@"\b(?:Main|Advisor|Legal|Copywriter|Design)'s\b"), "our"),
        (new(@"\b(by|from|to|for|with|of|after) (?:the )?(?:Main|Advisor|Legal|Copywriter|Design|Analyst)\b(?!'s)"), "$1 us"),
        (new(@"\bFunky (said|asked|decided|wrote|approved|accepted|chose|answered|liked|wants|wanted)\b"), "we $1"),
        (new(@"(?<![.\w])(?:the )?(?:Main|Advisor|Legal|Copywriter|Analyst)\b(?!'s| File| pack| list| menu| window| button| page| thread| mod)"), "we"),
        // what a cut left behind: "(: never", "mandatory,)", "()"
        (new(@"\(\s*[:,;]\s*"), "("),
        (new(@"\s*[,;:]\s*\)"), ")"),
        (new(@"\s*\(\s*\)"), ""),
        (new(@"(?<=\S)\s{2,}"), " "),
    };

    internal static string Comment(string text)
    {
        var t = text;
        for (var pass = 0; pass < 3; pass++)
            foreach (var (re, to) in Rules) t = re.Replace(t, to);
        t = Regex.Replace(t, @"^\s*[:,;]\s*", " ");
        return t.TrimEnd();
    }

    /// <summary>Where the // comment of a C# line starts (outside strings and chars), or -1.</summary>
    internal static int CommentStart(string line)
    {
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (c == '/' && i + 1 < line.Length && line[i + 1] == '/') return i;
            if (c == '\'') { i++; if (i < line.Length && line[i] == '\\') i++; while (i < line.Length && line[i] != '\'') i++; continue; }
            if (c == '"')
            {
                var verbatim = i > 0 && (line[i - 1] == '@' || (line[i - 1] == '$' && i > 1 && line[i - 2] == '@'));
                i++;
                while (i < line.Length)
                {
                    if (verbatim) { if (line[i] == '"') { if (i + 1 < line.Length && line[i + 1] == '"') { i += 2; continue; } break; } }
                    else { if (line[i] == '\\') { i += 2; continue; } if (line[i] == '"') break; }
                    i++;
                }
            }
        }
        return -1;
    }

    internal static string Line(string line, string ext)
    {
        if (ext == ".cs")
        {
            var at = CommentStart(line);
            if (at < 0) return line;
            var mark = line[at..].StartsWith("///") ? "///" : "//";
            var body = line[(at + mark.Length)..];
            var clean = Comment(body);
            if (body.Contains("DRAFT") && !clean.Contains("DRAFT")) return line; // not accepted yet: DRAFT stays and stops the release
            if (clean == body.TrimEnd()) return line;
            if (clean.Trim().Length == 0) return at == 0 || line[..at].Trim().Length == 0 ? (mark == "///" ? line[..at] + "///" : "") : line[..at].TrimEnd();
            var lead = body.Length - body.TrimStart().Length;
            return line[..at] + mark + (lead > 0 ? body[..lead] : " ") + clean.TrimStart();
        }
        if (ext is ".ps1" or ".py" or ".yml")
        {
            var m = Regex.Match(line, @"^(\s*#)(.*)$");
            if (!m.Success) return line;
            var clean = Comment(m.Groups[2].Value);
            return clean.Trim().Length == 0 ? (m.Groups[2].Value.Trim().Length == 0 ? line : "") : m.Groups[1].Value + " " + clean.TrimStart();
        }
        if (ext is ".xaml" or ".csproj" or ".props")
            return Regex.Replace(line, @"<!--(.*?)-->", m => { var c = Comment(m.Groups[1].Value); return c.Trim().Length == 0 ? "" : "<!-- " + c.Trim() + " -->"; });
        return line;
    }

    /// <summary>A line inside a comment of several lines (XAML, csproj): the part before "-->" or the whole line.</summary>
    private static string InBlock(string line, out bool ends)
    {
        var end = line.IndexOf("-->", StringComparison.Ordinal);
        ends = end >= 0;
        var body = ends ? line[..end] : line;
        var lead = body.Length - body.TrimStart().Length;
        var clean = Comment(body);
        return (clean.Trim().Length == 0 && !ends ? "" : body[..lead] + clean.TrimStart()) + (ends ? (clean.Trim().Length == 0 ? "-->" : " " + line[end..]).TrimStart() : "");
    }

    /// <summary>Scrubs every source file under root; returns how many lines changed.</summary>
    internal static int Run(string root)
    {
        var changed = 0;
        foreach (var f in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(root, f);
            if (rel.Split(Path.DirectorySeparatorChar).Any(p => p is "bin" or "obj" or ".git")) continue;
            var ext = Path.GetExtension(f).ToLowerInvariant();
            if (ext is not (".cs" or ".ps1" or ".py" or ".yml" or ".xaml" or ".csproj" or ".props")) continue;
            if (rel.EndsWith("SourceScrub.cs") || rel.EndsWith("ReleaseCheck.cs")) continue; // the rules themselves
            var bytes = File.ReadAllBytes(f);
            var bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
            var text = new UTF8Encoding(false).GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0));
            var nl = text.Contains("\r\n") ? "\r\n" : "\n";
            var lines = text.Split(nl);
            var outLines = new List<string>(lines.Length);
            var n = 0;
            var inBlock = false;
            foreach (var l in lines)
            {
                string c;
                if (inBlock) { c = InBlock(l, out var ends); inBlock = !ends; }
                else
                {
                    c = Line(l, ext);
                    // a comment of several lines opens here: "<!--" with no "-->" after it
                    if (ext is ".xaml" or ".csproj" or ".props" && l.LastIndexOf("<!--", StringComparison.Ordinal) is var o and >= 0 && l.IndexOf("-->", o, StringComparison.Ordinal) < 0)
                    {
                        inBlock = true;
                        c = l[..(o + 4)] + " " + Comment(l[(o + 4)..]).TrimStart();
                    }
                }
                if (c == l) { outLines.Add(l); continue; }
                n++;
                // a line that was only our mark goes; a comment line left empty inside a block of comments goes too
                if (c.Length == 0 && l.Trim().Length > 0) continue;
                outLines.Add(c);
            }
            if (n == 0) continue;
            changed += n;
            var result = string.Join(nl, outLines);
            File.WriteAllBytes(f, (bom ? new byte[] { 0xEF, 0xBB, 0xBF } : Array.Empty<byte>()).Concat(new UTF8Encoding(false).GetBytes(result)).ToArray());
        }
        Console.WriteLine($"scrubbed {changed} comment lines in {root}");
        return changed;
    }
}
