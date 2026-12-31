// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
// our translations as deltas to the authors' files. The checks against real files read the
// author's plugins of the author's PC only (C:\Games\FunkyPlay-Starfield\mods, read, never written) and are skipped elsewhere.
using System.Diagnostics;
using System.Text.Json;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Tests;

public static class DeltaTests
{
    private const string Mods = @"C:\Games\FunkyPlay-Starfield\mods";
    // the trial deltas made from a real install (FL_SF_DELTAS=<their folder>); the check is skipped without them
    private static readonly string Deltas = Environment.GetEnvironmentVariable("FL_SF_DELTAS") ?? "";

    /// <summary>171: the list of our translations was lost when the
    /// modlist changed its id, and the launcher said nothing. Each modlist that has them must keep the list, whole.</summary>
    private static void DataHere()
    {
        var addons = Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons");
        // the three mods with another translator's Russian keep his, ours are not made
        {
            var sfd = File.ReadAllText(Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons", "starfield-ru-deltas.json"));
            T.True("199z Starfield: no delta of ours for Ammo Framework, Bedlam, Immersive Landing Ramps",
                !sfd.Contains("\"AmmoFramework.esm\"") && !sfd.Contains("\"Bedlam.esm\"") && !sfd.Contains("\"SP2_ImmersiveLandingRamps.esm\""));
            var sfr = File.ReadAllText(Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons", "starfield-ru.json"));
            T.True("199z2 ...their translators' Russian stays in the build", sfr.Contains("\"Ammo Framework - RU\"") && sfr.Contains("\"Bedlam - Dungeon Randomizer Russian\"") && sfr.Contains("\"Immersive Landing Ramps - Russian Translation\""));
        }
        foreach (var (id, least) in new[] { ("starfield", 29), ("fallout4", 7), ("neon-nights-251", 5) })
        {
            var file = Path.Combine(addons, id + "-ru-deltas.json");
            var td = File.Exists(file) ? JsonSerializer.Deserialize<TranslationDeltas>(File.ReadAllText(file)) : null;
            T.True($"171 {id}: the list of our translations is in the data, under its own id", td != null && td.ModlistId == id && td.Folder.Length > 0 && td.Files.Count >= least, $"{td?.Files.Count}");
            if (td == null) continue;
            var main = new HashSet<string>(new[] { "main", "adult", "high", "ru" }.Select(k => Path.Combine(addons, $"{id}-{k}.json")).Where(File.Exists)
                .SelectMany(f => JsonSerializer.Deserialize<AddonFile>(File.ReadAllText(f))!.Mods).Select(x => x.ModFolder), StringComparer.OrdinalIgnoreCase);
            T.Is($"171a {id}: each translation's mod is in the modlist", string.Join(", ", td.Files.Where(f => !main.Contains(f.ModFolder)).Select(f => f.ModFolder).Distinct().Take(5)), "");
            T.True($"171b {id}: the store is not in this repository and no folder of our PC", td.Store.Length == 0 || td.Store.StartsWith("https://"), td.Store);
            // the deltas themselves are outside the repository: looked at where they are kept on the PC that makes a release
            var need = td.Files.Where(f => !f.Transfer).ToList();
            if (need.Count == 0) continue;
            if (Environment.GetEnvironmentVariable(id == "neon-nights-251" ? "FL_BOUNTY_DELTAS" : "FUNKYLAUNCHER_RU_DELTAS") is not { Length: > 0 } kept) { Console.WriteLine($"  171c {id}: FUNKYLAUNCHER_RU_DELTAS is not set, the {need.Count} deltas are not looked at"); continue; }
            var open = TranslationDeltaService.OpenStoreAsync(new System.Net.Http.HttpClient(), id, kept, CancellationToken.None).GetAwaiter().GetResult();
            var bad = need.Where(f => open == null || open(f.Delta).GetAwaiter().GetResult() is not { } b || !RecordDelta.Sha256(b).Equals(f.DeltaSha256, StringComparison.OrdinalIgnoreCase)).Select(f => f.Delta).ToList();
            T.Is($"171c {id}: every delta is in the store and whole", string.Join(", ", bad.Take(5)), "");
        }
        T.Is("171d no delta in this repository", string.Join(", ", ReleaseCheck.Deltas(BuildChoiceTests.RepoRoot(), false)), "");
        // ...and the release check finds them, plain, renamed or in an archive, and a list that has no address for the players
        var tree = Path.Combine(Path.GetTempPath(), "fl-deltas-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            Directory.CreateDirectory(Path.Combine(tree, "data", "addons"));
            T.Is("171f a clean tree passes", string.Join(", ", ReleaseCheck.Deltas(tree, true)), "");
            File.WriteAllBytes(Path.Combine(tree, "a.bin"), "FPRD\u0001x"u8.ToArray());
            using (var z = System.IO.Compression.ZipFile.Open(Path.Combine(tree, "b.zip"), System.IO.Compression.ZipArchiveMode.Create)) z.CreateEntry("x.fprd");
            File.WriteAllText(Path.Combine(tree, "data", "addons", "x-ru-deltas.json"), JsonSerializer.Serialize(new TranslationDeltas { ModlistId = "x", Folder = "f", Files = new() { new TranslationDelta { Delta = "x.fprd" } } }));
            T.Is("171g a delta renamed, in a zip, and a list without a store stop the release", ReleaseCheck.Deltas(tree, true).Count, 3);
        }
        finally { FunkyLauncher.Tests.Held.DeleteDir(tree, true); }
        // 171e: the helper built here knows every kind of text in the dictionaries (the one of 0.1.30 did not)
        var exe = Path.Combine(BuildChoiceTests.RepoRoot(), "src", "FunkyPatcher", "bin", "Release", "net10.0", "FunkyPatcher.exe");
        T.True("171e FunkyPatcher is built with the tests", File.Exists(exe));
        var code = File.ReadAllText(Path.Combine(BuildChoiceTests.RepoRoot(), "src", "FunkyPatcher", "ByteCopy.cs"));
        var known = System.Text.RegularExpressions.Regex.Matches(code[code.IndexOf("bool IsKnownField", StringComparison.Ordinal)..code.IndexOf("bool IsLongText", StringComparison.Ordinal)], "\"([A-Z0-9-]{4,9})\"").Select(x => x.Groups[1].Value).ToHashSet();
        var unknown = Directory.GetFiles(Path.Combine(addons, "files"), "*names*.tsv", SearchOption.AllDirectories)
            .SelectMany(f => { var rows = File.ReadAllLines(f); var col = Array.FindIndex(rows[0].Split('\t'), c => c.Equals("field", StringComparison.OrdinalIgnoreCase)); return col < 0 ? [] : rows.Skip(1).Select(r => r.Split('\t')).Where(r => r.Length > col && r[col].Length > 0).Select(r => r[col].Split('#')[0].Trim().ToUpperInvariant()); })
            .Distinct().Where(f => !known.Contains(f)).ToList();
        T.Is("171e ...and knows every kind of text in the dictionaries", string.Join(", ", unknown), "");
    }

    public static void Run(string data)
    {
        // 105: a test run writes nothing outside its test folder; tried on a path in Funky's real Starfield folder
        {
            var real = @"C:\Games\FunkyPlay-Starfield\__test-must-not-write.txt";
            var refused = false;
            try { SafeFile.WriteAllText(real, "x"); } catch (UnauthorizedAccessException) { refused = true; }
            T.True("105 a test run can't write into a real game or modlist folder (refused, no file there)", refused && !File.Exists(real));
            var inside = Path.Combine(data, "sandbox-ok.txt"); SafeFile.WriteAllText(inside, "x");
            T.True("105b ...and writes inside its own test folder as before", File.Exists(inside));
            // the same for deleting, moving, renaming and folders (names that don't exist there: even a slip removes nothing)
            var tries = new (string What, Action Do)[]
            {
                ("delete", () => SafeFile.Delete(@"C:\Games\FunkyPlay-Starfield\__no-such-file.txt")),
                ("delete folder", () => SafeFile.DeleteDir(@"C:\Games\FunkyPlay-Starfield\__no-such-folder", true)),
                ("move in", () => SafeFile.Move(inside, @"C:\Games\FunkyPlay-Starfield\__no-such-file.txt")),
                ("rename folder", () => SafeFile.MoveDir(@"C:\Games\FunkyPlay-Starfield\__no-such-folder", @"C:\Games\FunkyPlay-Starfield\__no-such-folder2")),
                ("make folder", () => SafeFile.CreateDir(@"C:\Games\FunkyPlay-Starfield\__no-such-folder")),
                ("append", () => SafeFile.AppendAllText(@"C:\Games\FunkyPlay-Starfield\__no-such-file.txt", "x")),
            };
            var passed = tries.Where(t => { try { t.Do(); return true; } catch (UnauthorizedAccessException) { return false; } }).Select(t => t.What).ToList();
            T.Is("105c delete, move, rename, folder and append outside the test folder: refused too", string.Join(", ", passed), "");
            T.True("105d ...and the file it tried to move stays in the test folder", File.Exists(inside));
        }
        // 103: zlib as zlib 1.3.1 makes it (Python, xEdit), not as SharpCompress's zlib 1.1.4 port, which ends a block
        // early where it guesses that pays; data that makes it guess so: 4 random bytes, then 100 bytes from 1000 back
        {
            long x = 12345; var o = new List<byte>();
            while (o.Count < 300000)
            {
                for (var j = 0; j < 4; j++) { x = (x * 1103515245 + 12345) & 0x7fffffff; o.Add((byte)((x >> 16) & 255)); }
                if (o.Count >= 1000) { var st = o.Count - 1000; for (var j = 0; j < 100; j++) o.Add(o[st + j]); }
                else for (var j = 0; j < 100; j++) { x = (x * 1103515245 + 12345) & 0x7fffffff; o.Add((byte)((x >> 16) & 255)); }
            }
            T.Is("103 recompressed records: the same bytes as zlib 1.3.1 at level 6 (Python's zlib.compress gives d91bba48…)",
                RecordDelta.Sha256(RecordDelta.Zlib(o.Take(300000).ToArray(), 6)), "d91bba4855472a2f6c46ba879f22da468893b83c0b0b1a727aeb3b1b75751bff");
        }
        DataHere();
        RuPlus(data); EnglishFallback(data); Menus(data);
        RuPlusReal();
        Fo4Transfer(data);
        Fo4TransferReal();
        Scripts(data);
        EveryTranslationHasItsMod("fallout4"); EveryTranslationHasItsMod("starfield"); EveryTranslationHasItsMod("neon-nights-251");
        BountyReal(data).GetAwaiter().GetResult();
        var manifest = Path.Combine(Deltas, "starfield-funky-ru-deltas.json");
        if (!File.Exists(manifest) || !Directory.Exists(Mods)) { Console.WriteLine("delta tests: no author's files here, skipped"); return; }
        var td = JsonSerializer.Deserialize<TranslationDeltas>(File.ReadAllText(manifest))!;

        // 60: every delta on the author's own file gives Funky's file byte for byte (FL_DELTA_ALL=1, reads 1.5 GB)
        if (Environment.GetEnvironmentVariable("FL_DELTA_ALL") == "1")
        {
            var orig7509All = @"C:\Games\FunkyPlay-Starfield\_snapshots\install-1612\texts3-replaced\Starfield Extended - Mod Armor Distribution\Starfield Extended - Mod Armor Distribution.esm";
            int ok = 0, fixedSha = 0; var slow = (Name: "", Secs: 0.0); long peak = 0;
            foreach (var f in td.Files)
            {
                var sw = Stopwatch.StartNew();
                // the author's file as the player gets it: Funky's mods folder holds it, except the two 7509 files (Russian there)
                var basis = File.Exists(Path.Combine(Mods, f.ModFolder, f.Plugin)) ? File.ReadAllBytes(Path.Combine(Mods, f.ModFolder, f.Plugin)) : [];
                // evening: Funky keeps a mod's new version next to the old one, in "<folder>"
                if (RecordDelta.Sha256(basis) != f.Source)
                    foreach (var d in Directory.EnumerateDirectories(Mods, f.ModFolder + " (*"))
                        if (File.Exists(Path.Combine(d, f.Plugin)) && File.ReadAllBytes(Path.Combine(d, f.Plugin)) is var nb && RecordDelta.Sha256(nb) == f.Source) { basis = nb; break; }
                if (RecordDelta.Sha256(basis) != f.Source && File.Exists(orig7509All))
                {
                    var o7 = File.ReadAllBytes(orig7509All);
                    basis = f.Plugin.StartsWith("FunkyPlay - ") ? Mod7509Fix.Build(o7) : o7;
                }
                if (RecordDelta.Sha256(basis) != f.Source) { Console.WriteLine("  no author's file: " + f.Plugin); continue; }
                var res = RecordDelta.Apply(File.ReadAllBytes(Path.Combine(td.Store, f.Delta)), new[] { basis });
                var rs = RecordDelta.Sha256(res);
                if (rs == f.Result) ok++;
                else if (f.Content.Length > 0 && RecordDelta.Content(res) == f.Content)
                {
                    // the same content, compressed a little differently: the launcher's own file is the checksum
                    ok++; fixedSha++; Console.WriteLine($"  same content, launcher's SHA-256 taken: {f.Plugin}");
                    f.Result = rs;
                }
                else Console.WriteLine("  differs: " + f.Plugin);
                if (sw.Elapsed.TotalSeconds > slow.Secs) slow = (f.Plugin, sw.Elapsed.TotalSeconds);
                peak = Math.Max(peak, Process.GetCurrentProcess().PeakWorkingSet64);
            }
            Console.WriteLine($"  deltas: {ok} of {td.Files.Count} byte for byte; slowest {slow.Name} {slow.Secs:0.0} s; peak memory {peak >> 20} MB");
            T.Is("60 every translation delta gives its file (byte for byte, or the same content)", ok, td.Files.Count);
            if (fixedSha > 0 && Environment.GetEnvironmentVariable("FL_DELTA_FIXSHA") == "1")
            {
                var doc = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(manifest))!;
                foreach (var n in doc["files"]!.AsArray())
                    if (td.Files.FirstOrDefault(x => x.Plugin == (string?)n!["plugin"]) is { } f2) n!["result"] = f2.Result;
                File.WriteAllText(manifest, doc.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
                Console.WriteLine($"  ru-deltas.json: the launcher's SHA-256 written for {fixedSha}");
            }
        }

        // 67: our Mod Armor Distribution Fix v2 made from the author's 7509 1.11 (the copy from before our translation), and its Russian delta
        var orig7509 = @"C:\Games\FunkyPlay-Starfield\_snapshots\install-1612\texts3-replaced\Starfield Extended - Mod Armor Distribution\Starfield Extended - Mod Armor Distribution.esm";
        if (File.Exists(orig7509))
        {
            var fix = Mod7509Fix.Build(File.ReadAllBytes(orig7509));
            T.Is("67 Mod Armor Distribution Fix built on the player's PC = the Starfield chat's v2", RecordDelta.Sha256(fix), "c4f7e5d88508116e4eb044127cfcda29025ab939502e58857ce41c7c10740484");
            var ruDelta = Path.Combine(Deltas, @"..\заплатка 7509\FunkyPlay - Mod Armor Distribution Fix.esm.fprd");
            if (File.Exists(ruDelta))
                T.Is("67b ...and with our Russian delta = Funky's Russian file", RecordDelta.Sha256(RecordDelta.Apply(File.ReadAllBytes(ruDelta), new[] { fix })),
                    "a92a28eef3f355ce3a2184a40c234a9c5550d2543872c723c5df1986e0dd2826");
        }

        // 61-66: the install step on a throwaway modlist with one real mod (1_Lex)
        var lex = td.Files.FirstOrDefault(f => f.Plugin == "1_Lex.esm");
        if (lex == null) return;
        var m = new Modlist { Id = "tdl", Game = "Starfield", Installer = "nexus", DefaultInstallDir = Path.Combine(data, "tdl") };
        var s = new Settings();
        s.InstallDirs["tdl"] = m.DefaultInstallDir;
        s.ModlistLang["tdl"] = "ru";
        var dir = m.DefaultInstallDir;
        var src = Path.Combine(dir, "mods", lex.ModFolder, lex.Plugin);
        Directory.CreateDirectory(Path.GetDirectoryName(src)!);
        File.Copy(Path.Combine(Mods, lex.ModFolder, lex.Plugin), src, true);
        void Data(string store, params TranslationDelta[] files) =>
            File.WriteAllText(Path.Combine(OnlineData.AddonsCache, "tdl-ru-deltas.json"),
                JsonSerializer.Serialize(new TranslationDeltas { ModlistId = "tdl", Store = store, Folder = td.Folder, Files = files.ToList() }));
        void Main(bool withLex)
        {
            Directory.CreateDirectory(OnlineData.AddonsCache);
            var mods = new List<AddonMod>();
            if (withLex) mods.Add(new AddonMod { Id = lex.ModFolder, ModFolder = lex.ModFolder, DisplayName = new LocText(), Nexus = new AddonNexus { Game = "starfield", ModId = 1, FileId = 1 }, Archive = new AddonArchive { LocalFileName = "a.zip", Size = 1 } });
            mods.Add(new AddonMod { Id = "Other", ModFolder = "Other", DisplayName = new LocText(), Nexus = new AddonNexus { Game = "starfield", ModId = 2, FileId = 2 }, Archive = new AddonArchive { LocalFileName = "b.zip", Size = 1 } });
            File.WriteAllText(Path.Combine(OnlineData.AddonsCache, "tdl-main.json"), JsonSerializer.Serialize(new AddonFile { Schema = 1, ModlistId = "tdl", AddonId = "tdl-main", Mods = mods }));
        }
        var outFile = Path.Combine(dir, "mods", td.Folder, lex.Plugin);
        void Go(bool ru = true) => TranslationDeltaService.ApplyAsync(s, m, dir, ru, CancellationToken.None).GetAwaiter().GetResult();

        Main(true); Data(td.Store, lex); Go();
        T.True("61 the install puts the translated plugin into our folder, byte for byte Funky's",
            File.Exists(outFile) && RecordDelta.Sha256(File.ReadAllBytes(outFile)) == lex.Result && TranslationDeltaService.LastSkipped == 0);
        Data(Path.Combine(data, "no-store"), lex); File.Delete(outFile); Go();
        T.True("62 no store: the mod stays English, counted for the player's line, no crash", !File.Exists(outFile) && TranslationDeltaService.LastSkipped == 1);
        Data("", lex); Go();
        T.True("62b no store address in the data (not chosen yet): English, no crash", !File.Exists(outFile) && TranslationDeltaService.LastSkipped == 1);
        File.Delete(Path.Combine(OnlineData.AddonsCache, "tdl-ru-deltas.json")); Go();
        T.True("62c no deltas file at all: nothing laid on, nothing counted, no crash", !File.Exists(outFile) && TranslationDeltaService.LastSkipped == 0);
        Data(td.Store, lex);
        var bytes = File.ReadAllBytes(src); bytes[^1] ^= 1; File.WriteAllBytes(src, bytes); Go();
        T.True("63 another version of the mod's file: no translation laid on it", !File.Exists(outFile) && TranslationDeltaService.LastSkipped == 1);
        bytes[^1] ^= 1; File.WriteAllBytes(src, bytes); Go();
        T.True("63b ...the right file again: translated", File.Exists(outFile));
        Data(td.Store); Go();
        T.True("64 the delta taken out of the data (author's request): the translation is gone at the next install", !File.Exists(outFile));
        Data(td.Store, lex); Go(); Main(false); Go();
        T.True("65 the mod taken out of the modlist by data: its translation is gone too", !File.Exists(outFile));
        Main(true); Go(); Go(ru: false);
        T.True("66 the English version: no translated plugins", !File.Exists(outFile));
    }

    /// <summary>a translator's file comes from his Nexus archive, only the result goes into mods; not
    /// downloaded, another version, the English version or the mod off: nothing of this translation is put in.</summary>
    /// <summary>our Russian strings file not made and the mod has no Russian
    /// of its own: the mod's own English text from the player's PC goes in under the Russian name. Made: ours stays.</summary>
    private static void EnglishFallback(string data)
    {
        var m = new Modlist { Id = "tef", Game = "Starfield", Installer = "nexus", DefaultInstallDir = Path.Combine(data, "tef") };
        if (Directory.Exists(m.DefaultInstallDir)) FunkyLauncher.Tests.Held.DeleteDir(m.DefaultInstallDir, true);
        var s = new Settings(); s.InstallDirs["tef"] = m.DefaultInstallDir; s.ModlistLang["tef"] = "ru";
        var dir = m.DefaultInstallDir; var mod = Path.Combine(dir, "mods", "Ship Mod");
        Directory.CreateDirectory(Path.Combine(mod, "strings"));
        File.WriteAllBytes(Path.Combine(mod, "ShipMod.esm"), "AUTHOR"u8.ToArray());
        var english = "ENGLISH SHIP NAMES"u8.ToArray(); var ours = "RUSSKIE IMENA"u8.ToArray();
        File.WriteAllBytes(Path.Combine(mod, "strings", "shipmod_en.strings"), english);
        TranslationDelta E(string ext) => new() { ModFolder = "Ship Mod", Plugin = "strings/shipmod_ru." + ext, Basis = "ShipMod.esm",
            Source = RecordDelta.Sha256("AUTHOR"u8.ToArray()), Result = RecordDelta.Sha256(ours), Delta = "shipmod_ru." + ext + ".fpsd", DeltaSha256 = "00" };
        Directory.CreateDirectory(OnlineData.AddonsCache);
        File.WriteAllText(Path.Combine(OnlineData.AddonsCache, "tef-ru-deltas.json"), JsonSerializer.Serialize(new TranslationDeltas
            { ModlistId = "tef", Store = Path.Combine(data, "tef-no-store"), Folder = "RU++ Test", Files = new() { E("strings"), E("dlstrings") } }));
        File.WriteAllText(Path.Combine(OnlineData.AddonsCache, "tef-main.json"), JsonSerializer.Serialize(new AddonFile
        {
            Schema = 1, ModlistId = "tef", AddonId = "tef-main",
            Mods = new[] { "Ship Mod", "Translator" }.Select((f, i) => new AddonMod { Id = f, ModFolder = f, DisplayName = new LocText(),
                Nexus = new AddonNexus { Game = "starfield", ModId = i + 1, FileId = i + 1 }, Archive = new AddonArchive { LocalFileName = f + ".zip", Size = 1 } }).ToList(),
        }));
        var ru = Path.Combine(dir, "mods", "RU++ Test", "strings", "shipmod_ru.strings"); var dl = Path.ChangeExtension(ru, ".dlstrings");
        void Go(bool r = true) => TranslationDeltaService.ApplyAsync(s, m, dir, r, CancellationToken.None).GetAwaiter().GetResult();
        try
        {
            Go();
            T.True("101t not made (no store) and the mod has no Russian: its English strings go in under the Russian name",
                File.Exists(ru) && File.ReadAllBytes(ru).SequenceEqual(english));
            T.True("101t2 ...a kind the mod has no English for either (dlstrings): nothing made up", !File.Exists(dl));
            File.WriteAllBytes(ru, ours); Go();
            T.True("101u made (ours in place, the result's SHA-256): ours stays, no English over it", File.ReadAllBytes(ru).SequenceEqual(ours));
            File.Delete(ru);
            Directory.CreateDirectory(Path.Combine(dir, "mods", "Translator", "strings"));
            File.WriteAllBytes(Path.Combine(dir, "mods", "Translator", "strings", "shipmod_ru.strings"), "THEIR RUSSIAN"u8.ToArray()); Go();
            T.True("101v another mod that is on brings the Russian file loose: no English of ours over it", !File.Exists(ru));
            File.Delete(Path.Combine(dir, "mods", "Translator", "strings", "shipmod_ru.strings"));
            File.WriteAllBytes(Path.Combine(mod, "strings", "shipmod_ru.strings"), "MOD'S OWN RUSSIAN"u8.ToArray()); Go();
            T.True("101w the mod has Russian itself: nothing of ours", !File.Exists(ru));
            File.Delete(Path.Combine(mod, "strings", "shipmod_ru.strings")); Go(); Go(r: false);
            T.True("101x the English launcher: our folder is emptied, the English copy too", !File.Exists(ru));
            T.Is("101y the names", TranslationDeltaService.EnglishName("strings/a_b_ru.ilstrings") + " " + TranslationDeltaService.EnglishName("A.esm") + " " + TranslationDeltaService.EnglishName("strings/x_ru.txt"),
                "strings/a_b_en.ilstrings  ");
        }
        finally
        {
            foreach (var f in new[] { "tef-ru-deltas.json", "tef-main.json" }) File.Delete(Path.Combine(OnlineData.AddonsCache, f));
            FunkyLauncher.Tests.Held.DeleteDir(dir, true);
        }
    }

    /// <summary>the settings menus' Russian text is put in on the player's PC, only into the fields listed,
    /// every other byte of the author's file as it is; the result into our folder, the author's file untouched.</summary>
    private static void Menus(string data)
    {
        var json = "{\r\n  \"modName\": \"QM\",\r\n  \"displayName\": \"Quartermaster\",\r\n  // a comment\r\n  \"content\": [\r\n    { \"text\": \"The window\", \"id\": \"win\", \"type\": \"text\" },\r\n    { \"text\": \"Key\", \"help\": \"Opens it\", \"valueOptions\": { \"options\": [\"Off\", \"On\"] }, \"n\": 5, \"b\": true }\r\n  ],\r\n}"u8.ToArray();
        var texts = new Dictionary<string, string> { ["displayName"] = "Quartermaster", ["content/0/text"] = "Окно \"QM\"", ["content/1/help"] = "Открывает\nего", ["content/1/valueOptions/options/1"] = "Вкл" };
        var res = System.Text.Encoding.UTF8.GetString(MenuTexts.Replace(json, texts));
        var want = System.Text.Encoding.UTF8.GetString(json).Replace("\"The window\"", "\"Окно \\\"QM\\\"\"").Replace("\"Opens it\"", "\"Открывает\\nего\"").Replace("[\"Off\", \"On\"]", "[\"Off\", \"Вкл\"]");
        T.Is("101m the menu's text replaced at its paths, every other byte (keys, ids, comment, numbers) as the author's", res, want);
        string Err(Dictionary<string, string> d) { try { MenuTexts.Replace(json, d); return "made"; } catch (InvalidDataException) { return "refused"; } }
        T.Is("101m2 a path that is no text field (id, type): refused", Err(new() { ["content/0/id"] = "x" }) + " " + Err(new() { ["content/0/type"] = "x" }), "refused refused");
        T.Is("101m3 a path the file does not have (another version): refused", Err(new() { ["content/5/text"] = "x" }), "refused");
        // the real list: every menu of the Fallout 4 data checked against the author's file where it is kept (FL_FO4_MODS)
        var td = Addons.RuDeltas("fallout4");
        T.True("101m4 Fallout 4: menus of 4 mods, only our Russian text in the data (no English of the authors)",
            td != null && td.Menus.Select(x => x.ModFolder).Distinct().Count() == 4 && td.Menus.All(x => x.Texts.Count > 0 && x.Texts.All(l => MenuTexts.Allowed(l.Path))));
        if (Environment.GetEnvironmentVariable("FL_FO4_MODS") is { Length: > 0 } mods && td != null)
        {
            var bad = td.Menus.Where(x => Path.Combine(mods, x.ModFolder, x.File) is var f && (!File.Exists(f) || RecordDelta.Sha256(File.ReadAllBytes(f)) != x.Source
                || RecordDelta.Sha256(MenuTexts.Replace(File.ReadAllBytes(f), x.Texts.ToDictionary(l => l.Path, l => l.Text))) != x.Result)).Select(x => x.ModFolder + "/" + x.File);
            T.Is("101m5 each real menu file: the launcher makes exactly the checked result", string.Join(", ", bad), "");
        }
        else Console.WriteLine("  101m5: FL_FO4_MODS is not set, the real menu files are not looked at");
        // in place: made into our folder, the author's file untouched, English launcher: gone
        var m = new Modlist { Id = "tmn", Game = "Fallout4", Installer = "nexus", DefaultInstallDir = Path.Combine(data, "tmn") };
        if (Directory.Exists(m.DefaultInstallDir)) FunkyLauncher.Tests.Held.DeleteDir(m.DefaultInstallDir, true);
        var s = new Settings(); s.InstallDirs["tmn"] = m.DefaultInstallDir; s.ModlistLang["tmn"] = "ru";
        var author = Path.Combine(m.DefaultInstallDir, "mods", "QM", "MCM", "Config", "QM", "config.json");
        Directory.CreateDirectory(Path.GetDirectoryName(author)!); File.WriteAllBytes(author, json);
        var made = MenuTexts.Replace(json, texts);
        Directory.CreateDirectory(OnlineData.AddonsCache);
        File.WriteAllText(Path.Combine(OnlineData.AddonsCache, "tmn-ru-deltas.json"), JsonSerializer.Serialize(new TranslationDeltas { ModlistId = "tmn", Folder = "RU Menus",
            Menus = new() { new MenuText { ModFolder = "QM", File = "MCM/Config/QM/config.json", Source = RecordDelta.Sha256(json), Result = RecordDelta.Sha256(made),
                Texts = texts.Select(k => new MenuTextLine { Path = k.Key, Text = k.Value }).ToList() } } }));
        File.WriteAllText(Path.Combine(OnlineData.AddonsCache, "tmn-main.json"), JsonSerializer.Serialize(new AddonFile { Schema = 1, ModlistId = "tmn", AddonId = "tmn-main",
            Mods = new() { new AddonMod { Id = "QM", ModFolder = "QM", DisplayName = new LocText(), Nexus = new AddonNexus { Game = "fallout4", ModId = 1, FileId = 1 }, Archive = new AddonArchive { LocalFileName = "QM.zip", Size = 1 } } } }));
        var ours = Path.Combine(m.DefaultInstallDir, "mods", "RU Menus", "MCM", "Config", "QM", "config.json");
        void Go(bool ru = true) => TranslationDeltaService.ApplyAsync(s, m, m.DefaultInstallDir, ru, CancellationToken.None).GetAwaiter().GetResult();
        try
        {
            Go();
            T.True("101n in Russian: the menu file in our folder is the checked result, the author's file byte for byte as it was",
                File.Exists(ours) && File.ReadAllBytes(ours).SequenceEqual(made) && File.ReadAllBytes(author).SequenceEqual(json));
            File.WriteAllBytes(author, json.Concat("\r\n"u8.ToArray()).ToArray()); File.Delete(ours); Go();
            T.True("101n2 another version of the author's file: nothing of ours, English", !File.Exists(ours));
            File.WriteAllBytes(author, json); Go(); Go(ru: false);
            T.True("101n3 the English launcher: our copy is gone, the author's file stays", !File.Exists(ours) && File.Exists(author));
        }
        finally
        {
            foreach (var f in new[] { "tmn-ru-deltas.json", "tmn-main.json" }) File.Delete(Path.Combine(OnlineData.AddonsCache, f));
            FunkyLauncher.Tests.Held.DeleteDir(m.DefaultInstallDir, true);
        }
    }

    private static void RuPlus(string data)
    {
        var m = new Modlist { Id = "tdr", Game = "Starfield", Installer = "nexus", DefaultInstallDir = Path.Combine(data, "tdr") };
        var s = new Settings();
        s.InstallDirs["tdr"] = m.DefaultInstallDir; s.ModlistLang["tdr"] = "ru";
        s.DownloadDirs["tdr"] = Path.Combine(data, "tdr-downloads");
        var dir = m.DefaultInstallDir; var downloads = s.DownloadDirs["tdr"];
        Directory.CreateDirectory(downloads);
        var author = Path.Combine(dir, "mods", "Some Mod", "SomeMod.esm");
        Directory.CreateDirectory(Path.GetDirectoryName(author)!);
        File.WriteAllBytes(author, "AUTHOR PLUGIN"u8.ToArray());
        var trBytes = "PRIVET MIR, perevod"u8.ToArray();
        var zipSrc = Path.Combine(data, "tdr-zip"); Directory.CreateDirectory(Path.Combine(zipSrc, "Some Mod RU", "strings"));
        File.WriteAllBytes(Path.Combine(zipSrc, "Some Mod RU", "strings", "somemod_ru.strings"), trBytes);
        var zip = Path.Combine(data, "tdr-translator.zip");
        if (File.Exists(zip)) File.Delete(zip);
        System.IO.Compression.ZipFile.CreateFromDirectory(zipSrc, zip);
        string Sha(string f) => RecordDelta.Sha256(File.ReadAllBytes(f));
        // the delta: an 8-byte header of ours, then the translator's text by reference, then 3 bytes of ours
        var ops = new MemoryStream();
        ops.WriteByte((byte)'h'); ops.Write(BitConverter.GetBytes(8)); ops.Write(new byte[] { 1, 0, 0, 0, 22, 0, 0, 0 });
        ops.WriteByte((byte)'r'); ops.WriteByte(1); ops.Write(BitConverter.GetBytes(0)); ops.Write(BitConverter.GetBytes(trBytes.Length));
        ops.WriteByte((byte)'l'); ops.Write(BitConverter.GetBytes(3)); ops.Write("!!!"u8);
        ops.WriteByte((byte)'.');
        var zbody = new MemoryStream();
        using (var z = new System.IO.Compression.ZLibStream(zbody, System.IO.Compression.CompressionLevel.Optimal, true)) z.Write(ops.ToArray());
        var delta = "FPSD"u8.ToArray().Concat(new byte[] { 1 }).Concat(zbody.ToArray()).ToArray();
        var store = Path.Combine(data, "tdr-store"); Directory.CreateDirectory(store);
        File.WriteAllBytes(Path.Combine(store, "somemod_ru.strings.fpsd"), delta);
        var result = new byte[] { 1, 0, 0, 0, 22, 0, 0, 0 }.Concat(trBytes).Concat("!!!"u8.ToArray()).ToArray();
        var entry = new TranslationDelta
        {
            ModFolder = "Some Mod", Plugin = "strings/somemod_ru.strings", Basis = "SomeMod.esm", Source = Sha(author), Result = RecordDelta.Sha256(result),
            Delta = "somemod_ru.strings.fpsd", DeltaSha256 = RecordDelta.Sha256(delta),
            Nexus2 = new AddonNexus { Game = "starfield", ModId = 99001, FileId = 99002 },
            Archive2 = new AddonArchive { LocalFileName = "Some Mod RU-99001.zip", Size = new FileInfo(zip).Length, Sha256 = Sha(zip) },
            File2 = "strings/somemod_ru.strings", Source2 = RecordDelta.Sha256(trBytes),
        };
        Directory.CreateDirectory(OnlineData.AddonsCache);
        File.WriteAllText(Path.Combine(OnlineData.AddonsCache, "tdr-ru-deltas.json"),
            JsonSerializer.Serialize(new TranslationDeltas { ModlistId = "tdr", Store = store, Folder = "RU++ Test", Files = new() { entry } }));
        void Main(bool on) => File.WriteAllText(Path.Combine(OnlineData.AddonsCache, "tdr-main.json"), JsonSerializer.Serialize(new AddonFile
        {
            Schema = 1, ModlistId = "tdr", AddonId = "tdr-main",
            Mods = (on ? new[] { "Some Mod", "Other" } : new[] { "Other" }).Select((f, i) => new AddonMod
                { Id = f, ModFolder = f, DisplayName = new LocText(), Nexus = new AddonNexus { Game = "starfield", ModId = i + 1, FileId = i + 1 }, Archive = new AddonArchive { LocalFileName = f + ".zip", Size = 1 } }).ToList(),
        }));
        var outFile = Path.Combine(dir, "mods", "RU++ Test", "strings", "somemod_ru.strings");
        var arc = Path.Combine(downloads, entry.Archive2.LocalFileName);
        var calls = 0; var give = (byte[]?)null;
        var old = TranslationDeltaService.DownloadTranslator;
        TranslationDeltaService.DownloadTranslator = (x, path, _) =>
        {
            calls++;
            if (give == null) return Task.FromResult(AddonService.DownloadOutcome.Manual); // a free account: no file
            File.WriteAllBytes(path, give);
            return Task.FromResult(AddonService.DownloadOutcome.Ok);
        };
        void Go(bool ru = true) => TranslationDeltaService.ApplyAsync(s, m, dir, ru, CancellationToken.None).GetAwaiter().GetResult();
        // an antivirus' own short-lived "….FUNKYTMP.tmp" was listed and gone before it was read: a file that is gone holds nothing
        // (or still held by it: read again for up to five seconds, then the check fails as before)
        static bool Holds(string f, byte[] what)
        {
            for (var i = 0; ; i++)
                try { return File.ReadAllBytes(f).SequenceEqual(what); }
                catch (FileNotFoundException) { return false; }
                catch (IOException) when (i < 50) { Thread.Sleep(100); }
        }
        try
        {
            Main(true);
            File.Copy(zip, arc, true); Go();
            T.True("101 RU+: the translator's archive in downloads: the result (byte for byte) goes into our folder, nothing downloaded",
                File.Exists(outFile) && RecordDelta.Sha256(File.ReadAllBytes(outFile)) == entry.Result && TranslationDeltaService.LastSkipped == 0 && calls == 0);
            T.True("101a ...the translator's own file is not in mods (only the result), his archive stays in downloads",
                !Directory.EnumerateFiles(Path.Combine(dir, "mods"), "*", SearchOption.AllDirectories).Any(f => f != outFile && Holds(f, trBytes)) && File.Exists(arc));
            File.Delete(arc); if (File.Exists(outFile)) File.Delete(outFile); Go();
            T.True("101b not downloaded (no Premium): nothing of this translation, the mod stays English, one line for the player",
                !File.Exists(outFile) && TranslationDeltaService.LastSkipped == 1 && calls == 1);
            var mi = TranslationDeltaService.LastManual;
            T.True("101g ...its archive goes to the manual download window: marked \"Russian translation\", can be skipped, the translator's Nexus file",
                mi.Count == 1 && mi[0].Optional && mi[0].ArchiveName == entry.Archive2.LocalFileName && mi[0].Size == entry.Archive2.Size
                && mi[0].ModId == 99001 && mi[0].FileId == 99002 && mi[0].GameDomain == "starfield" && mi[0].ModName.Contains(Loc.F("manual.tr", "")[2..]));
            var win = new List<ManualItem> { new() { ArchiveName = "mod.zip" }, mi[0] };
            T.True("101h skipping it does not stop the install: the window counts only the mods' own files",
                win.Where(i => !i.Optional).All(i => i.Done) == false && (win[0].Done = true) && win.Where(i => !i.Optional).All(i => i.Done));
            var author2 = author + ".away"; File.Move(author, author2); Go();
            T.True("101i the mod itself not downloaded yet (its file waits for the same window): its translator's archive is asked for there too",
                TranslationDeltaService.LastManual.Count == 1 && TranslationDeltaService.LastManual[0].Optional);
            File.Move(author2, author);
            // no store: the translator's archive would be of no use, so the player is not asked for it
            var listFile = Path.Combine(OnlineData.AddonsCache, "tdr-ru-deltas.json"); var list = File.ReadAllText(listFile); var before = calls;
            void Store(string at) => File.WriteAllText(listFile, JsonSerializer.Serialize(new TranslationDeltas { ModlistId = "tdr", Store = at, Folder = "RU++ Test", Files = new() { entry } }));
            foreach (var none in new[] { "", Path.Combine(data, "no-such-store"), "https://127.0.0.1:9/ru-deltas.zip" })
            {
                Store(none); Go();
                T.True($"101j no store ({(none.Length == 0 ? "no address" : none.StartsWith("https") ? "the address does not answer" : "no folder")}): English, counted, the translator's archive is not asked for",
                    !File.Exists(outFile) && TranslationDeltaService.LastSkipped == 1 && TranslationDeltaService.LastManual.Count == 0 && calls == before);
            }
            var oneZip = Path.Combine(data, "tdr-store.zip"); if (File.Exists(oneZip)) File.Delete(oneZip);
            System.IO.Compression.ZipFile.CreateFromDirectory(store, oneZip);
            File.Copy(zip, arc, true); Store(oneZip); Go();
            T.True("101k the store as one zip (how the players get it): translated", File.Exists(outFile) && TranslationDeltaService.LastSkipped == 0);
            Store(""); Go();
            T.True("101l the store gone later: what is translated stays", File.Exists(outFile) && TranslationDeltaService.LastSkipped == 0);
            File.Delete(outFile); File.Delete(arc); File.WriteAllText(listFile, list);
            give = File.ReadAllBytes(zip); Go();
            T.True("101c downloaded now: translated, nothing for the manual window", File.Exists(outFile) && TranslationDeltaService.LastSkipped == 0 && calls == 3 && TranslationDeltaService.LastManual.Count == 0);
            File.Delete(arc); if (File.Exists(outFile)) File.Delete(outFile); give = File.ReadAllBytes(zip).Concat(new byte[] { 0 }).ToArray(); Go();
            T.True("101d the archive came with another checksum: nothing put in", !File.Exists(outFile) && TranslationDeltaService.LastSkipped == 1);
            File.Delete(arc); give = File.ReadAllBytes(zip); calls = 0; Go(ru: false);
            T.True("101e the English version: none of these is downloaded or put in", !File.Exists(outFile) && calls == 0);
            Main(false); Go();
            T.True("101f the mod switched off (\"Build it yourself\"): its translation is not downloaded or put in", !File.Exists(outFile) && calls == 0);
        }
        finally { TranslationDeltaService.DownloadTranslator = old; }
    }

    // ---- 17.12: the translator's Russian text written into our plugin on the player's PC.
    // Test plugins are made here from made-up words: no translator's text in the repository or the test data.
    private static byte[] Sub(string t, byte[] v) => System.Text.Encoding.Latin1.GetBytes(t).Concat(BitConverter.GetBytes((ushort)v.Length)).Concat(v).ToArray();
    private static byte[] Z(string s) => System.Text.Encoding.UTF8.GetBytes(s).Append((byte)0).ToArray();
    private static byte[] Rec(string type, uint fid, bool compressed, params byte[][] subs)
    {
        var data = subs.SelectMany(x => x).ToArray();
        var payload = compressed ? BitConverter.GetBytes((uint)data.Length).Concat(RecordDelta.Zlib(data, 6)).ToArray() : data;
        return System.Text.Encoding.Latin1.GetBytes(type).Concat(BitConverter.GetBytes((uint)payload.Length)).Concat(BitConverter.GetBytes(compressed ? 0x40000u : 0u))
            .Concat(BitConverter.GetBytes(fid)).Concat(new byte[8]).Concat(payload).ToArray();
    }
    private static byte[] Grup(string label, params byte[][] recs)
    {
        var body = recs.SelectMany(x => x).ToArray();
        return "GRUP"u8.ToArray().Concat(BitConverter.GetBytes((uint)(24 + body.Length))).Concat(System.Text.Encoding.Latin1.GetBytes(label)).Concat(new byte[12]).Concat(body).ToArray();
    }
    private static byte[] Plugin(string full1, string desc1, string full2, byte[] data2, int fulls3 = 1, string masterName = "Fallout4.esm", uint top = 0x01000000)
    {
        var tes4 = Rec("TES4", 0, false, Sub("HEDR", new byte[12]), Sub("MAST", Z(masterName)), Sub("DATA", new byte[8]));
        var r3 = Enumerable.Range(0, fulls3).Select(i => Sub("FULL", Z("Third " + i))).Prepend(Sub("EDID", Z("Third"))).ToArray();
        return tes4.Concat(Grup("ARMO",
            Rec("ARMO", top | 0x800, false, Sub("EDID", Z("Coat")), Sub("FULL", Z(full1)), Sub("DESC", Z(desc1)), Sub("DATA", new byte[] { 1, 2, 3, 4 })),
            Rec("ARMO", top | 0x801, true, Sub("EDID", Z("Hat")), Sub("FULL", Z(full2)), Sub("DATA", data2)),
            Rec("ARMO", top | 0x802, false, r3))).ToArray();
    }

    private static void Fo4Transfer(string data)
    {
        var ours = Plugin("Old coat", "A warm coat", "Old hat", new byte[] { 9, 9 });
        var tr = Plugin("Пальто", "Тёплое пальто", "Шляпа", new byte[] { 7, 7 }, fulls3: 2);
        var (res, lines) = PluginTextTransfer.Transfer(ours, tr);
        var s = System.Text.Encoding.UTF8.GetString(res);
        T.True("106 Fallout 4 transfer: the Russian text goes into our plugin (plain and compressed records)",
            lines == 3 && Decompressed(res) is var all && all.Contains("Пальто") && all.Contains("Тёплое пальто") && all.Contains("Шляпа"));
        T.True("106a ...everything but the text stays ours: the hat's data is ours (9 9), not the translation's (7 7)", PluginTextTransfer.Verify(ours, res) && Decompressed(res).Contains("Шляпа"));
        T.True("106b a record with another count of text fields is left in English", s.Contains("Third 0"));
        var nonText = res.ToArray(); // DATA 1 2 3 4 of the coat
        var i = IndexOf(nonText, new byte[] { 1, 2, 3, 4 }); nonText[i] = 5;
        T.True("106c a result where anything but the text differs from our plugin: refused", !PluginTextTransfer.Verify(ours, nonText));
        var already = PluginTextTransfer.Transfer(res, tr);
        T.True("106d run again on its own result: nothing more to change, the same file", already.Lines == 0 && already.Result.SequenceEqual(res));
        // records that override a master's (index 0): matched by the master's name, not by the number
        var oursM = Plugin("Old coat", "A warm coat", "Old hat", new byte[] { 9, 9 }, top: 0);
        var sameM = Plugin("Пальто", "Тёплое пальто", "Шляпа", new byte[] { 7, 7 }, top: 0);
        var otherM = Plugin("Пальто", "Тёплое пальто", "Шляпа", new byte[] { 7, 7 }, masterName: "DLCRobot.esm", top: 0);
        T.True("106e the same master's records: translated; another master's records with the same numbers: nothing changes",
            PluginTextTransfer.Transfer(oursM, sameM).Lines == 3 && PluginTextTransfer.Transfer(oursM, otherM).Lines == 0);

        // the whole way at install: our plugin in mods, the translator's archive in downloads, the result in our own folder
        var m = new Modlist { Id = "tft", Game = "Fallout 4", Installer = "nexus", DefaultInstallDir = Path.Combine(data, "tft") };
        var st = new Settings();
        st.InstallDirs["tft"] = m.DefaultInstallDir; st.ModlistLang["tft"] = "ru"; st.DownloadDirs["tft"] = Path.Combine(data, "tft-downloads");
        foreach (var d in new[] { m.DefaultInstallDir, st.DownloadDirs["tft"] }) { if (Directory.Exists(d)) FunkyLauncher.Tests.Held.DeleteDir(d, true); Directory.CreateDirectory(d); }
        var ourFile = Path.Combine(m.DefaultInstallDir, "mods", "Coats", "Coats.esp");
        Directory.CreateDirectory(Path.GetDirectoryName(ourFile)!); File.WriteAllBytes(ourFile, ours);
        var zsrc = Path.Combine(data, "tft-zip"); if (Directory.Exists(zsrc)) FunkyLauncher.Tests.Held.DeleteDir(zsrc, true);
        Directory.CreateDirectory(Path.Combine(zsrc, "Data")); File.WriteAllBytes(Path.Combine(zsrc, "Data", "Coats.esp"), tr);
        var zip = Path.Combine(st.DownloadDirs["tft"], "Coats RU-90001.zip");
        System.IO.Compression.ZipFile.CreateFromDirectory(zsrc, zip);
        var entry = new TranslationDelta
        {
            ModFolder = "Coats", Plugin = "Coats.esp", Source = RecordDelta.Sha256(ours), Result = RecordDelta.Sha256(res), Transfer = true, Author2 = "someone",
            Nexus2 = new AddonNexus { Game = "fallout4", ModId = 90001, FileId = 90002 },
            Archive2 = new AddonArchive { LocalFileName = "Coats RU-90001.zip", Size = new FileInfo(zip).Length, Sha256 = RecordDelta.Sha256(File.ReadAllBytes(zip)) },
            File2 = "Data/Coats.esp", Source2 = RecordDelta.Sha256(tr),
        };
        Directory.CreateDirectory(OnlineData.AddonsCache);
        void Data(params TranslationDelta[] files) => File.WriteAllText(Path.Combine(OnlineData.AddonsCache, "tft-ru-deltas.json"),
            JsonSerializer.Serialize(new TranslationDeltas { ModlistId = "tft", Store = "", Folder = "FunkyPlay - Перенос переводов", Files = files.ToList() }));
        void Main(bool on) => File.WriteAllText(Path.Combine(OnlineData.AddonsCache, "tft-main.json"), JsonSerializer.Serialize(new AddonFile
        {
            Schema = 1, ModlistId = "tft", AddonId = "tft-main",
            Mods = (on ? new[] { "Coats", "Other" } : new[] { "Other" }).Select((f, i) => new AddonMod
                { Id = f, ModFolder = f, DisplayName = new LocText(), Nexus = new AddonNexus { Game = "fallout4", ModId = i + 1, FileId = i + 1 }, Archive = new AddonArchive { LocalFileName = f + ".zip", Size = 1 } }).ToList(),
        }));
        var outFile = Path.Combine(m.DefaultInstallDir, "mods", "FunkyPlay - Перенос переводов", "Coats.esp");
        void Go(bool ru = true) => TranslationDeltaService.ApplyAsync(st, m, m.DefaultInstallDir, ru, CancellationToken.None).GetAwaiter().GetResult();
        Data(entry); Main(true); Go();
        T.True("106f at install: the result in our own folder, byte for byte; the author's and our files untouched",
            File.Exists(outFile) && RecordDelta.Sha256(File.ReadAllBytes(outFile)) == entry.Result && File.ReadAllBytes(ourFile).SequenceEqual(ours) && File.Exists(zip));
        Go(ru: false);
        T.True("106g the English version: no transferred plugin", !File.Exists(outFile));
        Main(false); Go();
        T.True("106h the mod switched off: its file is not made", !File.Exists(outFile));
        Main(true); Go(); Data(); Go();
        T.True("106i the row taken out of the data (a translator's request): the made file is gone at the next update", !File.Exists(outFile));
        var wrong = new TranslationDelta
        {
            ModFolder = entry.ModFolder, Plugin = entry.Plugin, Source = entry.Source, Result = new string('0', 64), Transfer = true, Nexus2 = entry.Nexus2,
            Archive2 = entry.Archive2, File2 = entry.File2, Source2 = entry.Source2,
        };
        Data(wrong); Go();
        T.True("106j the result is not the checked file: nothing put in, the mod stays in English", !File.Exists(outFile) && TranslationDeltaService.LastSkipped == 1);

        // 199: the mod is in the 18+ pack, not in the base
        var pack = Path.Combine(OnlineData.AddonsCache, "tft-adult.json");
        Main(false); Data(entry);
        File.WriteAllText(pack, JsonSerializer.Serialize(new AddonFile
        {
            Schema = 1, ModlistId = "tft", AddonId = "tft-adult",
            Mods = new() { new AddonMod { Id = "Coats", ModFolder = "Coats", DisplayName = new LocText(), Nexus = new AddonNexus { Game = "fallout4", ModId = 1, FileId = 1 }, Archive = new AddonArchive { LocalFileName = "Coats.zip", Size = 1 } } },
        }));
        var adult = AddonService.Prefs(st, Addons.Adult("tft")!); adult.On = true; adult.Level2 = true;
        Go();
        T.True("199 a mod of the 18+ pack, the pack on: translated", File.Exists(outFile) && RecordDelta.Sha256(File.ReadAllBytes(outFile)) == entry.Result);
        adult.On = false; Go();
        T.True("199b the pack off: its translation is taken out, not counted as failed, one line in the journal",
            !File.Exists(outFile) && TranslationDeltaService.LastSkipped == 0 && File.ReadAllText(AppLog.File).Contains("translation delta tft: 1 of 1 not made, the mod is off: Coats.esp"));
        File.Delete(pack); Main(true);

        // our translations stand above the translators' folders the order file does not name
        Data(entry); Go();
        Directory.CreateDirectory(Path.Combine(m.DefaultInstallDir, "mods", "Other"));
        Mo2Profile.Write(st, m, new ModOrder { ModlistId = "tft" }, full: true);
        var made = Directory.EnumerateFiles(Path.Combine(m.DefaultInstallDir, "profiles"), "modlist.txt", SearchOption.AllDirectories).First();
        T.Is("173a our translations are the top folder of the profile", string.Join(",", File.ReadAllLines(made).Where(l => l.StartsWith('+'))), "+FunkyPlay - Перенос переводов,+Coats,+Other");
        var v = NexusInstallService.Verify(st, m);
        T.Is("173b the files check in the journal: how many mods, how many are wrong", NexusInstallService.VerifyLine(v.Checked, v.Missing) + "|" + NexusInstallService.VerifyLine(5, new()),
            "problems, mods checked 3, missing or damaged 2: ModOrganizer.exe, Other|ok, mods checked 5, missing or damaged 0");
        // 211: Nexus is asked only when something is left to download from it
        FunkyLauncher.Tests.Held.DeleteDir(Path.Combine(m.DefaultInstallDir, "mods", "Other"), true); // a mod folder on disk counts as put in
        T.True("211 an archive is missing: Nexus is asked", !FunkyLauncher.Views.SetupView.NothingFromNexus(st, m));
        var put = new[] { "Coats.zip", "Other.zip" }.Select(f => Path.Combine(st.DownloadDirs["tft"], f)).Where(f => !File.Exists(f)).ToList();
        foreach (var f in put) File.WriteAllBytes(f, new byte[] { 1 });
        T.True("211b every archive is here: Nexus is not asked, no test file", FunkyLauncher.Views.SetupView.NothingFromNexus(st, m), DiskSpace.FilesToGet(st, m).ToString());
        T.True("211c a modlist without lists: asked as before", !FunkyLauncher.Views.SetupView.NothingFromNexus(st, new Modlist { Id = "no-lists", Installer = "nexus" }));
        foreach (var f in put) File.Delete(f);

        // the error report never takes the made plugins (only logs and settings)
        Data(entry); Go();
        File.WriteAllText(Path.Combine(m.DefaultInstallDir, "mods", "FunkyPlay - Перенос переводов", "note.log"), "x");
        Directory.CreateDirectory(Path.Combine(m.DefaultInstallDir, "overwrite")); File.WriteAllText(Path.Combine(m.DefaultInstallDir, "overwrite", "a.log"), "log");
        var repDir = Path.Combine(data, "tft-report"); Directory.CreateDirectory(repDir);
        var rep = ReportService.CreateAsync(st, m, CancellationToken.None, repDir).GetAwaiter().GetResult();
        using (var z = System.IO.Compression.ZipFile.OpenRead(rep))
            T.True("108 the error report: no plugin and nothing from the transfer folder in it",
                !z.Entries.Any(e => e.FullName.EndsWith(".esp", StringComparison.OrdinalIgnoreCase) || e.FullName.Contains("Перенос", StringComparison.OrdinalIgnoreCase)));
    }

    private static int IndexOf(byte[] a, byte[] b)
    {
        for (var i = 0; i + b.Length <= a.Length; i++) if (a.AsSpan(i, b.Length).SequenceEqual(b)) return i;
        return -1;
    }

    private static string Decompressed(byte[] plugin)
    {
        var sb = new System.Text.StringBuilder(System.Text.Encoding.UTF8.GetString(plugin));
        for (var i = 0; (i = IndexOf(plugin[i..], "ARMO"u8.ToArray()) is var k && k >= 0 ? i + k : -1) >= 0; i += 4)
        {
            if (i + 24 > plugin.Length) break;
            var flags = BitConverter.ToUInt32(plugin, i + 8); var size = (int)BitConverter.ToUInt32(plugin, i + 4);
            if ((flags & 0x40000) == 0 || i + 24 + size > plugin.Length) continue;
            using var z = new System.IO.Compression.ZLibStream(new MemoryStream(plugin, i + 28, size - 4), System.IO.Compression.CompressionMode.Decompress);
            using var ms = new MemoryStream(); z.CopyTo(ms); sb.Append(System.Text.Encoding.UTF8.GetString(ms.ToArray()));
        }
        return sb.ToString();
    }

    /// <summary>the real lists of every game: with all of Funky's modlist on, no translation is left out for its mod's pack;
    /// without 18+ only those of the 18+ mods are.</summary>
    private static void EveryTranslationHasItsMod(string id)
    {
        foreach (var f in Directory.GetFiles(Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons"), id + "-*.json")) File.Copy(f, Path.Combine(OnlineData.AddonsCache, Path.GetFileName(f)), true);
        var m = BuildChoiceTests.CatalogLists().First(x => x.Id == id);
        var td = Addons.RuDeltas(id)!;
        string Off(Settings s) => string.Join(",", td.Files.Where(f => !TranslationDeltaService.On(f, TranslationDeltaService.ModsOn(s, m))).Select(f => f.Plugin).OrderBy(x => x, StringComparer.Ordinal));
        var full = new Settings { AdultAnswer = "full" }; full.ModlistLang[id] = "ru";
        ModChoices.SyncPacks(full, m); if (Addons.Russian(id) is { } ruFull) AddonService.Prefs(full, ruFull).On = true; // as in a Russian install: a delta may be for a translator's file
        // the mods that are off in Funky's modlist, read straight from the order file
        using var order = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons", id + "-order.json")));
        var off = order.RootElement.TryGetProperty("modlistOff", out var mo) ? mo.EnumerateArray().Select(x => x.GetString()!).ToHashSet(StringComparer.OrdinalIgnoreCase) : new HashSet<string>();
        string Want(Func<string, bool> left) => string.Join(",", td.Files.Where(f => left(f.ModFolder)).Select(f => f.Plugin).OrderBy(x => x, StringComparer.Ordinal));
        T.Is($"199c {id}: {td.Files.Count} translations, all of the modlist on: only those of the mods that are off are left out", Off(full), Want(off.Contains));
        T.Is($"199c2 {id}: ...and these are", Off(full), id == "starfield" && td.Files.Any(f => f.Plugin == "Patch-SPE-PDY.esm") ? "Patch-SPE-PDY.esm" : ""); // 32 Starfield mods (no Segnet text)
        var no = new Settings { AdultAnswer = "none" }; no.ModlistLang[id] = "ru";
        ModChoices.SyncPacks(no, m); if (Addons.Russian(id) is { } ruNo) AddonService.Prefs(no, ruNo).On = true;
        var adult = Addons.All(id).SelectMany(a => a.Mods).Where(ModChoices.WithoutAdult(m)).Select(x => x.ModFolder).ToHashSet(StringComparer.OrdinalIgnoreCase);
        T.Is($"199d {id}: without 18+ exactly the 18+ mods' translations are left out", Off(no),
            Want(f => adult.Contains(f) || off.Contains(f)));
    }

    /// <summary>202: our Russian Bounty Contracts through the launcher's own step: the author's 5 files (a copy
    /// in the test folder) and the differences (FL_BOUNTY_DELTAS) give our files; English takes none; another version is left alone.</summary>
    private static async Task BountyReal(string data)
    {
        var deltas = Environment.GetEnvironmentVariable("FL_BOUNTY_DELTAS");
        const string id = "neon-nights-251", real = @"C:\Games\NeonNights-UpdTest\mods";
        if (string.IsNullOrEmpty(deltas) || !Directory.Exists(real)) { Console.WriteLine("  202: no Bounty Contracts files here, skipped"); return; }
        var m = BuildChoiceTests.CatalogLists().First(x => x.Id == id);
        var dir = Path.Combine(data, "bounty"); var listFile = Path.Combine(OnlineData.AddonsCache, id + "-ru-deltas.json"); var list = File.ReadAllText(listFile);
        var td = JsonSerializer.Deserialize<TranslationDeltas>(list)!;
        td.Store = deltas; File.WriteAllText(listFile, JsonSerializer.Serialize(td));
        var s = new Settings { AdultAnswer = "full" }; s.ModlistLang[id] = "ru"; s.InstallDirs[id] = dir;
        ModChoices.SyncPacks(s, m);
        string Sha(string f) => RecordDelta.Sha256(File.ReadAllBytes(f));
        string Out(string f) => Path.Combine(dir, "mods", td.Folder, f);
        try
        {
            foreach (var f in td.Files)
            {
                var to = Path.Combine(dir, "mods", f.ModFolder, f.Plugin); Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.Copy(Path.Combine(real, f.ModFolder, f.Plugin), to, true);
            }
            await TranslationDeltaService.ApplyAsync(s, m, dir, true, CancellationToken.None);
            T.Is("202 Bounty Contracts in Russian: all 5 files made byte for byte by the launcher", string.Join(" | ", td.Files.Where(f => !File.Exists(Out(f.Plugin)) || Sha(Out(f.Plugin)) != f.Result).Select(f => f.Plugin)), "");
            T.Is("202b ...the same as the chat's own folder", string.Join(" | ", td.Files.Where(f => Path.Combine(real, td.Folder, f.Plugin) is var r && (!File.Exists(r) || Sha(r) != f.Result)).Select(f => f.Plugin)), "");
            T.Is("202c ...the author's files are as they were", string.Join(" | ", td.Files.Where(f => Sha(Path.Combine(dir, "mods", f.ModFolder, f.Plugin)) != f.Source).Select(f => f.Plugin)), "");
            bool Said(string f) => NexusInstallService.Verify(s, m).Missing.Any(x => x.StartsWith(td.Folder, StringComparison.Ordinal) && x.Contains(Path.GetFileName(f)));
            T.True("202f \"Verify files\": our Russian folder is looked at, nothing wrong with it", !NexusInstallService.Verify(s, m).Missing.Any(x => x.StartsWith(td.Folder, StringComparison.Ordinal)));
            File.Delete(Out(td.Files[1].Plugin));
            T.True("202g ...one file of it gone: named, so the install makes it again", Said(td.Files[1].Plugin) && !Said(td.Files[2].Plugin));
            s.ModlistLang[id] = "en";
            T.True("202h ...the English modlist: not asked for", !Said(td.Files[1].Plugin));
            s.ModlistLang[id] = "ru";
            File.AppendAllText(Path.Combine(dir, "mods", td.Files[0].ModFolder, td.Files[0].Plugin), " "); File.Delete(Out(td.Files[0].Plugin));
            await TranslationDeltaService.ApplyAsync(s, m, dir, true, CancellationToken.None);
            T.True("202d another version of one file: that one stays the author's, the rest Russian", TranslationDeltaService.LastSkipped == 1 && !File.Exists(Out(td.Files[0].Plugin)) && td.Files.Skip(1).All(f => File.Exists(Out(f.Plugin))));
            T.True("202i ...and the check does not call it broken: it can't be made for that version", !Said(td.Files[0].Plugin));
            await TranslationDeltaService.ApplyAsync(s, m, dir, false, CancellationToken.None);
            T.True("202e the English modlist: none of them", td.Files.All(f => !File.Exists(Out(f.Plugin))));
        }
        finally { File.WriteAllText(listFile, list); try { FunkyLauncher.Tests.Held.DeleteDir(dir, true); } catch { } }
    }

    /// <summary>208: one line inside the authors' scripts. First a made-up script and archive, then (on the
    /// PC that has them, reads only) the real archives of the four mods, copied into the test folder.</summary>
    private static void Scripts(string data)
    {
        static byte[] Str(string s) => [.. BitConverter.GetBytes((ushort)s.Length), .. System.Text.Encoding.Latin1.GetBytes(s)];
        byte[] Pex(params string[] table) => [.. BitConverter.GetBytes(0xFA57C0DEu), .. new byte[12], .. Str("a.psc"), .. Str("u"), .. Str("pc"), .. BitConverter.GetBytes((ushort)table.Length), .. table.SelectMany(Str), 1, 2, 3, 4];
        byte[] Ba2(string name, byte[] file) => [.. "BTDX"u8, .. BitConverter.GetBytes(1u), .. "GNRL"u8, .. BitConverter.GetBytes(1u), .. BitConverter.GetBytes(60L + file.Length),
            .. new byte[16], .. BitConverter.GetBytes(60L), .. BitConverter.GetBytes(0u), .. BitConverter.GetBytes((uint)file.Length), .. BitConverter.GetBytes(0xBAADF00Du), .. file, .. Str(name)];
        var src = Pex("x", "Hello: ", "z"); var ru = ScriptLines.Replace(src, 1, "Привет, ёж: ");
        var cp = System.Text.Encoding.UTF8.GetBytes("Привет, ёж: ");
        T.True("208 one line replaced, everything before and after byte for byte", ru.Length == src.Length - 7 + cp.Length && ru.AsSpan().IndexOf(cp) > 0
            && ru.Take(src.AsSpan().IndexOf(Str("Hello: "))).SequenceEqual(src.Take(src.AsSpan().IndexOf(Str("Hello: ")))) && ru.TakeLast(7).SequenceEqual(src.TakeLast(7)));
        bool Throws(Action a) { try { a(); return false; } catch (InvalidDataException) { return true; } }
        T.True("208b not a script, no such line, a cut file: refused", Throws(() => ScriptLines.Replace(new byte[64], 0, "а")) && Throws(() => ScriptLines.Replace(src, 3, "а")) && Throws(() => ScriptLines.Replace(src[..40], 2, "а")));

        const string id = "tsl", folder = "FunkyPlay - Перенос переводов";
        var m = new Modlist { Id = id, Game = "Fallout 4", Installer = "nexus", DefaultInstallDir = Path.Combine(data, id) };
        var dir = m.DefaultInstallDir; if (Directory.Exists(dir)) FunkyLauncher.Tests.Held.DeleteDir(dir, true);
        var s = new Settings(); s.InstallDirs[id] = dir; s.ModlistLang[id] = "ru";
        string Arc(string mod) => Path.Combine(dir, "mods", mod, "a - Main.ba2");
        foreach (var mod in new[] { "Guns", "Guns 2" }) { Directory.CreateDirectory(Path.GetDirectoryName(Arc(mod))!); File.WriteAllBytes(Arc(mod), Ba2("SCRIPTS/Inject.pex", src)); }
        ScriptLine Row(string mod) => new() { ModFolder = mod, Mod = mod, Author = "someone", Page = "https://www.nexusmods.com/fallout4/mods/1", Ba2 = "a - Main.ba2", Script = "Scripts/inject.pex", Source = RecordDelta.Sha256(src), Result = RecordDelta.Sha256(ru), Line = 1, Text = "Привет, ёж: " };
        var listFile = Path.Combine(OnlineData.AddonsCache, id + "-ru-deltas.json");
        void Data(params ScriptLine[] rows) => File.WriteAllText(listFile, JsonSerializer.Serialize(new TranslationDeltas { ModlistId = id, Folder = folder, Scripts = rows.ToList() }));
        void Mods(params string[] on) => File.WriteAllText(Path.Combine(OnlineData.AddonsCache, id + "-main.json"), JsonSerializer.Serialize(new AddonFile
        {
            Schema = 1, ModlistId = id, AddonId = id + "-main",
            Mods = on.Select((f, i) => new AddonMod { Id = f, ModFolder = f, DisplayName = new LocText(), Nexus = new AddonNexus { Game = "fallout4", ModId = i + 1, FileId = i + 1 }, Archive = new AddonArchive { LocalFileName = f + ".zip", Size = 1 } }).ToList(),
        }));
        var made = Path.Combine(dir, "mods", folder, "Scripts", "inject.pex"); var authors = RecordDelta.Sha256(File.ReadAllBytes(Arc("Guns")));
        bool There() => File.Exists(made) && File.ReadAllBytes(made).SequenceEqual(ru);
        void Go(bool russian = true) => TranslationDeltaService.ApplyAsync(s, m, dir, russian, CancellationToken.None).GetAwaiter().GetResult();
        Data(Row("Guns"), Row("Guns 2")); Mods("Guns", "Guns 2"); Go();
        T.True("208c at install: the copy in our folder, the author's archive as it was", There() && RecordDelta.Sha256(File.ReadAllBytes(Arc("Guns"))) == authors);
        Go(); T.True("208d a second install keeps it", There());
        Go(russian: false); T.True("208e the English version: none", !File.Exists(made));
        Mods("Guns 2"); Go(); T.True("208f the first mod is off: taken from the other one with the same file", There());
        Mods("Other"); Go(); T.True("208g both mods off: none", !File.Exists(made));
        Mods("Guns", "Guns 2"); Go();
        s.TranslateNotices = false; ScriptLines.Apply(s, m, dir); T.True("208h the switch off: English back at once, the authors' archives untouched", !File.Exists(made) && File.Exists(Arc("Guns")));
        Go(); T.True("208i ...and the next install does not bring it back", !File.Exists(made));
        s.TranslateNotices = true; ScriptLines.Apply(s, m, dir); T.True("208j the switch on: Russian again at once", There());
        File.WriteAllBytes(Arc("Guns"), Ba2("SCRIPTS/Inject.pex", Pex("x", "Other: ", "z"))); File.WriteAllBytes(Arc("Guns 2"), [1, 2, 3]); File.Delete(made); Go();
        T.True("208k another version of the script, a broken archive: stays English, the install goes on, one line in the journal", !File.Exists(made) && TranslationDeltaService.LastSkipped == 0 && File.ReadAllText(AppLog.File).Contains("script line Scripts/inject.pex: stays English"));
        File.WriteAllBytes(Arc("Guns"), Ba2("SCRIPTS/Inject.pex", src)); Go(); var was = There(); Data(); Go();
        T.True("208l the row taken out of the data (an author's request): the copy goes at the next update", was && !File.Exists(made));
        FunkyLauncher.Tests.Held.DeleteDir(dir, true);

        // the real list
        var text = File.ReadAllText(Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons", "fallout4-ru-deltas.json"));
        var td = JsonSerializer.Deserialize<TranslationDeltas>(text)!;
        T.Is("208m six scripts", string.Join(",", td.Scripts.Select(x => Path.GetFileNameWithoutExtension(x.Script)).Distinct().OrderBy(x => x, StringComparer.Ordinal)),
            "dank_armorllinject,dank_gunllinject,dank_gunllinject2,skb_enemyturretinjector,skb_enemyturretinjector2,skb_mgrebirth_enemyspawninjection");
        T.True("208n only from the mods whose authors allow changes; dank_gunllinject2 only from 87501", td.Scripts.All(x => new[] { "/87501", "/42283", "/50505", "/53660" }.Any(x.Page.EndsWith))
            && td.Scripts.Where(x => x.Script.EndsWith("dank_gunllinject2.pex")).All(x => x.Page.EndsWith("/87501")) && td.Scripts.All(x => x.Author.Length > 0));
        T.True("208o only our Russian phrases in the list, none of the author's English", td.Scripts.All(x => x.Text.Length > 5 && !x.Text.Any(char.IsAsciiLetter)) && !text.Contains("leveled list", StringComparison.OrdinalIgnoreCase));
        foreach (var lang in new[] { "ru", "en" })
        {
            Loc.Set(lang);
            T.Is($"208p the card's texts {lang}", string.Join(" ", new[] { "head", "switch", "hint", "credits", "author", "busy", "failed" }.Select(k => "notices." + k)
                .Where(k => Loc.T(k) == k || Loc.T(k).Contains('—') || lang == "en" && Loc.T(k).Any(c => c is >= 'А' and <= 'я'))), "");
        }
        Loc.Set("ru");
        const string real = @"C:\Games\FunkyPlay-Fallout4\mods";
        if (td.Scripts.Any(x => !File.Exists(Path.Combine(real, x.ModFolder, x.Ba2)))) { Console.WriteLine("  208q: no real mods here, skipped"); return; }
        var bad = new List<string>();
        foreach (var x in td.Scripts)
        {
            var b = NifFixer.ReadFromBa2(Path.Combine(real, x.ModFolder, x.Ba2), x.Script);
            if (b == null || RecordDelta.Sha256(b) != x.Source) bad.Add(x.Mod + "/" + x.Script + ": not the known script");
            else if (RecordDelta.Sha256(ScriptLines.Replace(b, x.Line, x.Text)) != x.Result) bad.Add(x.Mod + "/" + x.Script + ": another result");
        }
        T.Is("208q the real archives: all 7 rows give Funky's files byte for byte", string.Join(" | ", bad), "");
    }

    /// <summary>on Funky's PC only (FL_FO4_TR_ARCHIVES = the translators' archives): all seven give our
    /// transfer.py result byte for byte, from the archives as the player downloads them. Reads only.</summary>
    private static void Fo4TransferReal()
    {
        var dir = Environment.GetEnvironmentVariable("FL_FO4_TR_ARCHIVES");
        if (string.IsNullOrEmpty(dir)) return;
        var td = JsonSerializer.Deserialize<TranslationDeltas>(File.ReadAllText(Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons", "fallout4-ru-deltas.json")))!;
        var bad = new List<string>(); var ok = 0;
        foreach (var f in td.Files)
        {
            var ours = File.ReadAllBytes(Path.Combine(@"C:\Games\FunkyPlay-Fallout4\mods", f.ModFolder, f.Plugin));
            if (RecordDelta.Sha256(ours) != f.Source) { bad.Add(f.Plugin + ": our plugin is another version"); continue; }
            var arc = Path.Combine(dir, f.Archive2!.LocalFileName);
            if (RecordDelta.Sha256(File.ReadAllBytes(arc)) != f.Archive2.Sha256) { bad.Add(f.Plugin + ": archive checksum"); continue; }
            var tmp = Path.Combine(Path.GetTempPath(), "fl-fo4tr-" + Guid.NewGuid().ToString("N")[..6], Path.GetFileName(f.File2));
            Directory.CreateDirectory(Path.GetDirectoryName(tmp)!);
            try
            {
                if (Archives.ExtractOne(arc, f.File2, tmp) == null) { bad.Add(f.Plugin + ": no " + f.File2 + " in the archive"); continue; }
                var trb = File.ReadAllBytes(tmp);
                if (RecordDelta.Sha256(trb) != f.Source2) { bad.Add(f.Plugin + ": the translator's plugin checksum"); continue; }
                var (res, lines) = PluginTextTransfer.Transfer(ours, trb);
                if (!PluginTextTransfer.Verify(ours, res)) { bad.Add(f.Plugin + ": more than the text changed"); continue; }
                if (RecordDelta.Sha256(res) != f.Result) { bad.Add(f.Plugin + ": not transfer.py's file"); continue; }
                ok++; Console.WriteLine($"  {f.Plugin}: {lines} lines, = transfer.py");
            }
            finally { try { FunkyLauncher.Tests.Held.DeleteDir(Path.GetDirectoryName(tmp)!, true); } catch { } }
        }
        Console.WriteLine($"INFO 107 Fallout 4 transfer in the launcher's code: {ok} of {td.Files.Count} = transfer.py");
        T.Is("107 every Fallout 4 transfer gives transfer.py's file byte for byte, from the archives as downloaded", string.Join(" | ", bad), "");
    }

    /// <summary>every real RU+ delta on the author's file and the translator's file gives Funky's file byte for byte, in
    /// the launcher's code.</summary>
    private static void RuPlusReal()
    {
        var man = Environment.GetEnvironmentVariable("FL_RUPLUS_REAL");
        if (string.IsNullOrEmpty(man) || !File.Exists(man)) return;
        var all = JsonSerializer.Deserialize<Dictionary<string, string?[]>>(File.ReadAllText(man))!;
        var bad = new List<string>();
        foreach (var (plugin, v) in all)
        {
            if (v[0] == null || v[1] == null) { bad.Add(plugin + " (no basis)"); continue; }
            var bases = new List<byte[]> { File.ReadAllBytes(v[0]!), File.ReadAllBytes(v[1]!) };
            if (v.Length > 5 && v[4] != null) bases.Add(NifFixer.ReadFromBa2(v[4]!, v[5]!) ?? []); // the author's strings in his BA2
            var d = File.ReadAllBytes(v[2]!);
            var res = StringsDelta.Is(d) ? StringsDelta.Apply(d, bases) : RecordDelta.Apply(d, bases);
            if (RecordDelta.Sha256(res) != v[3])
            {
                bad.Add(plugin);
                if (Environment.GetEnvironmentVariable("FL_RUPLUS_DUMP") is { Length: > 0 } dump) File.WriteAllBytes(Path.Combine(dump, Path.GetFileName(plugin)), res);
            }
        }
        Console.WriteLine($"INFO 102 RU+ deltas in the launcher's code: {all.Count - bad.Count} of {all.Count}");
        T.Is("102 every RU+ delta gives the tool's result in the launcher's code", string.Join(", ", bad), "");
    }
}
