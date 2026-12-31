// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO;
using System.Text.Json.Nodes;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Tests;

/// <summary>Neon Nights 2.50, "Build it yourself": a mod switched off left its Russian translation or our
/// folder for it on, and that one's scripts broke the scripts of the whole game. On the real lists: the six mods of the chat, the
/// required mods only, every switch one by one, and a player who has such a set already, before and after Update.</summary>
internal static class NeonFollowersTests
{
    private const string Id = "neon-nights", Defaults = "Neon Nights - Defaults", Hud = "HUD Painter 14935 1.4.1 2026", Ava = "AVA_Output", Atelier = "Virtual Atelier 2987 1.6.4 2026";
    private static readonly string[] Six = { "Merc Protocol - Perk Gameplay Expansion 26751 2.13 2026", "Night City Allies - AIO 27625 1.6.12 2026", "The Grid 34592 1.0.1 (11.12)", "Load Begone 8144 3.4.0 2026", Hud, Atelier };

    public static void Run(string data)
    {
        var wasCat = Catalog.Items.ToList(); var wasLists = Addons.InstalledListsDir; var wasOf = Modlist.InstallDirOf;
        var dir = Path.Combine(data, "neon-follow");
        try
        {
            Catalog.SetForTests(BuildChoiceTests.CatalogLists());
            Directory.CreateDirectory(OnlineData.AddonsCache);
            foreach (var f in Directory.GetFiles(Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons"), Id + "-*.json").Where(f => !Path.GetFileName(f).StartsWith("neon-nights-251-")))
                File.Copy(f, Path.Combine(OnlineData.AddonsCache, Path.GetFileName(f)), true);
            Addons.InstalledListsDir = null!;
            Check(data, dir);
            Held.DeleteDir(dir, true);
            Runner(data, dir);
        }
        finally
        {
            Catalog.SetForTests(wasCat); Addons.InstalledListsDir = wasLists; Modlist.InstallDirOf = wasOf;
            if (Directory.Exists(dir)) Held.DeleteDir(dir, true);
            foreach (var f in Directory.GetFiles(OnlineData.AddonsCache, Id + "-*.json")) File.Delete(f);
        }
    }

    private static void Check(string data, string dir)
    {
        var m = Catalog.Find(Id)!;
        var mods = Addons.All(Id).SelectMany(a => a.Mods).ToList();
        var follow = mods.Where(x => x.ForMod.Count > 0).ToDictionary(x => x.ModFolder, x => x.ForMod);
        T.Is("nf1 translations that follow no mod: only the two common ones", string.Join(", ", Addons.Russian(Id)!.Mods.Where(x => x.ForMod.Count == 0).Select(x => x.ModFolder).OrderBy(x => x)), "Neon Nights - RU Names, RUSSION ONLINE RADIO 34678 3 2026");
        var known = mods.Select(x => x.ModFolder).ToHashSet();
        T.Is("nf1b every mod named by forMod and dependsOn is in the lists", string.Join(", ", mods.SelectMany(x => x.ForMod.Concat(x.DependsOn)).Where(x => !known.Contains(x)).Distinct()), "");
        var s = new Settings { AdultAnswer = "full" };
        s.InstallDirs[Id] = dir; s.DownloadDirs[Id] = Path.Combine(data, "neon-follow-dl"); s.ModlistLang[Id] = "ru";
        Modlist.InstallDirOf = x => s.InstallDir(x);
        foreach (var x in mods.Where(x => x.ModFolder.Length > 0)) Directory.CreateDirectory(Path.Combine(dir, "mods", x.ModFolder));
        Directory.CreateDirectory(Path.Combine(dir, "mods", Defaults)); Directory.CreateDirectory(Path.Combine(dir, "mods", Ava));
        File.WriteAllText(Path.Combine(dir, "ModOrganizer.exe"), "");
        T.True("nf2a \"Last update\" tells it in both languages for the step 0.1.14 to 0.1.15", m is { Version: "0.1.15", LastUpdate: { From: "0.1.14" } lu }
            && new[] { "ru", "en" }.All(l => { Loc.Set(l); return lu.Text?.ToString() is { } t && t.Contains("Virtual Atelier") && t.Contains("Dodging Fix"); }));
        Loc.Set("ru");
        var rows = ModChoices.Items(s, m).ToList();
        T.True("nf2 HUD Painter, what it needs and Virtual Atelier are required", new[] { Hud, "RedFileSystem 13378 0.16.0 2026", "RedData 14139 0.11.1 2026", Atelier }.All(f => rows.First(r => r.Folder == f).Core));
        T.True("nf2b \"Funky's modlist\" is still what a new player gets", !ModChoices.Custom(s, m));

        // ---- installed by the old lists: no links, HUD Painter a free switch
        var lists = Path.Combine(dir, ModlistRollback.ListsName); Directory.CreateDirectory(lists);
        foreach (var f in Directory.GetFiles(OnlineData.AddonsCache, Id + "-*.json"))
        {
            var n = JsonNode.Parse(File.ReadAllText(f).Replace($"\"{m.Version}\"", "\"0.0.9\""))!;
            if (n["mods"] is JsonArray a)
            {
                foreach (var x in a.Where(x => Six.Any(k => x!["forMod"] is JsonArray fm && fm.Any(v => v!.GetValue<string>() == k)))) x!.AsObject().Remove("forMod");
            }
            if (n["core"] is JsonArray c)
            {
                foreach (var x in c.Where(x => x!.GetValue<string>() is Hud or Atelier || x.GetValue<string>().StartsWith("RedFileSystem") || x.GetValue<string>().StartsWith("RedData")).ToList()) c.Remove(x);
            }
            File.WriteAllText(Path.Combine(lists, Path.GetFileName(f)), n.ToJsonString());
        }
        s.MarkInstalled(m, dir, "0.0.9", notify: false);
        foreach (var a in Addons.All(Id)) AddonService.Prefs(s, a).On = !a.AddonId.EndsWith("-heavy");
        Addons.InstalledListsDir = x => Catalog.Find(x) is { } il ? ModlistRollback.InstalledLists(s, il) : null;
        Dictionary<string, bool> Profile() => File.ReadAllLines(Path.Combine(Mo2Profile.ProfileDir(s, m), "modlist.txt")).Where(l => l.Length > 1 && l[0] is '+' or '-').GroupBy(l => l[1..]).ToDictionary(g => g.Key, g => g.First()[0] == '+');
        // what is on although every mod it follows is off: its scripts break all the others
        string Broken(Dictionary<string, bool> p) => string.Join(", ", follow.Where(f => p.GetValueOrDefault(f.Key) && !f.Value.Any(p.GetValueOrDefault)).Select(f => f.Key).Concat(p.GetValueOrDefault(Defaults) && !p.GetValueOrDefault(Hud) ? new[] { Defaults } : Array.Empty<string>())
            .Concat(p.GetValueOrDefault(Ava) && !p.GetValueOrDefault(Atelier) ? new[] { Ava } : Array.Empty<string>()).OrderBy(x => x));
        void Off(IEnumerable<string> off)
        {
            var o = off.ToHashSet(); var rules = ModRules.Of(m);
            var on = ModChoices.Items(s, m).ToDictionary(i => i.Folder, i => i.Core || i.DefaultOn, StringComparer.OrdinalIgnoreCase);
            foreach (var f in o.Where(on.ContainsKey).ToList()) if (!ModChoices.Items(s, m).First(i => i.Folder == f).Core) { foreach (var w in rules.GoOffWith(f, on)) on[w] = false; on[f] = false; }
            rules.Complete(on, on.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase));
            ModChoices.Save(s, m, on.Select(x => (x.Key, x.Value)));
        }
        void Write() => Mo2Profile.Write(s, m, Addons.Order(Id)!, full: true);
        Write();
        T.Is("nf3 the old lists, Funky's modlist: nothing is broken", Broken(Profile()), "");
        Off(Six); Write();
        var was = Profile();
        T.True("nf3b the old lists, the six mods off: their translations and our folders stay on (the mistake)", Broken(was).Split(", ").Length == 6, Broken(was));

        ModlistRollback.BeginAsync(s, m, "0.0.9", CancellationToken.None).GetAwaiter().GetResult();
        Write(); s.MarkInstalled(m, dir, m.Version, notify: false); ModlistRollback.End(s, m, true);
        var now = Profile();
        T.Is("nf4 ...after Update nothing is left without its mod", Broken(now), "");
        T.True("nf4b ...the mods the player switched off stay off, HUD Painter and Virtual Atelier are on again", Six.Where(f => f is not (Hud or Atelier)).All(f => !now[f]) && now[Hud] && now[Atelier]);

        // ---- the new lists
        foreach (var f in Six) { Off(new[] { f }); T.Is($"nf5 off: {f}", Broken(Profile()) + (f is Hud or Atelier ? "" : Profile()[f] ? " still on" : ""), ""); }
        Off(rows.Select(r => r.Folder));
        T.Is("nf6 the required mods only", Broken(Profile()), "");
        ModChoices.Save(s, m, Array.Empty<(string, bool)>()); s.ModChoices.Remove(Id); Write();
        var full = Profile();
        T.Is("nf7 Funky's modlist: the same mods as by the old lists", string.Join(", ", full.Where(x => x.Value && !Fresh.Value.Contains(x.Key) && x.Key is not (Defaults or Ava) && !x.Key.EndsWith("_separator")).Select(x => x.Key)), "", true);

        var bad = new List<string>();
        Addons.InstalledListsDir = null!;
        var free = new Settings { AdultAnswer = "full" }; free.ModlistLang[Id] = "ru"; ModChoices.SyncPacks(free, m); // nothing installed: no profile to write 500 times
        var ruleset = ModRules.Of(m); var all = rows.ToDictionary(i => i.Folder, i => i.Core || i.DefaultOn, StringComparer.OrdinalIgnoreCase); var names = all.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        ruleset.Complete(all, names);
        var asked = mods.SelectMany(x => x.ForMod.Concat(x.DependsOn)).ToHashSet(StringComparer.OrdinalIgnoreCase); // the others leave nothing behind
        var tried = rows.Where(r => !r.Core && r.DefaultOn && asked.Contains(r.Folder)).ToList();
        foreach (var r in tried)
        {
            var set = new Dictionary<string, bool>(all, StringComparer.OrdinalIgnoreCase) { [r.Folder] = false };
            foreach (var w in ruleset.GoOffWith(r.Folder, all)) set[w] = false;
            ruleset.Complete(set, names);
            free.ModChoices[Id] = set;
            var want = ModChoices.Filter(free, m);
            var on = mods.Where(want).Select(x => x.ModFolder).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var x in mods.Where(x => on.Contains(x.ModFolder)))
            {
                if (x.ForMod.Count > 0 && !x.ForMod.Any(on.Contains)) bad.Add($"{r.Folder} off, {x.ModFolder} on");
                foreach (var n in x.DependsOn.Where(n => !on.Contains(n))) bad.Add($"{r.Folder} off, {x.ModFolder} on without {n}");
            }
        }
        T.Is($"nf8 the {tried.Count} mods that others follow or need, off one by one: nothing on without the mod it follows or needs", string.Join(" ; ", bad.Distinct().Take(8)), "");
    }

    /// <summary>Runner Nights: our folders of the base pack with "forMod" (the shops of AVA, our HUD Painter settings) are on the disk already
    /// when the player switches their mod off: they go off in the profile too.</summary>
    private static void Runner(string data, string dir)
    {
        const string id = "neon-nights-251";
        foreach (var f in Directory.GetFiles(Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons"), id + "-*.json")) File.Copy(f, Path.Combine(OnlineData.AddonsCache, Path.GetFileName(f)), true);
        Addons.InstalledListsDir = null!;
        var m = Catalog.Find(id)!;
        var s = new Settings { AdultAnswer = "full" };
        s.InstallDirs[id] = dir; s.DownloadDirs[id] = Path.Combine(data, "neon-follow-dl"); s.ModlistLang[id] = "ru";
        var mods = Addons.All(id).SelectMany(a => a.Mods).ToList();
        foreach (var x in mods.Where(x => x.ModFolder.Length > 0)) Directory.CreateDirectory(Path.Combine(dir, "mods", x.ModFolder));
        File.WriteAllText(Path.Combine(dir, "ModOrganizer.exe"), "");
        foreach (var a in Addons.All(id)) AddonService.Prefs(s, a).On = true;
        s.MarkInstalled(m, dir, m.Version, notify: false);
        Dictionary<string, bool> Profile() => File.ReadAllLines(Path.Combine(Mo2Profile.ProfileDir(s, m), "modlist.txt")).Where(l => l.Length > 1 && l[0] is '+' or '-').GroupBy(l => l[1..]).ToDictionary(g => g.Key, g => g.First()[0] == '+');
        Mo2Profile.Write(s, m, Addons.Order(id)!, full: true);
        var full = Profile();
        foreach (var x in Addons.Base(id)!.Mods.Where(x => x.ForMod.Count > 0))
        {
            var rules = ModRules.Of(m);
            var on = ModChoices.Items(s, m).ToDictionary(i => i.Folder, i => i.Core || i.On, StringComparer.OrdinalIgnoreCase);
            foreach (var f in x.ForMod) { foreach (var w in rules.GoOffWith(f, on)) on[w] = false; on[f] = false; }
            ModChoices.Save(s, m, on.Select(v => (v.Key, v.Value)));
            var off = Profile();
            ModChoices.Save(s, m, ModChoices.Items(s, m).Select(i => (i.Folder, i.DefaultOn)));
            T.Is($"nf9 Runner Nights: {x.ForMod[0]} off, {x.ModFolder} goes off, and is on again with it", $"{full[x.ModFolder]} {off[x.ForMod[0]]} {off[x.ModFolder]} {Profile()[x.ModFolder]}", "True False False True");
        }
    }

    /// <summary>What is on in Funky's modlist by the approved list of 26.12.</summary>
    private static readonly Lazy<HashSet<string>> Fresh = new(() => File.ReadAllLines(Path.Combine(BuildChoiceTests.RepoRoot(), "tests", "FunkyLauncher.Tests", "Approved", Id + ".txt")).Select(l => l.TrimStart('+').Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase));
}
