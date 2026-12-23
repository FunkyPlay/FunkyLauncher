// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>
/// Developer test without the window (also --extract, --gta, --report and others below): "--test-install &lt;modlistId&gt; &lt;folder&gt; [ru|en] [hd] [adult]" installs a
/// Nexus-list modlist (Starfield) exactly like the INSTALL button and writes everything into &lt;folder&gt;.log.
/// Use with FUNKYLAUNCHER_DATA=&lt;throwaway folder&gt; so the player's settings stay untouched, and FUNKYLAUNCHER_RECORD
/// to collect the archive hashes of a list still being prepared. Exit code 0 = installed.
/// </summary>
public static class TestInstall
{
    public static bool Is(string[] args) => Array.IndexOf(args, "--test-install") >= 0;

    /// <summary>the tests that read and save the settings never start on the player's real ones.</summary>
    internal static bool NeedsTestData(string[] args) =>
        args.Length < 2 || args[1] is not ("--extract" or "--gta" or "--gta-restore" or "--authorize-url" or "--own-folder" or "--patcher");

    public static async Task<int> RunAsync(string[] args)
    {
        if (NeedsTestData(args) && Environment.GetEnvironmentVariable("FUNKYLAUNCHER_DATA") is not { Length: > 0 }) return 2;
        // "--test-install --extract <archive> <folder>": unpack one archive exactly like an install does
        if (args.Length >= 4 && args[1] == "--extract")
        {
            try { await Archives.ExtractAsync(args[2], args[3], CancellationToken.None); return 0; }
            catch (Exception ex) { SafeFile.WriteAllText(args[3].TrimEnd('\\') + ".error.txt", ex.ToString()); return 1; }
        }
        // "--test-install --gta <game folder copy> <downloads> <0|1|2>": install GTA V mods like the INSTALL button; "--gta-restore <game>"
        if (args.Length >= 5 && args[1] == "--gta")
        {
            var glog = Path.GetFullPath(args[2]).TrimEnd(Path.DirectorySeparatorChar) + ".gta.log";
            try
            {
                var plan = GtaInstallService.MakePlan(args[2], args[3], int.Parse(args[4])) ?? throw new InvalidOperationException("no packs");
                var lines = new List<string> { $"nve: {plan.Nve}, install {plan.Install.Count}" };
                lines.AddRange(plan.Manual.Select(x => $"manual: {x.Mod.Id} done={x.Done} required={x.Required}"));
                if (plan.Blocking.Any()) { lines.Add("BLOCKED"); SafeFile.WriteAllLines(glog, lines); return 2; }
                var r = await GtaInstallService.InstallAsync(args[2], args[3], plan, new Progress<string>(t => { lock (glog) SafeFile.AppendAllText(glog + ".progress", t + Environment.NewLine); }), CancellationToken.None);
                lines.Add($"installed {r.Installed}, manual {r.NeedManual.Count}, errors {r.Errors.Count}, skipped {r.Skipped.Count}");
                lines.AddRange(r.NeedManual.Select(m => "need manual: " + m.ModName));
                lines.AddRange(r.Errors.Select(e => "error: " + e));
                lines.AddRange(r.Skipped.Select(e => "skipped: " + e));
                SafeFile.WriteAllLines(glog, lines);
                return r.Errors.Count == 0 ? 0 : 1;
            }
            catch (Exception ex) { SafeFile.WriteAllText(glog, ex.ToString()); return 1; }
        }
        if (args.Length >= 3 && args[1] == "--gta-restore")
        {
            var (rm, rs, errs) = GtaInstallService.Restore(args[2]);
            SafeFile.WriteAllLines(Path.GetFullPath(args[2]).TrimEnd(Path.DirectorySeparatorChar) + ".restore.log",
                new[] { $"removed {rm}, restored {rs}" }.Concat(errs));
            return errs.Count == 0 ? 0 : 1;
        }
        // "--test-install --authorize-url <wabbajack logs folder> <out file>": the Nexus login link the launcher would offer
        if (args.Length >= 4 && args[1] == "--authorize-url")
        {
            SafeFile.WriteAllText(args[3], PlayService.AuthorizeUrl(args[2], DateTime.MinValue.AddDays(1)) ?? "none");
            return 0;
        }
        // "--test-install --own-folder <modlistId> <folder> <mod folder>": lay down one of our own mod folders from the launcher's files
        if (args.Length >= 5 && args[1] == "--own-folder")
        {
            var errs = new List<string>();
            var ok = Addons.Order(args[2]) is { } o && NexusInstallService.ExtractOwnFolder(args[3], o, args[4], errs);
            if (errs.Count > 0) SafeFile.WriteAllText(args[3].TrimEnd('\\') + ".error.txt", string.Join("\n", errs));
            return ok ? 0 : 1;
        }
        // "--test-install --profile <modlistId> <install folder>": write the MO2 profile (and our fixes) like after an install
        // "--test-install --ensure <modlistId> <install folder>": what PLAY does for a modlist installed by an older launcher
        if (args.Length >= 4 && args[1] == "--ensure")
        {
            try
            {
                Catalog.LoadBuiltIn();
                var es = Settings.Load();
                Modlist.InstallDirOf = m => es.InstallDir(m);
                var eml = Catalog.Find(args[2]) ?? throw new InvalidOperationException("no modlist " + args[2]);
                es.SetInstallDir(eml, Path.GetFullPath(args[3]));
                Mo2Profile.EnsureFixes(es, eml);
                return 0;
            }
            catch (Exception ex) { SafeFile.WriteAllText(Path.GetFullPath(args[3]).TrimEnd('\\') + ".ensure.error.txt", ex.ToString()); return 1; }
        }
        // "--test-install --patcher <MO2 folder> <profile> <game folder> <dictionary> <out folder> <starfield|fallout4>":
        // FunkyPatcher as a separate process, like the translation does (result in <out>.patcher.log; the install is only read)
        if (args.Length >= 8 && args[1] == "--patcher")
        {
            var plog = new List<string>();
            try
            {
                var pr = await PatcherTool.BuildAsync(args[2], args[3], args[4], new[] { args[5] }, args[6], args[7], "FunkyPlay_RU_Names",
                    Path.Combine(args[6], "report.json"), plog.Add, CancellationToken.None);
                plog.Add($"ok={pr.Ok} made={pr.Made} skipped={pr.Skipped} patches={pr.Patches} error={pr.Error}");
                SafeFile.WriteAllLines(args[6].TrimEnd('\\') + ".patcher.log", plog);
                return pr.Ok ? 0 : 1;
            }
            catch (Exception ex) { SafeFile.WriteAllLines(args[6].TrimEnd('\\') + ".patcher.log", plog.Append(ex.ToString())); return 1; }
        }

        // "--test-install --translate <modlistId> <install folder> [en]": build the Russian item names for an installed modlist
        // (the Russian pack is counted as on unless "en"); result and reason go to <folder>.translate.log
        if (args.Length >= 4 && args[1] == "--translate")
        {
            var tlog = Path.GetFullPath(args[3]).TrimEnd('\\') + ".translate.log";
            try
            {
                Loc.Set("ru");
                Catalog.LoadBuiltIn();
                var ts = Settings.Load();
                Modlist.InstallDirOf = m => ts.InstallDir(m);
                var tml = Catalog.Find(args[2]) ?? throw new InvalidOperationException("no modlist " + args[2]);
                ts.SetInstallDir(tml, Path.GetFullPath(args[3]));
                if (Addons.Russian(tml.Id) is { } tru) AddonService.Prefs(ts, tru).On = !(args.Length > 4 && args[4] == "en");
                var lines = new List<string>();
                // "deltas": our translations of the mods first, then the profile, as an install does
                if (args.Contains("deltas"))
                {
                    ts.ModlistLang[tml.Id] = "ru";
                    await TranslationDeltaService.ApplyAsync(ts, tml, ts.InstallDir(tml), true, CancellationToken.None);
                    Mo2Profile.Write(ts, tml, Addons.Order(tml.Id)!, full: true);
                    lines.Add($"deltas: left in English {TranslationDeltaService.LastSkipped}, for the manual window {TranslationDeltaService.LastManual.Count}");
                }
                var tr = await TranslationService.BuildAsync(ts, tml, new Progress<string>(lines.Add), CancellationToken.None);
                SafeFile.WriteAllLines(tlog, lines.Append($"built={tr.Built} skipped={tr.Skipped} made={tr.Made} patches={tr.Patches} error={tr.Error}"));
                return tr.Error == null ? 0 : 1;
            }
            catch (Exception ex) { SafeFile.WriteAllText(tlog, ex.ToString()); return 1; }
        }
        // "--test-install --report <modlistId> <folder>": the "Error report" zip of one modlist, into <folder> instead of the Desktop
        if (args.Length >= 4 && args[1] == "--report")
        {
            try
            {
                Catalog.LoadBuiltIn();
                var rs = Settings.Load();
                var rml = Catalog.Find(args[2]) ?? throw new InvalidOperationException("no modlist " + args[2]);
                SafeFile.CreateDir(args[3]);
                await ReportService.CreateAsync(rs, rml, CancellationToken.None, args[3]);
                return 0;
            }
            catch (Exception ex) { SafeFile.WriteAllText(Path.Combine(args[3], "report.error.txt"), ex.ToString()); return 1; }
        }
        if (args.Length >= 4 && args[1] == "--profile")
        {
            var plog = Path.GetFullPath(args[3]).TrimEnd('\\') + ".profile.log";
            void PLog(string t) => SafeFile.AppendAllText(plog, t + Environment.NewLine);
            try
            {
                Catalog.LoadBuiltIn();
                var ps = Settings.Load();
                Modlist.InstallDirOf = m => ps.InstallDir(m);
                var pml = Catalog.Find(args[2]) ?? throw new InvalidOperationException("no modlist " + args[2]);
                ps.SetInstallDir(pml, Path.GetFullPath(args[3]));
                Addons.InstalledListsDir = id => Catalog.Find(id) is { } il ? ModlistRollback.InstalledLists(ps, il) : null; // like the window
                // "--swap": back to the kept version first; "--snapshot": keep the lists like after an install
                if (args.Contains("--swap")) PLog("swapped to " + ModlistRollback.Swap(ps, pml));
                if (args.Contains("--snapshot")) { ModlistRollback.SnapshotLists(ps, pml); PLog("lists kept"); }
                PLog($"installed {ps.InstalledVersion(pml)}, catalog {pml.Version}, unknown lists {ModlistRollback.ListsUnknown(ps, pml)}, high pack {Addons.OfKind(pml.Id, "high")?.Mods.Count ?? 0}");
                var order = Addons.Order(pml.Id) ?? throw new InvalidOperationException("no order file");
                foreach (var f in NifFixer.Apply(Path.Combine(ps.InstallDir(pml), "mods"), order.NifFixes, PLog))
                    PLog("fixed folder: " + f);
                Mo2Profile.Write(ps, pml, order);
                PLog("profile written");
                return 0;
            }
            catch (Exception ex) { PLog(ex.ToString()); return 1; }
        }
        var i = Array.IndexOf(args, "--test-install");
        if (args.Length < i + 3) return 2;
        var id = args[i + 1];
        var dir = Path.GetFullPath(args[i + 2]);
        var opts = args.Skip(i + 3).Select(a => a.ToLowerInvariant()).ToHashSet();
        var log = dir.TrimEnd('\\') + ".log";
        void Log(string t) { try { SafeFile.AppendAllText(log, $"{DateTime.Now:HH:mm:ss} {t}\r\n"); } catch { } }

        try
        {
            Loc.Set(opts.Contains("en") ? "en" : "ru");
            Catalog.LoadBuiltIn();
            var s = Settings.Load();
            Modlist.InstallDirOf = m => s.InstallDir(m);
            var ml = Catalog.Find(id) ?? throw new InvalidOperationException("no modlist " + id);
            s.SetInstallDir(ml, dir);
            // "dl=<folder>": reuse archives already downloaded there (e.g. the modlist author's MO2 downloads)
            if (args.Skip(i + 3).FirstOrDefault(a => a.StartsWith("dl=", StringComparison.OrdinalIgnoreCase)) is { } dl)
                s.DownloadDirs[ml.Id] = dl[3..];
            foreach (var (kind, pack) in Addons.Extras(id)) AddonService.Prefs(s, pack).On = opts.Contains(kind);
            s.Save();
            Log($"start {id} → {dir} [{string.Join(' ', opts)}]");

            var last = "";
            var progress = new Progress<InstallProgress>(p =>
            {
                var line = p.Total > 0 && p.Downloaded >= 0 ? $"{p.Status} {p.Downloaded}/{p.Total}" : p.Status;
                if (line != last) { Log(line); last = line; }
                if (!string.IsNullOrWhiteSpace(p.LogLine)) Log("  " + p.LogLine);
            });
            var (outcome, code, manual) = await NexusInstallService.RunAsync(s, ml, progress, CancellationToken.None);
            Log($"base: {outcome} code {code} manual {manual}");
            foreach (var e in NexusInstallService.LastErrors) Log("  ERROR " + e);
            foreach (var m in NexusInstallService.LastManual) Log($"  MANUAL {m.ModName} {m.PageUrl}");
            if (outcome != InstallOutcome.Success) return 1;
            s.MarkInstalled(ml, dir, ml.Version);

            var text = new Progress<string>(t => Log("  " + t));
            foreach (var (pack, on) in new[] { (Addons.Russian(id), opts.Contains("ru")), (Addons.Adult(id), opts.Contains("adult")) })
            {
                if (pack == null) continue;
                if (!on) { AddonService.Disable(s, ml, pack); continue; }
                var r = await AddonService.InstallAsync(s, ml, pack, level2: true, text, CancellationToken.None);
                Log($"{pack.AddonId}: installed {r.Installed}, manual {r.NeedManual.Count}, errors {r.Errors.Count}");
                foreach (var e in r.Errors) Log("  ERROR " + e);
                if (r.Errors.Count > 0 || r.NeedManual.Count > 0) return 1;
            }
            Log("done");
            return 0;
        }
        catch (Exception ex)
        {
            Log("FAILED " + ex);
            return 1;
        }
    }
}
