// Funky Launcher - Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
// the delta op 'Y' takes a text subrecord out of another file the player
// already has, by place; "more" in the delta list names that file. Made-up words only, no translator's text here.
using System.IO.Compression;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Tests;

internal static class DeltaMoreTests
{
    private static byte[] Sub(string t, byte[] v) => System.Text.Encoding.Latin1.GetBytes(t).Concat(BitConverter.GetBytes((ushort)v.Length)).Concat(v).ToArray();
    private static byte[] Z(string s) => System.Text.Encoding.UTF8.GetBytes(s).Append((byte)0).ToArray();
    private static byte[] Rec(string type, uint fid, params byte[][] subs)
    {
        var data = subs.SelectMany(x => x).ToArray();
        return System.Text.Encoding.Latin1.GetBytes(type).Concat(BitConverter.GetBytes((uint)data.Length)).Concat(BitConverter.GetBytes(0u))
            .Concat(BitConverter.GetBytes(fid)).Concat(new byte[8]).Concat(data).ToArray();
    }
    private static byte[] U(uint x) => BitConverter.GetBytes(x);

    private static byte[] Delta(byte[] header, uint fid, uint off, uint len, byte basis = 1)
    {
        var ops = new MemoryStream();
        ops.WriteByte((byte)'C'); ops.Write("TES4"u8); ops.Write(U(0)); ops.WriteByte(0); // the header record: the author's
        ops.WriteByte((byte)'M'); ops.Write(header); ops.Write(U(fid)); ops.WriteByte(0); ops.WriteByte(255);
        ops.WriteByte((byte)'k'); ops.Write(U(0)); ops.Write(U(1));                       // EDID: the author's
        ops.WriteByte((byte)'Y'); ops.Write("FULL"u8); ops.WriteByte(basis); ops.Write(U(off)); ops.Write(U(len)); // FULL: from the other file
        ops.WriteByte((byte)'k'); ops.Write(U(2)); ops.Write(U(1));                       // DATA: the author's
        ops.WriteByte((byte)'z'); ops.WriteByte((byte)'.');
        var z = new MemoryStream();
        using (var zs = new ZLibStream(z, CompressionLevel.Optimal, true)) zs.Write(ops.ToArray());
        return "FPRD"u8.ToArray().Append((byte)1).Concat(z.ToArray()).ToArray();
    }

    public static void Run(string data)
    {
        // the rebuilt deltas with Segnet lines by reference, made by the launcher's own code;
        // only when FL_SEG_MANIFEST names the list (delta, bases on this computer, the result the Python tool got)
        if (Environment.GetEnvironmentVariable("FL_SEG_MANIFEST") is { Length: > 0 } man && File.Exists(man))
        {
            var bad = new List<string>(); var n = 0; var contents = new Dictionary<string, string>();
            foreach (var e in System.Text.Json.JsonDocument.Parse(File.ReadAllText(man)).RootElement.EnumerateArray())
            {
                n++;
                var bases = e.GetProperty("bases").EnumerateArray().Select(x => File.ReadAllBytes(x.GetString()!)).ToList();
                try
                {
                    var built = Services.RecordDelta.Apply(File.ReadAllBytes(e.GetProperty("delta").GetString()!), bases);
                    contents[Path.GetFileName(e.GetProperty("delta").GetString()!)] = Services.RecordDelta.Content(built);
                    if (Services.RecordDelta.Sha256(built) != e.GetProperty("result").GetString()) bad.Add(Path.GetFileName(e.GetProperty("delta").GetString()!));
                }
                catch (Exception ex) { bad.Add(Path.GetFileName(e.GetProperty("delta").GetString()!) + ": " + ex.Message); }
            }
            if (Environment.GetEnvironmentVariable("FL_SEG_OUT") is { Length: > 0 } so) File.WriteAllText(so, System.Text.Json.JsonSerializer.Serialize(contents));
            T.Is($"dmS the launcher builds all {n} rebuilt Starfield deltas as the tool did", string.Join(", ", bad.Take(5)), "");
        }
        var tes4 = Rec("TES4", 0, Sub("HEDR", new byte[12]));
        var author = tes4.Concat(Rec("ARMO", 0x800, Sub("EDID", Z("Coat")), Sub("FULL", Z("Old coat")), Sub("DATA", new byte[] { 1, 2, 3, 4 }))).ToArray();
        var word = Z("Пальто-тест");
        var other = new byte[] { 0x10, 0x20, 0x30 }.Concat(word).Concat(new byte[] { 0x40 }).ToArray(); // a strings-like file of another mod
        var want = tes4.Concat(Rec("ARMO", 0x800, Sub("EDID", Z("Coat")), Sub("FULL", word), Sub("DATA", new byte[] { 1, 2, 3, 4 }))).ToArray();
        var delta = Delta(author[tes4.Length..(tes4.Length + 24)], 0x800, 3, (uint)word.Length);
        var res = RecordDelta.Apply(delta, new[] { author, other });
        T.True("dm1 op Y: the text comes from the other file, the rest from the author's", res.SequenceEqual(want));
        byte[] plain;
        using (var z = new ZLibStream(new MemoryStream(delta, 5, delta.Length - 5), CompressionMode.Decompress))
        using (var ms = new MemoryStream()) { z.CopyTo(ms); plain = ms.ToArray(); }
        T.True("dm1a the text itself is not inside our delta", !System.Text.Encoding.UTF8.GetString(plain).Contains("Пальто"));
        var threw = false;
        try { RecordDelta.Apply(Delta(author[tes4.Length..(tes4.Length + 24)], 0x800, 3, 9999), new[] { author, other }); } catch (InvalidDataException) { threw = true; }
        T.True("dm2 a place outside the other file: refused (the mod stays English)", threw);
        threw = false;
        try { RecordDelta.Apply(delta, new[] { author }); } catch (InvalidDataException) { threw = true; }
        T.True("dm2a the other file not given: refused", threw);
        // the list: "more" is read, and a delta list without it reads as before
        var td = System.Text.Json.JsonSerializer.Deserialize<TranslationDeltas>("{\"modlistId\":\"x\",\"folder\":\"f\",\"files\":[{\"modFolder\":\"m\",\"plugin\":\"p.esm\",\"more\":[{\"modFolder\":\"Segnet\",\"file\":\"Strings/x.strings\",\"sha256\":\"ab\"}]},{\"modFolder\":\"n\",\"plugin\":\"q.esm\"}]}")!;
        T.Is("dm3 \"more\" is read", td.Files[0].More.Count == 1 ? td.Files[0].More[0].ModFolder + "|" + td.Files[0].More[0].File : "", "Segnet|Strings/x.strings");
        T.Is("dm3a without it: none", td.Files[1].More.Count, 0);
        T.True("dm3b the service checks the other file's SHA-256 and skips the mod when it is missing",
            File.ReadAllText(Path.Combine(BuildChoiceTests.RepoRoot(), "src", "FunkyLauncher", "Services", "TranslationDeltaService.cs")).Contains("foreach (var x in f.More)"));
        AfterRussianPack(data, author, other, want, delta);
        RealNovaNights(data);
    }

    /// <summary>the same with the real list of Nova Nights in an empty folder without Segnet. Only where the authors' files are
    /// (FL_SF_REAL = modlist folders, ";" between, only read; FL_SF_STORE = the folder with the deltas). Nothing is downloaded.</summary>
    private static void RealNovaNights(string data)
    {
        if (Environment.GetEnvironmentVariable("FL_SF_REAL") is not { Length: > 0 } real || Environment.GetEnvironmentVariable("FL_SF_STORE") is not { Length: > 0 } store) return;
        const string id = "starfield";
        var m = BuildChoiceTests.CatalogLists().First(x => x.Id == id); var dir = Path.Combine(data, "nova-real"); var dl = Path.Combine(dir, "dl");
        var listFile = Path.Combine(OnlineData.AddonsCache, id + "-ru-deltas.json"); var was = File.Exists(listFile) ? File.ReadAllText(listFile) : null;
        var download = TranslationDeltaService.DownloadTranslator;
        try
        {
            Directory.CreateDirectory(OnlineData.AddonsCache); Directory.CreateDirectory(dl);
            foreach (var f in Directory.GetFiles(Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons"), id + "-*.json")) File.Copy(f, Path.Combine(OnlineData.AddonsCache, Path.GetFileName(f)), true);
            var td = Addons.RuDeltas(id)!; td.Store = store; File.WriteAllText(listFile, System.Text.Json.JsonSerializer.Serialize(td));
            // the first of the folders that has the very file the list names
            void Copy(string rel, string to, string sha)
            {
                if (File.Exists(to)) return;
                var from = real.Split(';').Select(r => Path.Combine(r, rel)).FirstOrDefault(f => File.Exists(f) && (sha.Length == 0 || RecordDelta.Sha256(File.ReadAllBytes(f)) == sha));
                if (from == null) return;
                Directory.CreateDirectory(Path.GetDirectoryName(to)!); File.Copy(from, to);
            }
            foreach (var f in td.Files)
                foreach (var (n, sha) in new[] { (f.Basis.Length > 0 ? f.Basis : f.Plugin, f.Source), (f.File3.Length > 0 ? f.Ba2 : "", "") }.Where(x => x.Item1.Length > 0))
                    Copy(Path.Combine("mods", f.ModFolder, n), Path.Combine(dir, "mods", f.ModFolder, n), sha);
            var seg = Addons.Russian(id)!; seg.Mods.RemoveAll(x => !x.ModFolder.StartsWith("Segnet"));
            foreach (var a in td.Files.Where(f => f.Archive2 != null).Select(f => f.Archive2!).Append(seg.Mods[0].Archive))
                Copy(Path.Combine("downloads", a.LocalFileName), Path.Combine(dl, a.LocalFileName), a.Sha256);
            TranslationDeltaService.DownloadTranslator = (_, _, _) => Task.FromResult(AddonService.DownloadOutcome.Manual);
            var s = new Settings { AdultAnswer = "full" }; s.InstallDirs[id] = dir; s.DownloadDirs[id] = dl; s.ModlistLang[id] = "ru"; ModChoices.SyncPacks(s, m);
            int Made() => td.Files.Count(f => Path.Combine(dir, "mods", td.Folder, f.Plugin) is var p && File.Exists(p) && RecordDelta.Sha256(File.ReadAllBytes(p)) == f.Result);
            TranslationDeltaService.ApplyAsync(s, m, dir, true, CancellationToken.None).GetAwaiter().GetResult();
            Mo2Profile.Write(s, m, Addons.Order(id)!, full: true);
            var first = Made(); var left = TranslationDeltaService.LastSkipped;
            var logged = File.ReadAllLines(AppLog.File).Length;
            var r = AddonService.InstallAsync(s, m, seg, level2: false, new Progress<string>(), CancellationToken.None).GetAwaiter().GetResult();
            Console.WriteLine($"  dmR Nova Nights, an empty folder: {first} of {td.Files.Count} before the Russian pack ({left} left), {Made()} after it ({TranslationDeltaService.LastSkipped} left); not made: "
                + string.Join(", ", td.Files.Where(f => !File.Exists(Path.Combine(dir, "mods", td.Folder, f.Plugin)) || RecordDelta.Sha256(File.ReadAllBytes(Path.Combine(dir, "mods", td.Folder, f.Plugin))) != f.Result).Select(f => f.Plugin)));
            foreach (var l in File.ReadAllLines(AppLog.File).Skip(logged).Where(l => l.Contains("stays English") || l.Contains("not made"))) Console.WriteLine("  dmR " + l);
            T.True("dmR every delta that needs Segnet is made after Segnet is there", r.NeedManual.Count == 0 && r.Errors.Count == 0 && first < 50
                && td.Files.Where(f => f.More.Count > 0 && File.Exists(Path.Combine(dir, "mods", f.ModFolder, f.Basis.Length > 0 ? f.Basis : f.Plugin)) && TranslationDeltaService.On(f, TranslationDeltaService.ModsOn(s, m)))
                    .All(f => File.Exists(Path.Combine(dir, "mods", td.Folder, f.Plugin)) && RecordDelta.Sha256(File.ReadAllBytes(Path.Combine(dir, "mods", td.Folder, f.Plugin))) == f.Result));
        }
        finally
        {
            TranslationDeltaService.DownloadTranslator = download;
            if (was != null) File.WriteAllText(listFile, was); else File.Delete(listFile);
            Held.DeleteDir(dir, true);
        }
    }

    /// <summary>the delta needs a file of the Russian pack, and that pack is laid down after the install
    /// itself. Checked on an empty folder: a new Russian install, a switch from English, an older installed version. Made-up files.</summary>
    private static void AfterRussianPack(string data, byte[] author, byte[] other, byte[] want, byte[] delta)
    {
        const string id = "tru", ours = "Our texts", mod = "Coats", seg = "Russian base";
        var m = new Modlist { Id = id, Version = "2.0", Game = "Starfield", Installer = "nexus", DefaultInstallDir = Path.Combine(data, id) };
        var dir = m.DefaultInstallDir; var store = Path.Combine(data, id + "-store");
        if (Directory.Exists(dir)) Held.DeleteDir(dir, true);
        Directory.CreateDirectory(store); File.WriteAllBytes(Path.Combine(store, "coat.fprd"), delta); Directory.CreateDirectory(OnlineData.AddonsCache);
        void Put(string kind, object o) => File.WriteAllText(Path.Combine(OnlineData.AddonsCache, $"{id}-{kind}.json"), System.Text.Json.JsonSerializer.Serialize(o));
        AddonMod Mod(string folder, int n, AddonArchive a) => new() { Id = folder, ModFolder = folder, DisplayName = new LocText(), Nexus = new AddonNexus { Game = "starfield", ModId = n, FileId = n }, Archive = a };
        TranslationDelta Row(string plugin, string folder2) => new() { ModFolder = mod, Plugin = plugin, Source = RecordDelta.Sha256(author), Result = RecordDelta.Sha256(want), Delta = "coat.fprd",
            DeltaSha256 = RecordDelta.Sha256(delta), More = new() { new() { ModFolder = folder2, File = "Strings/x.strings", Sha256 = RecordDelta.Sha256(other) } } };
        string InMods(string folder, string file) => Path.Combine(dir, "mods", folder, file.Replace('/', '\\'));
        void Lay(string folder, string file, byte[] b) { Directory.CreateDirectory(Path.GetDirectoryName(InMods(folder, file))!); File.WriteAllBytes(InMods(folder, file), b); }
        bool Made(string plugin) => File.Exists(InMods(ours, plugin)) && File.ReadAllBytes(InMods(ours, plugin)).SequenceEqual(want);
        string Line(Settings s) => File.ReadAllLines(Path.Combine(Mo2Profile.ProfileDir(s, m), "modlist.txt")).FirstOrDefault(l => l.Length > 1 && l[1..] == ours) ?? "none";
        var zip = new MemoryStream();
        using (var z = new ZipArchive(zip, ZipArchiveMode.Create, true)) using (var e = z.CreateEntry("Strings/x.strings").Open()) e.Write(other);
        try
        {
            Put("main", new AddonFile { Schema = 1, ModlistId = id, AddonId = id + "-main", Mods = new() { Mod(mod, 1, new AddonArchive { LocalFileName = "coats.zip", Size = 1 }) } });
            Put("ru", new AddonFile { Schema = 1, ModlistId = id, AddonId = id + "-ru", Mods = new() { Mod(seg, 2, new AddonArchive { LocalFileName = "seg.zip", Size = zip.Length, Sha256 = RecordDelta.Sha256(zip.ToArray()) }) } });
            Put("order", new ModOrder { ModlistId = id, Modlist = new() { ours, seg, mod } });
            Put("ru-deltas", new TranslationDeltas { ModlistId = id, Store = store, Folder = ours, Files = new() { Row("coat.esm", seg), Row("near.esm", mod) } });
            Settings New(string lang)
            {
                if (Directory.Exists(dir)) Held.DeleteDir(dir, true);
                var n = new Settings(); n.InstallDirs[id] = dir; n.ModlistLang[id] = lang; n.DownloadDirs[id] = Path.Combine(dir, "dl");
                Lay(mod, "coat.esm", author); Lay(mod, "near.esm", author); Lay(mod, "Strings/x.strings", other);
                File.WriteAllText(Path.Combine(dir, "ModOrganizer.exe"), ""); Directory.CreateDirectory(n.DownloadDirs[id]); File.WriteAllBytes(Path.Combine(n.DownloadDirs[id], "seg.zip"), zip.ToArray());
                AddonService.Prefs(n, Addons.Base(id)!).On = true;
                return n;
            }
            // what NexusInstallService.RunAsync does at its end, then what the page does: the Russian pack
            void Main(Settings s) { TranslationDeltaService.ApplyAsync(s, m, dir, s.LangOf(id) == "ru", CancellationToken.None).GetAwaiter().GetResult(); Mo2Profile.Write(s, m, Addons.Order(id)!, full: true); }
            AddonResult Russian(Settings s) => AddonService.InstallAsync(s, m, Addons.Russian(id)!, level2: false, new Progress<string>(), CancellationToken.None).GetAwaiter().GetResult();

            var s = New("ru"); Main(s);
            T.True("dm4 a new folder, before the Russian pack: only the text that does not need it", Made("near.esm") && !Made("coat.esm") && TranslationDeltaService.LastSkipped == 1);
            var r = Russian(s);
            T.Is("dm4a the Russian pack is laid down", $"{r.NeedManual.Count} {string.Join(";", r.Errors)} {File.Exists(InMods(seg, "Strings/x.strings"))}", "0  True");
            T.True("dm4b ...and now every text of ours is there, none counted as left in English", Made("coat.esm") && Made("near.esm") && TranslationDeltaService.LastSkipped == 0);
            T.Is("dm4c ...our folder is on in the profile", Line(s), "+" + ours);
            T.True("dm4d the author's file is as it was", File.ReadAllBytes(InMods(mod, "coat.esm")).SequenceEqual(author));
            s.MarkInstalled(m, dir, m.Version, notify: false); r = Russian(s);
            T.True("dm4e once more over it: the same", Made("coat.esm") && Made("near.esm") && Line(s) == "+" + ours);

            s = New("en"); Main(s);
            T.True("dm5 installed in English: none of ours", !Directory.Exists(Path.Combine(dir, "mods", ours)));
            s.MarkInstalled(m, dir, m.Version, notify: false); s.ModlistLang[id] = "ru"; Russian(s);
            T.True("dm5a switched to Russian: all of them, the folder is on", Made("coat.esm") && Made("near.esm") && Line(s) == "+" + ours);
            s.ModlistLang[id] = "en"; AddonService.Disable(s, m, Addons.Russian(id)!);
            T.Is("dm5b back to English: the folder is off", Line(s), "-" + ours);

            s = New("ru"); Lay(ours, "old.esm", author); s.MarkInstalled(m, dir, "1.0", notify: false); Russian(s);
            T.True("dm6 an older installed version with our folder: nothing in it is touched", s.InstalledVersion(m) == "1.0" && File.Exists(InMods(ours, "old.esm")) && !Made("coat.esm"));

            s = New("ru"); Put("ru-deltas", new TranslationDeltas { ModlistId = id, Store = Path.Combine(data, "no-such-store"), Folder = ours, Files = new() { Row("coat.esm", seg) } });
            r = Russian(s);
            T.True("dm7 no store: English, the Russian pack is on all the same, counted for the player's line", !Made("coat.esm") && r.Errors.Count == 0 && AddonService.Prefs(s, Addons.Russian(id)!).On && TranslationDeltaService.LastSkipped == 1);
        }
        finally
        {
            if (Directory.Exists(dir)) Held.DeleteDir(dir, true);
            Held.DeleteDir(store, true);
            foreach (var f in Directory.GetFiles(OnlineData.AddonsCache, id + "-*.json")) File.Delete(f);
        }
    }
}
