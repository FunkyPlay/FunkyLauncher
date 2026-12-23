// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using FunkyLauncher.Core;
using FunkyLauncher.Services;
using FunkyLauncher.Services.Build;

namespace FunkyLauncher.Tests;

/// <summary>the Russian voice-over of Cyberpunk: the note before PLAY, the repair of DreamVoice with one switch, its place
/// in the order. The real file is never in the repository: FL_DREAMVOICE (the authors' archive), FL_DREAMVOICE_FIXED (the folder of the
/// copy Funky plays with) and FL_CP_GAME (a folder with bin\x64\oo2ext_7_win64.dll) add the checks against it; read only.</summary>
public static class VoiceTests
{
    public static void Run(string data)
    {
        foreach (var lang in new[] { "ru", "en" })
        {
            Loc.Set(lang);
            foreach (var k in new[] { "voice.nobase", "voice.nobase.hint", "voice.nobase.play", "voice.dv.fixed", "voice.dv.original", "voice.dv.toorig", "voice.dv.tofix", "voicefix.head", "voicefix.switch", "voicefix.hint", "voicefix.credit" })
                T.True($"212 text {lang} {k}", Loc.T(k) != k && !Loc.T(k).Contains('—') && (lang == "ru" || !Loc.T(k).Any(c => c is >= 'А' and <= 'я')), Loc.T(k));
        }
        Loc.Set("ru");
        // words never said about it
        foreach (var k in new[] { "voice.dv.fixed", "voice.dv.original", "voicefix.switch", "voicefix.hint", "voicefix.credit" })
            T.True($"212e {k}: nothing Legal forbade", !new[] { "исправ", "входит", "разрешени", "одобр", "наша озвучка" }.Any(x => Loc.T(k).Contains(x, StringComparison.OrdinalIgnoreCase)), Loc.T(k));
        var dir = Path.Combine(data, "voice");
        if (Directory.Exists(dir)) FunkyLauncher.Tests.Held.DeleteDir(dir, true);
        Directory.CreateDirectory(dir);
        Switch();
        Archive(dir);
        Place(data, dir);
        NoVoice(dir);
        Real(dir);
    }

    /// <summary>«Чиним без письма»: on for both variants.</summary>
    private static void Switch()
    {
        foreach (var id in new[] { "neon-nights", "neon-nights-251" })
        {
            var v = BuildChoiceTests.CatalogLists().First(m => m.Id == id).VoiceFile!;
            T.True($"212a {id}: the repair is switched on in the data", v.Repair);
            T.Is($"212b {id}: the place in the order is known", v.Under, "Neon Nights - Defaults");
            T.True($"212c {id}: that mod is in the order list", File.ReadAllText(Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons", id + "-order.json")).Contains($"\"{v.Under}\""));
        }
        T.True("212d not in the data = off", !new VoiceFile().Repair);
    }

    /// <summary>A small archive with these files (each "packed" as plain bytes).</summary>
    private static byte[] Make(params (string Path, byte[] Data)[] files)
    {
        // one-file archives joined: the launcher's own writer gives the layout, the table is put together here
        var t = new MemoryStream(); var w = new BinaryWriter(t);
        var body = new MemoryStream(); body.Write(new byte[172]);
        w.Write((uint)files.Length); w.Write((uint)files.Length); w.Write(0u);
        var segs = new List<(long, int)>();
        for (var i = 0u; i < files.Length; i++)
        {
            w.Write(RedArchive.Fnv1a64(files[i].Path)); w.Write(0L); w.Write(0u); w.Write(i); w.Write(i + 1); w.Write(0u); w.Write(0u); w.Write(new byte[20]);
            segs.Add((body.Position, files[i].Data.Length)); body.Write(files[i].Data);
        }
        foreach (var (at, n) in segs) { w.Write(at); w.Write(n); w.Write(n); }
        var table = t.ToArray();
        var pos = body.Length;
        var o = new MemoryStream(); var h = new BinaryWriter(o);
        var size = 16 + table.Length;
        var total = (pos + size + 4095) / 4096 * 4096;
        h.Write(0x52414452u); h.Write(12u); h.Write(pos); h.Write(size); h.Write(0L); h.Write(0u); h.Write(total);
        h.Write(body.ToArray(), 40, (int)pos - 40);
        h.Write(8u); h.Write(table.Length + 8); h.Write(RedArchive.Crc64(table)); h.Write(table);
        h.Write(new byte[total - o.Length]);
        return o.ToArray();
    }

    private static (VoiceFile V, string File, byte[] Was) Fake(string dir, string name)
    {
        var files = VoiceRepair.Drop.Append(VoiceRepair.CantoTable).Append(@"ep1\localization\ru-ru\vo\a.wem").Append(@"ep1\localization\ru-ru\voiceovermap_holocall.json")
            .Select((p, i) => (p, Enumerable.Repeat((byte)(i + 1), 50 + i).ToArray())).ToArray();
        var f = Path.Combine(dir, name, "Voice_v1.archive");
        Directory.CreateDirectory(Path.GetDirectoryName(f)!);
        var bytes = Make(files);
        File.WriteAllBytes(f, bytes);
        return (new VoiceFile { Name = "Voice_v1.archive", Size = bytes.Length, Sha256 = RecordDelta.Sha256(bytes), Repair = true, ModName = "Voice", Folder = "archive/pc/mod", NamePrefix = "Voice_v" }, f, bytes);
    }

    private static void Archive(string dir)
    {
        var (v, f, was) = Fake(dir, "a");
        T.Is("213 the archive is read: old tables, the table of Phantom Liberty", $"{RedArchive.Count(f, VoiceRepair.Drop)},{RedArchive.Count(f, new[] { VoiceRepair.CantoTable })}", "7,1");
        VoiceRepair.Apply(f, v, null, true);
        T.Is("213a the seven old tables are out, the voices and Phantom Liberty's tables stay",
            $"{RedArchive.Count(f, VoiceRepair.Drop)},{RedArchive.Count(f, new[] { VoiceRepair.CantoTable, @"ep1\localization\ru-ru\vo\a.wem", @"EP1/localization/ru-ru/voiceovermap_holocall.json" })}", "0,3");
        T.True("213b the data of the files is untouched", File.ReadAllBytes(f).AsSpan(40, 600).SequenceEqual(was.AsSpan(40, 600)));
        var once = File.ReadAllBytes(f);
        VoiceRepair.Apply(f, v, null, true);
        T.True("213c a second time changes nothing", File.ReadAllBytes(f).AsSpan().SequenceEqual(once));
        v.Repair = false;
        VoiceRepair.Undo(f, v);
        T.True("213d switched off: the authors' file is back byte for byte", File.ReadAllBytes(f).AsSpan().SequenceEqual(was));

        // the PC went off in the middle of writing the table
        v.Repair = true;
        var torn = File.ReadAllBytes(f); for (var i = torn.Length - 2000; i < torn.Length; i++) torn[i] = 7;
        BitConverter.GetBytes(1L).CopyTo(torn, 32);
        File.WriteAllBytes(f, torn);
        VoiceRepair.Apply(f, v, null, true);
        T.Is("213e a half-written table is put back and done anew", RedArchive.Good(f) + "," + RedArchive.Count(f, VoiceRepair.Drop), "True,0");

        // another file of the same name (a new version of the authors, a copy changed by someone): never touched
        var (v2, f2, was2) = Fake(dir, "b");
        v2.Sha256 = new string('a', 64);
        VoiceRepair.Apply(f2, v2, null, true);
        T.True("213f a file we do not know is left as it is", File.ReadAllBytes(f2).AsSpan().SequenceEqual(was2));
        VoiceRepair.Undo(f2, v2);
        T.True("213g nothing put right here: switching off does nothing", File.ReadAllBytes(f2).AsSpan().SequenceEqual(was2));
        File.WriteAllText(f2, "not an archive");
        VoiceRepair.Apply(f2, v2, null, true);
        T.True("213h not an archive at all: no error, left as it is", File.ReadAllText(f2) == "not an archive");

        // the same file in another modlist by a hard link keeps its bytes
        var (v3, f3, was3) = Fake(dir, "c");
        var other = Path.Combine(dir, "c", "other.archive");
        T.True("213i a hard link made", HardLink.TryCreate(other, f3));
        VoiceRepair.Apply(f3, v3, null, true);
        T.True("213j the other modlist's file keeps its bytes", File.ReadAllBytes(other).AsSpan().SequenceEqual(was3) && RedArchive.Count(f3, VoiceRepair.Drop) == 0);
        T.True("213k a broken voice table is refused, not guessed at", VoiceTable.Without(new byte[500], VoiceRepair.Canto) == null && VoiceTable.Without(was, VoiceRepair.Canto) == null);
    }

    /// <summary>The place in the order and the switch on the way of PLAY: both copies, the store and the modlist.</summary>
    private static void Place(string data, string dir)
    {
        var m = BuildChoiceTests.CatalogLists().First(x => x.Id == "neon-nights-251");
        var (v, f, was) = Fake(dir, "d");
        v.Under = "Neon Nights - Defaults"; v.Folder = "archive/pc/mod"; m.VoiceFile = v;
        var s = new Settings();
        var inst = Path.Combine(dir, "modlist");
        s.SetInstallDir(m, inst);
        var prof = Path.Combine(inst, "profiles", m.Mo2Profile);
        Directory.CreateDirectory(prof); Directory.CreateDirectory(Path.Combine(inst, "mods"));
        var list = Path.Combine(prof, "modlist.txt");
        var lines = new[] { "# managed", "+Top", "+Neon Nights - Defaults", "+SpeedometerFixesRUS" };
        File.WriteAllLines(list, lines);
        var info = ModlistInfo.Of(s, m);
        var items = Catalog.Items.ToList();
        Catalog.SetForTests(new() { m });
        try
        {
            v.Repair = false;
            var prep = Path.Combine(dir, "prep", "archive", "pc", "mod"); Directory.CreateDirectory(prep);
            File.Copy(f, Path.Combine(prep, v.Name));
            OwnMods.AddPrepared(info, v.ModName, Path.Combine(dir, "prep"));
            string Order() => string.Join("|", File.ReadAllLines(list));
            T.Is("214 switched off: on top, as before", Order(), "# managed|+[Мой] Voice|+Top|+Neon Nights - Defaults|+SpeedometerFixesRUS");
            var copies = OwnMods.Folders(info, v.ModName).Select(x => Path.Combine(x, "archive", "pc", "mod", v.Name)).ToList();
            VoiceRepair.Run(info, m);
            T.True("214i Project Capricorn is looked up in the profile", !VoiceRepair.CapricornOn(info));
        T.True("214a switched off: neither copy is changed", copies.Count == 2 && copies.All(c => File.ReadAllBytes(c).AsSpan().SequenceEqual(was)));
            v.Repair = true;
            OwnMods.Apply(info);
            T.Is("214b switched on: right under the mod it has in Funky's profile", Order(), "# managed|+Top|+Neon Nights - Defaults|+[Мой] Voice|+SpeedometerFixesRUS");
            VoiceRepair.Run(info, m);
            T.True("214c switched on: a voice-over put in earlier is put right in both places", copies.All(c => RedArchive.Count(c, VoiceRepair.Drop) == 0));
            File.WriteAllLines(list, lines.Where(l => !l.Contains("Defaults")));
            OwnMods.Apply(info);
            T.Is("214d that mod is not in the order: on top, as before", Order(), "# managed|+[Мой] Voice|+Top|+SpeedometerFixesRUS");
            VoiceRepair.Choose(s, false);
            T.True("214f \"Restore the original\": both copies are the author's file", copies.All(c => File.ReadAllBytes(c).AsSpan().SequenceEqual(was)));
            VoiceRepair.Run(info, m, s);
            T.True("214g ...and the next PLAY leaves it so", copies.All(c => File.ReadAllBytes(c).AsSpan().SequenceEqual(was)));
            VoiceRepair.Choose(s, true);
            T.True("214h \"Apply the fixes again\"", copies.All(c => RedArchive.Count(c, VoiceRepair.Drop) == 0));
            // the error report: nothing of the voice-over in it, neither the copy nor the table kept aside
            var rep = ReportService.CreateAsync(s, m, CancellationToken.None, dir).GetAwaiter().GetResult();
            using (var z = System.IO.Compression.ZipFile.OpenRead(rep))
                T.Is("214j nothing of the voice-over goes into the error report", string.Join(",", z.Entries.Select(e => e.FullName).Where(n => n.EndsWith(".archive") || n.EndsWith(".table") || n.Contains("voice-fix") || n.Contains("ownmods"))), "");
            // switched off for everyone by the list from the internet
            VoiceRepair.AfterCatalog(s);
            T.True("214k the switch in the data is on: the start of the launcher puts nothing back", copies.All(c => RedArchive.Count(c, VoiceRepair.Drop) == 0));
            var online = System.Text.Json.JsonSerializer.Deserialize<VoiceFile>("{\"name\":\"Voice_v1.archive\",\"modName\":\"Voice\",\"folder\":\"archive/pc/mod\",\"sha256\":\"" + v.Sha256 + "\"}")!;
            online.Size = v.Size; m.VoiceFile = online;
            VoiceRepair.AfterCatalog(s);
            T.True("214e switched off in the data: at the start both copies are the author's file again, no PLAY needed", !online.Repair && copies.All(c => File.ReadAllBytes(c).AsSpan().SequenceEqual(was)));
        }
        finally { OwnMods.List(m.Id).Clear(); Catalog.SetForTests(items); }
    }

    private static void NoVoice(string dir)
    {
        const string id = "neon-nights-251";
        Directory.CreateDirectory(OnlineData.AddonsCache);
        foreach (var x in Directory.GetFiles(Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons"), id + "-*.json")) File.Copy(x, Path.Combine(OnlineData.AddonsCache, Path.GetFileName(x)), true);
        var m = BuildChoiceTests.CatalogLists().First(x => x.Id == id);
        var game = Path.Combine(dir, "game");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(game, m.GameExePath))!);
        File.WriteAllText(Path.Combine(game, m.GameExePath), "");
        T.True("215 the game folder is picked", GameFolders.Pick(m, game));
        var s = new Settings();
        var ru = AddonService.Prefs(s, Addons.Russian(id)!);
        ru.On = true;
        T.True("215a the Russian version, no Russian voices in the game: said before PLAY", VoiceImport.SayNoVoice(s, m));
        ru.On = false;
        T.True("215b the English version: nothing is said", !VoiceImport.SayNoVoice(s, m));
        ru.On = true;
        var voice = Path.Combine(game, m.VoiceFile!.NeedsGameFile.Replace('/', '\\'));
        Directory.CreateDirectory(Path.GetDirectoryName(voice)!);
        File.WriteAllText(voice, "");
        T.True("215c the voices are there: nothing is said", !VoiceImport.SayNoVoice(s, m));
        T.True("215d a game without a voice-over in the data: nothing is said", !VoiceImport.SayNoVoice(s, new Modlist { Id = id }));
        GameFolders.ForgetForTests();
    }

    /// <summary>The real voice-over: a stand-in with its file table and its voice table at their places and nothing else (the 1.2 GB of
    /// recordings are not copied), the result compared with the copy Funky plays with.</summary>
    private static void Real(string dir)
    {
        var (orig, fixedDir, game) = (Environment.GetEnvironmentVariable("FL_DREAMVOICE"), Environment.GetEnvironmentVariable("FL_DREAMVOICE_FIXED"), Environment.GetEnvironmentVariable("FL_CP_GAME"));
        if (!File.Exists(orig) || !Directory.Exists(fixedDir) || GamePacking.Library(game) == null) { Console.WriteLine("216 the real DreamVoice: not checked (FL_DREAMVOICE, FL_DREAMVOICE_FIXED, FL_CP_GAME)"); return; }
        var v = BuildChoiceTests.CatalogLists().First(x => x.Id == "neon-nights-251").VoiceFile!;
        T.Is("216 the authors' file is the one in the data", new FileInfo(orig).Length, v.Size);
        var ends = RedArchive.Ends(orig)!;
        var piece = RedArchive.Piece(orig, VoiceRepair.CantoTable)!.Value;
        var f = Path.Combine(dir, "real", v.Name);
        Directory.CreateDirectory(Path.GetDirectoryName(f)!);
        File.WriteAllText(f, "");
        Sparse(f);
        var at = Find(orig, piece.Packed);
        using (var o = new FileStream(f, FileMode.Open, FileAccess.Write))
        {
            o.Write(ends, 0, 40);
            o.Position = at; o.Write(piece.Packed);
            o.Position = v.Size - (ends.Length - 40); o.Write(ends, 40, ends.Length - 40);
        }
        VoiceRepair.NoChecksumForTests = true; // the recordings are holes here; the checksum is tested by 213f
        VoiceRepair.Apply(f, v, Path.Combine(dir, "no-game"), true);
        T.Is("216a no library of the game: the old tables go, the Canto table waits", $"{RedArchive.Count(f, VoiceRepair.Drop)},{RedArchive.Count(f, new[] { VoiceRepair.CantoTable })},{File.Exists(VoiceRepair.TableArchive(f))}", "0,1,False");
        VoiceRepair.Apply(f, v, game, true);
        var his = Path.Combine(fixedDir, v.Name);
        T.True("216b the file table is the same bytes as in the copy Funky plays with", RedArchive.Ends(f)!.AsSpan().SequenceEqual(RedArchive.Ends(his)), $"{new FileInfo(f).Length} / {new FileInfo(his).Length}");
        // his has the time it was packed in the table (and so another checksum of the table): the only two fields left out
        static byte[] NoTime(string a)
        {
            var b = File.ReadAllBytes(a);
            var at = (int)BitConverter.ToInt64(b, 8);
            Array.Clear(b, at + 8, 8); Array.Clear(b, at + 16 + 12 + 8, 8);
            return b;
        }
        T.True("216c the small archive with the voice table is the same but for the time it was packed", File.Exists(VoiceRepair.TableArchive(f)) && RedArchive.Good(VoiceRepair.TableArchive(f))
            && NoTime(VoiceRepair.TableArchive(f)).AsSpan().SequenceEqual(NoTime(VoiceRepair.TableArchive(his))));
        VoiceRepair.Apply(f, v, game, false);
        T.Is("216e Project Capricorn switched off: the Canto lines are back, the old tables stay out", $"{RedArchive.Count(f, VoiceRepair.Drop)},{RedArchive.Count(f, new[] { VoiceRepair.CantoTable })},{File.Exists(VoiceRepair.TableArchive(f))}", "0,1,False");
        VoiceRepair.Apply(f, v, game, true);
        T.True("216f on again: the same bytes as Funky's", RedArchive.Ends(f)!.AsSpan().SequenceEqual(RedArchive.Ends(his)));
        VoiceRepair.Undo(f, v);
        T.True("216d switched off: the authors' table is back, the small archive is gone", RedArchive.Ends(f)!.AsSpan().SequenceEqual(ends) && !File.Exists(VoiceRepair.TableArchive(f)));
        VoiceRepair.NoChecksumForTests = false;
        File.Delete(f);
    }

    private static long Find(string archive, byte[] piece)
    {
        using var s = new FileStream(archive, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var at = RedArchive.PlaceOf(s, VoiceRepair.CantoTable);
        var b = new byte[piece.Length]; s.Position = at; s.ReadExactly(b);
        T.True("216 the voice table is read from its place", b.AsSpan().SequenceEqual(piece));
        return at;
    }

    /// <summary>The holes of the stand-in take no disk space.</summary>
    private static void Sparse(string f)
    {
        using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("fsutil", $"sparse setflag \"{f}\"") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true })!;
        p.WaitForExit();
    }
}
