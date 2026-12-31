// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Text.RegularExpressions;

namespace FunkyLauncher.Tests;

/// <summary>
/// The release check: FL_RELEASE_CHECK=&lt;the clean copy of the tree&gt; looks at every text file that goes out (addons with the
/// archive, sources and their comments, tests, the shots' code, catalog, README) and stops the release on any of: our working
/// notes about decisions (a name with a date or a quote), the names and ids of our chats, paths on our PCs, what is not out yet.
/// The name in the product and in the authorship stays. A line reviewed and allowed goes into tools/release-allow.txt (one exact
/// piece of text per line).
/// </summary>
internal static class ReleaseCheck
{
    internal static readonly (string Rule, Regex Re)[] Rules =
    {
        ("a decision or a quote with a date", new(@"\bFunky\b[^\n]{0,3}?\b\d{1,2}\.\d{1,2}\b(?!\.\d)|(?-i:\(Funky\b)(?![ _-]?(Launcher|Play|Patcher|Nights|Скрин|Screen))|\bFunky:? «|(решени\w*|слов\w*|ответ\w*|тест\w*|согласи\w*) Funky\b|\bFunky (said|asked|decided|wrote|test|answered|chose|accepted|approved)\b|\bFunky's (word|yes|answer|decision|test)\b", RegexOptions.IgnoreCase)),
        ("our chats", new(@"Главн(ый|ого|ому|ым) (чат|FunkyPlay)|Главн\w* (сказал|просил|решил|велел|согласовал|\d{1,2}\.\d{1,2})|\(Главн|Советник|Юридическ|Копирайтер|\bТехник\w* (лаунчер|Starfield|GTA|Cyberpunk|Fallout|\d{1,2}\.\d{1,2})|\(Техник|\bчат(а|у|ом)? (игры|Starfield|Cyberpunk|GTA|Fallout|Дизайн|Новост|Бот|Сайт|Поддерж)|(?<![.\w""])(Main|Advisor|Legal|Copywriter|Design|Analyst|Accounting)(, (?=[A-Z])| \d{1,2}\.\d{1,2}(?!\.\d)| chat|:)|\((Main|Advisor|Legal|Copywriter|Design|Analyst)(\)|,| \d| chat|:)")),
        ("chat ids", new(@"\blocal_[0-9a-f]{8}-[0-9a-f]{4}")),
        // the default folders of our modlists and the game's usual one are the product's own (README, catalog)
        ("paths on our PCs", new(@"[A-Za-z]:(?>\\{1,2})(Users|Tools|Dev)\b|[Cc]:(?>\\{1,2})Games(?>\\{1,2})(?!(NeonNights(251)?|RunnerNights|FunkyPlay-[A-Za-z0-9]+|Grand Theft Auto V Enhanced)\b)", RegexOptions.IgnoreCase)),
        ("not out yet", new(@"\bDRAFT\b|(?i:\bFunky ?Pro\b|\bPro[- ](верси|version|edition)|boosty\.to/funky|(?<![Бб]ес)платн)")),
    };

    /// <summary>What must never reach a player in the scrubbed lists (test 131b): a path on our PCs, our chats, Funky's own
    /// words or profile. The brand (FunkyPlay, Funky Launcher, "-funkyfix") is fine, and so is the name of the card «Сборка Funky» / Funky's modlist.</summary>
    internal static readonly Regex PrivateInLists = new(
        @"[A-Za-z]:\\|\bLichnaya\b|решени[еяю] главного|\bГлавн(ый|ому) чат|Техник|Советник|Юридическ|Копирайтер|\bчат(а|у|ом|ы|ов)?\b|(?<!«Сборк(а|и|е|у|ой) )(?-i:\bFunky\b)(?!'s modlist\b)(?![ _-]?(Play|Launcher|Patcher|Call Car))",
        RegexOptions.IgnoreCase);

    private static readonly HashSet<string> Binary = new(StringComparer.OrdinalIgnoreCase)
        { ".png", ".jpg", ".jpeg", ".ico", ".gif", ".webp", ".zip", ".7z", ".exe", ".dll", ".pdb", ".ttf", ".otf", ".wav", ".mp3", ".ogg", ".esm", ".esp", ".esl", ".ba2", ".bsa", ".bin", ".dds", ".nif" };

    /// <summary>Hits in a tree: file, line number, rule, the line. Folders bin, obj, .git are not part of a release.</summary>
    internal static List<(string File, int Line, string Rule, string Text)> Scan(string root, IReadOnlyCollection<string> allow)
    {
        var hits = new List<(string, int, string, string)>();
        foreach (var f in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(root, f);
            if (rel.EndsWith("ReleaseCheck.cs", StringComparison.OrdinalIgnoreCase) || rel.EndsWith("SourceScrub.cs", StringComparison.OrdinalIgnoreCase) || rel.EndsWith("release-allow.txt", StringComparison.OrdinalIgnoreCase)) continue; // the rules themselves
            // the frozen root (launchers 0.1.24.2 and older read it): byte for byte as the open branch, checked by tools\release-copy.ps1
            if (rel is "catalog.json" or "catalog2.json" || rel.StartsWith("addons" + Path.DirectorySeparatorChar)) continue;
            if (rel.Split(Path.DirectorySeparatorChar).Any(p => p is "bin" or "obj" or ".git" or ".vs") || Binary.Contains(Path.GetExtension(f))) continue;
            string[] lines;
            byte[] bytes;
            try { bytes = File.ReadAllBytes(f); } catch { continue; }
            // a whole file reviewed and allowed: "file:<path> sha256:<hash>", that path with exactly those bytes (a changed file is
            // looked at again)
            if (allow.Count(a => a.StartsWith("file:", StringComparison.Ordinal)) > 0
                && allow.Contains("file:" + rel.Replace('\\', '/') + " sha256:" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant()))
                continue;
            // a binary file (a patch, a compiled plugin): only its readable strings, and only paths and chat ids are looked for
            var binary = Array.IndexOf(bytes, (byte)0, 0, Math.Min(bytes.Length, 8192)) >= 0;
            lines = binary
                ? Regex.Matches(System.Text.Encoding.Latin1.GetString(bytes), @"[\x20-\x7E]{6,}").Select(m => m.Value).ToArray()
                : System.Text.Encoding.UTF8.GetString(bytes).Split('\n');
            for (var i = 0; i < lines.Length; i++)
            {
                // 18.12: an allowed piece lets only itself through, not the rest of its line (a DRAFT beside it still stops)
                var rest = allow.Where(a => !a.StartsWith("file:", StringComparison.Ordinal)).Aggregate(lines[i], (acc, a) => acc.Replace(a, " ", StringComparison.Ordinal));
                foreach (var (rule, re) in binary ? Rules.Where(r => r.Rule is "paths on our PCs" or "chat ids") : Rules)
                    if (re.Match(rest) is { Success: true } m)
                    {
                        var t = lines[i].Trim();
                        hits.Add((rel, i + 1, rule, "[" + m.Value.Trim() + "] " + (t.Length > 180 ? t[..180] + "…" : t)));
                    }
            }
        }
        return hits;
    }

    /// <summary>18.12 (Legal): our translations as deltas (.fprd) are given out from a repository of their own, so that an author's
    /// "take it down" can be done; here, in the open history, they would stay for ever. Found by their content, whatever the name, also
    /// inside a zip. For a release also: every list of them names an https store, or the players would silently get English.</summary>
    internal static List<string> Deltas(string root, bool release)
    {
        var bad = new List<string>();
        foreach (var f in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(root, f);
            if (rel.Split(Path.DirectorySeparatorChar).Any(p => p is "bin" or "obj" or ".git" or ".vs")) continue;
            using var s = File.OpenRead(f);
            var h = new byte[4];
            if (s.ReadAtLeast(h, 4, false) < 4) continue;
            var mark = System.Text.Encoding.Latin1.GetString(h);
            if (mark is "FPRD" or "FPSD") bad.Add(rel + ": a translation delta");
            else if (mark == "PK\u0003\u0004")
                try
                {
                    s.Position = 0;
                    using var z = new System.IO.Compression.ZipArchive(s);
                    if (z.Entries.Any(e => e.Name.EndsWith(".fprd", StringComparison.OrdinalIgnoreCase) || e.Name.EndsWith(".fpsd", StringComparison.OrdinalIgnoreCase))) bad.Add(rel + ": translation deltas in an archive");
                }
                catch (InvalidDataException) { }
        }
        var addons = Path.Combine(root, "data", "addons");
        if (release && Directory.Exists(addons))
            foreach (var f in Directory.EnumerateFiles(addons, "*-ru-deltas.json"))
                if (System.Text.Json.JsonSerializer.Deserialize<FunkyLauncher.Core.TranslationDeltas>(File.ReadAllText(f)) is { } d && d.Files.Any(x => !x.Transfer) && !d.Store.StartsWith("https://"))
                    bad.Add(Path.GetRelativePath(root, f) + ": no https store, the players would get these mods in English");
        return bad;
    }

    /// <summary>FL_RELEASE_CHECK=&lt;dir&gt;: 0 = clean, 1 = the release stops (the report says where).</summary>
    internal static int Run(string root)
    {
        var allowFile = Path.Combine(root, "tools", "release-allow.txt");
        var allow = File.Exists(allowFile) ? File.ReadAllLines(allowFile).Where(l => l.Length > 0 && !l.StartsWith('#')).ToList() : new List<string>();
        var hits = Scan(root, allow);
        hits.AddRange(Deltas(root, true).Select(t => (t.Split(':')[0], 0, "translation deltas", t)));
        foreach (var g in hits.GroupBy(h => h.Rule))
        {
            Console.WriteLine($"== {g.Key}: {g.Count()}");
            foreach (var h in g.Take(400)) Console.WriteLine($"{h.File}:{h.Line}: {h.Text}");
        }
        Console.WriteLine(hits.Count == 0 ? "RELEASE CHECK: clean" : $"RELEASE CHECK: STOP, {hits.Count} lines in {hits.Select(h => h.File).Distinct().Count()} files");
        return hits.Count == 0 ? 0 : 1;
    }
}
