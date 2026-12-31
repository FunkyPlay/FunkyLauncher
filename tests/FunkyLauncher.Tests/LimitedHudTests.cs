// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO;
using System.Text.Json;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Tests;

/// <summary>Limited HUD is off by default in both Cyberpunk builds and the player switches it on
/// himself. On the real lists: a fresh install, an installed build before and after Update, the switch, the player's choice kept
/// by the next Update. Cyber Sight in Runner Nights goes the same way. FL_LHUD_ZIP = the mod's archive: it is also unpacked the way the page does it for a mod switched on.</summary>
internal static class LimitedHudTests
{
    private const string LimitedHud = "Limited HUD 2592 (10.12)", CyberSight = "Cyber Sight 38193 0.5.0";

    public static void Run(string data)
    {
        var wasCat = Catalog.Items.ToList(); var wasLists = Addons.InstalledListsDir; var wasOf = Modlist.InstallDirOf;
        try
        {
            Catalog.SetForTests(BuildChoiceTests.CatalogLists());
            One(data, "neon-nights", "0.1.13", LimitedHud); One(data, "neon-nights-251", "0.1.16", LimitedHud); One(data, "neon-nights-251", "0.1.17", CyberSight);
        }
        finally { Catalog.SetForTests(wasCat); Addons.InstalledListsDir = wasLists; Modlist.InstallDirOf = wasOf; }
    }

    private static void One(string data, string id, string oldVersion, string Hud)
    {
        var of = id + " " + Hud.Split(' ')[0]; // the name in the messages
        Directory.CreateDirectory(OnlineData.AddonsCache);
        foreach (var f in Directory.GetFiles(Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons"), id + "-*.json"))
        {
            if (id == "neon-nights" && Path.GetFileName(f).StartsWith("neon-nights-251-")) continue;
            File.Copy(f, Path.Combine(OnlineData.AddonsCache, Path.GetFileName(f)), true);
        }
        var m = Catalog.Find(id)!;
        var dir = Path.Combine(data, "lhud-" + id);
        try
        {
            // ---- a fresh install
            Addons.InstalledListsDir = null!;
            var fresh = new Settings { AdultAnswer = "full" };
            var row = ModChoices.Items(fresh, m).FirstOrDefault(i => i.Folder == Hud);
            var hud = Addons.Base(id)!.Mods.First(x => x.ModFolder == Hud);
            T.True($"lhud {of}: a row of the mod list, off, the player can switch it", row is { On: false, DefaultOn: false, Core: false, Locked: false });
            T.True($"lhud {of}: a new player does not download it and has \"Funky's modlist\"", !ModChoices.Filter(fresh, m)(hud) && !ModChoices.Custom(fresh, m));
            T.True($"lhud {of}: no other mod needs it", !Addons.All(id).SelectMany(a => a.Mods).Any(x => x.DependsOn.Contains(Hud) || x.ForMod.Contains(Hud)));

            if (Hud == CyberSight)
            {
                long Size(Settings x) { var f = ModChoices.Filter(x, m); return Addons.Base(id)!.Mods.Where(f).Sum(y => y.Archive.Size); }
                var chosen = new Settings { AdultAnswer = "full" }; ModChoices.Save(chosen, m, ModChoices.Items(chosen, m).Select(i => (i.Folder, i.On || i.Folder == Hud)));
                T.Is($"lhud {of}: switched on by a new player: downloaded, and nothing else with it", Size(chosen) - Size(fresh), hud.Archive.Size);
                T.True($"lhud {of}: ...the old version of the mod is still among those taken out", Addons.Order(id)!.Dropped.Any(x => x.StartsWith("Cyber Sight 38193 0.3.7")) && Addons.Order(id)!.Modlist.Count(x => x.StartsWith("Cyber Sight")) == 1);
                foreach (var adult in new[] { "full", "none" })
                {
                    var model = PcMatch.For(new Settings { AdultAnswer = adult }, m)!;
                    T.True($"lhud {of}: the match to the PC never switches it on ({adult})", model.Known.Contains(Hud) && Enumerable.Range(1, 3).All(g => Enumerable.Range(1, 3).All(p => !model.Set(g, p)[Hud])));
                    T.True($"lhud {of}: ...the player's own switch stays with the next match ({adult})", model.With(model.Set(1, 1), new Dictionary<string, bool> { [Hud] = true })[Hud]);
                }
            }

            Loc.Set("ru");
            Picture(fresh, m); // FL_LHUD_PNG = a folder: the row as the player sees it

            // ---- installed before: the old lists next to the build, Limited HUD on
            var s = new Settings { AdultAnswer = "full" };
            s.InstallDirs[id] = dir; s.DownloadDirs[id] = Path.Combine(data, "lhud-dl-" + id); s.ModlistLang[id] = "ru";
            Modlist.InstallDirOf = x => s.InstallDir(x);
            foreach (var x in Addons.All(id).SelectMany(a => a.Mods).Where(x => x.ModFolder.Length > 0)) Directory.CreateDirectory(Path.Combine(dir, "mods", x.ModFolder));
            var file = Path.Combine(dir, "mods", Hud, "r6", "scripts", "x.reds"); Directory.CreateDirectory(Path.GetDirectoryName(file)!); File.WriteAllText(file, "x");
            File.WriteAllText(Path.Combine(dir, "ModOrganizer.exe"), "");
            void OldLists(string version)
            {
                var lists = Path.Combine(dir, ModlistRollback.ListsName); Directory.CreateDirectory(lists);
                foreach (var f in Directory.GetFiles(OnlineData.AddonsCache, id + "-*.json"))
                {
                    if (id == "neon-nights" && Path.GetFileName(f).StartsWith("neon-nights-251-")) continue;
                    File.WriteAllText(Path.Combine(lists, Path.GetFileName(f)), File.ReadAllText(f).Replace($"\"{m.Version}\"", $"\"{version}\""));
                }
            }
            OldLists(oldVersion);
            var oldOrder = Path.Combine(dir, ModlistRollback.ListsName, id + "-order.json");
            var node = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(oldOrder))!;
            var offs = node["modlistOff"]!.AsArray(); offs.Remove(offs.First(x => x!.GetValue<string>() == Hud));
            File.WriteAllText(oldOrder, node.ToJsonString());
            s.MarkInstalled(m, dir, oldVersion, notify: false);
            foreach (var a in Addons.All(id)) AddonService.Prefs(s, a).On = !a.AddonId.EndsWith("-heavy"); // Funky's modlist: without Ultra
            Addons.InstalledListsDir = x => Catalog.Find(x) is { } il ? ModlistRollback.InstalledLists(s, il) : null;
            Dictionary<string, bool> Profile() => File.ReadAllLines(Path.Combine(Mo2Profile.ProfileDir(s, m), "modlist.txt")).Where(l => l.Length > 1 && l[0] is '+' or '-')
                .GroupBy(l => l[1..]).ToDictionary(g => g.Key, g => g.First()[0] == '+');
            string Changed(Dictionary<string, bool> a, Dictionary<string, bool> b) => string.Join(" | ", a.Keys.Union(b.Keys)
                .Where(k => !a.TryGetValue(k, out var x) || !b.TryGetValue(k, out var y) || x != y).Select(k => k + (b.TryGetValue(k, out var y) ? y ? " on" : " off" : " gone")));

            Mo2Profile.Write(s, m, Addons.Order(id)!, full: true);
            var before = Profile();
            T.True($"lhud {of}: installed {oldVersion}: the mod is on and stays on until Update, Update is offered", before[Hud] && s.NeedsUpdate(m)
                && ModChoices.Items(s, m).First(i => i.Folder == Hud) is { On: true, DefaultOn: true });

            void Update(string from)
            {
                ModlistRollback.BeginAsync(s, m, from, CancellationToken.None).GetAwaiter().GetResult();
                Mo2Profile.Write(s, m, Addons.Order(id)!, full: true);
                s.MarkInstalled(m, dir, m.Version, notify: false);
                ModlistRollback.End(s, m, true);
            }
            Update(oldVersion);
            var after = Profile();
            T.Is($"lhud {of}: Update switches off this mod and nothing else", Changed(before, after), Hud + " off");
            T.True($"lhud {of}: ...its files stay on disk, no Update any more", File.Exists(file) && !s.NeedsUpdate(m));

            // ---- the player switches it on: only it changes, and the next Update keeps it
            ModChoices.Save(s, m, new[] { (Hud, true) });
            T.Is($"lhud {of}: switched on in the mod list: on in the profile, nothing else changes", Changed(after, Profile()), Hud + " on");
            T.True($"lhud {of}: ...the mod is wanted now", AddonService.Wanted(s, m, Addons.Base(id)!, true).Any(x => x.ModFolder == Hud));
            OldLists("0.0.9"); s.MarkInstalled(m, dir, "0.0.9", notify: false);
            Update("0.0.9");
            T.True($"lhud {of}: the next Update keeps the player's choice", Profile()[Hud] && s.InstalledVersion(m) == m.Version);
            ModChoices.Save(s, m, new[] { (Hud, false) });
            T.True($"lhud {of}: switched off again: off, \"Funky's modlist\" is back", !Profile()[Hud] && !ModChoices.Custom(s, m));

            if (Hud == CyberSight) // ---- a build installed when the mod was not in the lists at all: Update brings it switched off, not downloaded
            {
                OldLists("0.1.17"); s.ModChoices.Remove(id);
                foreach (var name in new[] { "-order.json", "-main.json" })
                {
                    var f = Path.Combine(dir, ModlistRollback.ListsName, id + name);
                    var n = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(f))!;
                    if (name == "-main.json") { var mods = n["mods"]!.AsArray(); mods.Remove(mods.First(x => x!["modFolder"]!.GetValue<string>() == Hud)); }
                    else foreach (var key in new[] { "modlist", "modlistOff" }) { var l = n[key]!.AsArray(); l.Remove(l.First(x => x!.GetValue<string>() == Hud)); }
                    File.WriteAllText(f, n.ToJsonString());
                }
                Held.DeleteDir(Path.Combine(dir, "mods", Hud), true);
                foreach (var f in new[] { Path.Combine(Mo2Profile.ProfileDir(s, m), "modlist.txt"), Path.Combine(dir, "funkylauncher-mods.txt") }.Where(File.Exists)) // this player never had it
                    File.WriteAllLines(f, File.ReadAllLines(f).Where(l => l.TrimStart('+', '-') != Hud).ToList());
                s.MarkInstalled(m, dir, "0.1.17", notify: false);
                Mo2Profile.Write(s, m, Addons.Order(id)!, full: true);
                var none = Profile();
                T.True($"lhud {of}: installed before the mod came: not in the list", !none.ContainsKey(Hud) && !ModChoices.Items(s, m).Any(i => i.Folder == Hud));
                Update("0.1.17");
                T.True($"lhud {of}: ...after Update it is a row, off, not downloaded", ModChoices.Items(s, m).First(i => i.Folder == Hud) is { On: false, DefaultOn: false }
                    && !AddonService.Wanted(s, m, Addons.Base(id)!, true).Any(x => x.ModFolder == Hud) && !Profile().GetValueOrDefault(Hud));
                T.Is($"lhud {of}: ...no other mod changes", Changed(none, Profile()).Replace(Hud + " off", ""), "");
            }

            // ---- never downloaded, switched on: it comes by itself from the archive
            if (Environment.GetEnvironmentVariable("FL_LHUD_ZIP") is not { Length: > 0 } zip || Path.GetFileName(zip) != hud.Archive.LocalFileName) { Console.WriteLine($"  lhud {id}: no archive here, the unpacking is skipped"); return; }
            if (Directory.Exists(Path.Combine(dir, "mods", Hud))) Held.DeleteDir(Path.Combine(dir, "mods", Hud), true);
            Directory.CreateDirectory(s.DownloadsDir(m)); File.Copy(zip, Path.Combine(s.DownloadsDir(m), hud.Archive.LocalFileName), true);
            ModChoices.Save(s, m, new[] { (Hud, true) });
            var pack = JsonSerializer.Deserialize<AddonFile>(JsonSerializer.Serialize(Addons.Base(id)!))!; pack.Mods.RemoveAll(x => x.ModFolder != Hud);
            var r = AddonService.InstallAsync(s, m, pack, level2: true, new Progress<string>(), CancellationToken.None).GetAwaiter().GetResult();
            var got = Path.Combine(dir, "mods", Hud);
            T.Is($"lhud {of}: not on disk, switched on: all its files are unpacked and it is on",
                $"manual {r.NeedManual.Count}, errors {string.Join(";", r.Errors)}, missing {hud.Install.Map.Count(x => !File.Exists(Path.Combine(got, x[1])))}, on {Profile()[Hud]}", "manual 0, errors , missing 0, on True");
        }
        finally
        {
            if (Directory.Exists(dir)) Held.DeleteDir(dir, true);
            foreach (var f in Directory.GetFiles(OnlineData.AddonsCache, id + "-*.json")) File.Delete(f);
        }
    }

    private static void Picture(Settings s, Modlist m)
    {
        if (Environment.GetEnvironmentVariable("FL_LHUD_PNG") is not { Length: > 0 } to) return;
        Exception? error = null;
        var th = new Thread(() =>
        {
            try
            {
                var app = System.Windows.Application.Current ?? new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown };
                var xaml = File.ReadAllText(Path.Combine(BuildChoiceTests.RepoRoot(), "src", "FunkyLauncher", "App.xaml"));
                int from = xaml.IndexOf("<Application.Resources>") + "<Application.Resources>".Length, end = xaml.IndexOf("</Application.Resources>");
                app.Resources = (System.Windows.ResourceDictionary)System.Windows.Markup.XamlReader.Parse(
                    "<ResourceDictionary xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" "
                    + "xmlns:v=\"clr-namespace:FunkyLauncher.Views;assembly=FunkyLauncher\">" + xaml[from..end] + "</ResourceDictionary>");
                foreach (var lang in new[] { "ru", "en" })
                {
                    Loc.Set(lang);
                    var rows = ModChoices.Items(s, m).Where(i => i.Name.StartsWith("Li", StringComparison.OrdinalIgnoreCase)).Select(i => i.Folder).ToList();
                    var (body, bg, w, h) = Views.ModsWindow.ForShots(s, m, rows);
                    var host = new System.Windows.Controls.Border { Background = bg, Child = body, Width = w, Height = h };
                    host.Measure(new(w, h)); host.Arrange(new(0, 0, w, h)); host.UpdateLayout();
                    var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap((int)w, (int)h, 96, 96, System.Windows.Media.PixelFormats.Pbgra32); bmp.Render(host);
                    var png = new System.Windows.Media.Imaging.PngBitmapEncoder(); png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
                    using var f = File.Create(Path.Combine(to, $"{m.Id}-{lang}.png")); png.Save(f);
                }
            }
            catch (Exception e) { error = e; }
            finally { Loc.Set("ru"); System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        });
        th.SetApartmentState(ApartmentState.STA); th.Start(); th.Join();
        T.True($"lhud {m.Id}: the picture of the mod list", error == null, error?.ToString() ?? "");
    }
}
