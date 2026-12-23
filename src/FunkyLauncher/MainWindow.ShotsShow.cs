using FunkyLauncher.Core;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FunkyLauncher.Services;

namespace FunkyLauncher;

/// <summary>the show to Funky. The lines not yet accepted that no other set of shots shows, one picture per window
/// of the list "left to show". A file name starts with the window number of the list. "-sub" in a name: the state is put in
/// by the shot (an error or an outcome that is hard to cause), the line itself is the launcher's own, drawn where the launcher
/// draws it; "-sheet": several such lines of one place, one under the other.</summary>
public partial class MainWindow
{
    private static TextBlock? FindTextBlock(DependencyObject d, string part)
    {
        if (d is TextBlock tb && (tb.Inlines.Count > 0 ? new System.Windows.Documents.TextRange(tb.ContentStart, tb.ContentEnd).Text : tb.Text).Contains(part, StringComparison.OrdinalIgnoreCase)) return tb;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
            if (FindTextBlock(VisualTreeHelper.GetChild(d, i), part) is { } f) return f;
        return null;
    }

    private async Task ShotShowAsync(string dir, string lang, double dh)
    {
        var L = Core.Loc.T;
        var F = Core.Loc.F;
        void Err(string what, Exception e) => SafeFile.AppendAllText(Path.Combine(dir, "errors.txt"), $"{lang}-{what}: {e}\n");
        string P(string n) => Path.Combine(dir, $"{lang}-{n}.png");
        async Task Dlg(string n, FrameworkElement d)
        {
            try { d.Measure(new Size(d.Width, double.PositiveInfinity)); d.Arrange(new Rect(d.DesiredSize)); d.UpdateLayout(); await Task.Delay(300); SaveElement(d, P(n)); }
            catch (Exception e) { Err(n, e); }
        }
        Border Pad(FrameworkElement el, double w) => new() { Background = (Brush)FindResource("Bg"), Padding = new Thickness(20), Width = w, Child = el };
        async Task Page(string n, Action show, double h, Action? then = null)
        {
            try { Height = h + dh; show(); await Task.Delay(4000); if (then != null) { then(); await Task.Delay(800); } Save(P(n)); }
            catch (Exception e) { Err(n, e); }
        }
        async Task Win(string n, Window w, Action<Window>? then = null)
        {
            try
            {
                w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = -30000; w.Top = -30000; w.ShowInTaskbar = false; w.ShowActivated = false;
                w.Show(); await Task.Delay(1500); then?.Invoke(w); await Task.Delay(500); await SaveWindowBody(w, P(n)); w.Close();
            }
            catch (Exception e) { Err(n, e); }
        }
        // lines of one place (a status line), each drawn as that place draws it, one under the other
        async Task Sheet(string n, IEnumerable<string> lines, string brush = "Secondary", double size = 13)
        {
            var p = new StackPanel();
            foreach (var t in lines)
                p.Children.Add(new Border
                {
                    Style = (Style)FindResource("GlassCard"), Padding = new Thickness(18, 14, 18, 14), Margin = new Thickness(0, 0, 0, 12),
                    Child = new TextBlock { Text = t, TextWrapping = TextWrapping.Wrap, FontSize = size, Foreground = (Brush)FindResource(brush) },
                });
            await Dlg(n, Pad(p, 820));
        }
        Border Ask(string text, string title, MessageBoxButton b, MessageBoxImage i, MessageBoxResult d = MessageBoxResult.None, string? yes = null, string? no = null) =>
            Views.Dialog.ForShots(text, title, b, i, d, yes, no);

        var fo = Core.Catalog.Find("fallout4");
        var sf = Core.Catalog.Find("starfield");
        var gm = Core.Catalog.Find("gta5");
        var modDir = @"D:\FunkyPlay\Fallout 4 Funky";
        var dl = @"D:\FunkyPlay\downloads";

        // 03: the check before installing: MO2 open, the downloads folder not writable; under INSTALL the short reason
        try
        {
            await Dlg("03-check-downloads-not-writable-sub", Pad(_setup.ShotCheckRow(new CheckItem(CheckState.Error, F("check.write.no", L("check.write.downloads")),
                F("check.write.hint", dl, "Access to the path is denied"))), 820));
            // the modlist folder row with a Fallout 4 path
            await Dlg("03-fo4-row-write", Pad(_setup.ShotCheckRow(new CheckItem(CheckState.Error, F("check.write.no", L("check.write.modlist")),
                F("check.write.hint", @"D:\Games\AtomicNights", lang == "ru" ? "Отказано в доступе по пути \"D:\\Games\\AtomicNights\"" : "Access to the path 'D:\\Games\\AtomicNights' is denied"))), 820));
            await Sheet("03-check-under-install-sheet-sub", new[] { F("setup.blocked", L("check.short.mo2")), F("setup.blocked", F("check.short.write", L("check.write.downloads"))) }, "PcWarning");
        }
        catch (Exception e) { Err("03", e); }

        // 05: "Before installing", game files missing (a modlist without required expansions: Starfield)
        if (sf != null)
            try
            {
                var (body, _) = Views.BeforeInstallWindow.ForShots(new Views.BeforeInstallWindow.Context
                {
                    S = new Core.Settings { AdultAnswer = "none", AdultAnsweredAt = DateTime.Now }, M = sf, FilesMissing = Services.GameFiles.Names((sf.GameFiles ?? new()).Select(f => Path.GetFileName(f.Path.Replace('/', '\\'))).ToList()), // the real names, as the player sees them DiskShort = => null,
                    LoggedIn = () => true, StartLogin = _ => Task.CompletedTask,
                });
                await Dlg("05-before-game-files-missing-sub", new Border { Background = (Brush)FindResource("Bg"), Child = body, Width = 688 });
            }
            catch (Exception e) { Err("05", e); }

        // 06: the install page: a separate install (with and without space), reinstall, the voice-over rows, the status lines
        await Dlg("06-side-install-space", Ask(F("build.side.space", @"D:\FunkyPlay\Fallout 4 Funky 2", 112), L("build.side.title"), MessageBoxButton.YesNo, MessageBoxImage.Question,
            MessageBoxResult.Yes, L("setup.install"), L("inst.wj.reinstall.no")));
        await Dlg("06-side-install-nospace", Ask(F("build.side.nospace", "D:", 112, 40), L("disk.short.title"), MessageBoxButton.OK, MessageBoxImage.Warning));
        await Dlg("06-reinstall-ask", Ask(L("inst.wj.reinstall.text"), L("inst.wj.reinstall.title"), MessageBoxButton.YesNo, MessageBoxImage.Warning,
            MessageBoxResult.No, L("inst.wj.reinstall.yes"), L("inst.wj.reinstall.no")));
        try
        {
            if (lang == "ru") await Dlg("06-voice-rows-sub", Pad(_setup.ShotRows(
                // Fallout 4's voice-over pack (its real size), not Cyberpunk's: the pack row, its "not ours" line, the missing row
                // the author line and "not ours" sit right under the pack row in the launcher: here in its hint
                (L("comp.voice"), F("comp.voice.hint", Views.ModsWindow.Gb(3_880_949_107L + 1_197_426_858L)) + "\n" + F("voice.credit", "87taiti")
                    + "nexusmods.com/fallout4/mods/85110\n" + L("voice.notours"), null),
                (L("comp.voice.missing"), L("comp.voice.missing.hint"), L("comp.voice.get"))), 820)); // the words only, the look: TODO shots
        }
        catch (Exception e) { Err("06-voice", e); }
        if (fo != null)
        {
            void Fo() => ShotChoicePage("fallout4", true, "funky", false, false);
            await Page("06-status-overinstall-sub", Fo, 1400, () => _setup.ShotText(L("inst.wj.overinstall"), ""));
            await Page("06-status-verify-nolists-sub", Fo, 1400, () => _setup.ShotText(F("inst.verify.nolists", fo.Version), ""));
            await Page("06-status-net-error-sub", Fo, 1400, () => _setup.ShotText(F("addon.err.net", "Vivid Weathers"), ""));
            // the Nexus check lines and the stop lines on the Fallout 4 page
            foreach (var (nm, prem, text) in new (string, Services.NexusPremium?, Func<string>)[]
            {
                ("04-fo4-check-no", Services.NexusPremium.No, () => L("nexus.check.no")),
                ("04-fo4-reach-running", null, () => L("nexus.reach.running")),
                ("04-fo4-check-yes", Services.NexusPremium.Yes, () => L("nexus.check.yes")),
                ("04-fo4-check-expired", null, () => L("nexus.check.expired")),
                ("04-fo4-check-failed", null, () => L("nexus.check.failed")),
                ("06-fo4-relogin", null, () => F("inst.relogin", _setup.ContinueButtonName())),
                ("06-fo4-net-down", null, () => F("inst.net.down", 12, _setup.ContinueButtonName())),
            })
            {
                var p = prem;
                await Page(nm, () => { ShotLogin(p); Fo(); }, 1400, () => _setup.ShotText(text(), ""));
            }
            ShotLogin(null, done: true);
            // the GUIDE lines again on Fallout 4, with its mod names
            await Page("06-fo4-inst-errors", Fo, 1400, () => _setup.ShotText(F("addon.errors", string.Join(Environment.NewLine,
                F("addon.err.gone", "FallUI - HUD"), F("addon.err.expired", "Looks Menu Customization Compendium"), F("addon.err.limit", "High FPS Physics Fix"))), ""));
            await Page("06-fo4-inst-expired", Fo, 1400, () => _setup.ShotText(F("inst.login.expired", 214, _setup.ContinueButtonName())
                + "\n\n" + F("addon.errors", F("addon.err.gone", "Mod Configuration Menu")), ""));
            await Page("06-fo4-cards-funky-details", () => ShotChoicePage("fallout4", true, "custom", true, false), 1400); // Funky's modlist installed, "Build it yourself" picked: it goes into its own folder (the side note)
            await Sheet("06-resume-note-sheet-sub", new[] { F("setup.resume.note", modDir) });
        }

        // 07: "Build it yourself": two mods that do not go together
        await Dlg("07-fo4-delete-dialog", Views.Dialog.ForShots(F("mods.delete.text", Views.ModsWindow.Gb(340L * 1024 * 1024)), F("mods.delete.ask", "Lots More Facial Hair"),
            MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No, L("mods.delete"), L("mods.cancel"), danger: true));
        await Dlg("07-mods-conflict-sub", Ask(F("mods.conflict", "Vivid Weathers", Views.ModsWindow.Quoted("NAC X")), L("mods.conflict.title"), MessageBoxButton.YesNo, MessageBoxImage.Question,
            MessageBoxResult.No, L("mods.conflict.yes"), L("inst.wj.reinstall.no")));

        // 09: the extra-mods window where 18+ is part of the modlist (both wordings)
        // (the window itself: Fallout 4's 18+ pack, the modlist's "sexual themes" flag set for the shot)
        if (fo != null && Core.Addons.Adult("fallout4") is { } adultPack && Services.ModChoices.AdultInBuild(fo))
        {
            var was = fo.SexualThemes;
            foreach (var (n, sexual) in new[] { ("09-addon-18-in-build", false), ("09-addon-18-in-build-sexual-sub", true) })
            {
                fo.SexualThemes = sexual;
                await Win(n, new Views.AddonWindow(Settings, fo, adultPack));
            }
            fo.SexualThemes = was;
        }
        else Err("09", new InvalidOperationException("no 18+ pack in the Fallout 4 modlist"));

        // 11-12: the outcome lines of the expansion's mods on the install page
        if (sf != null)
        {
            void Sf() => ShotChoicePage("starfield", true, "funky", false, false);
            await Page("11-status-dlc-enable-back-sub", Sf, 1400, () => _setup.ShotText(L("dlc.enable.back"), ""));
            await Page("12-status-dlc-undo-done-sub", Sf, 1400, () => _setup.ShotText(L("dlc.undo.done"), ""));

        }

        // 13: before PLAY, a long list of mods without their masters (14 lines: 12 and "and 2 more")
        try
        {
            var lines = Enumerable.Range(1, 12).Select(i => F("play.masters.line", $"Mod {i}", $"Mod{i}.esm", "Aurie_TheGangsAllHere.esm"));
            await Dlg("13-play-masters-more-sub", Ask(F("play.masters.text", string.Join("\n", lines) + "\n" + F("play.masters.more", 2)), L("play.masters.title"),
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No, L("play.masters.off"), L("addon.cancel")));
        }
        catch (Exception e) { Err("13", e); }

        // 14: the library page: the chip of a new Funky modlist, deleting the previous version
        if (fo != null)
        {
            void Lib() { ShotChoicePage("fallout4", true, "funky", false, false); NavLibrary.IsChecked = true; Select(fo); _library.ShowTab("overview"); }
            await Page("14-chip-funky-new-sub", Lib, 1100, () => _library.ShotVersion(L("lib.chip.version") + " 0.1.6 · " + F("lib.chip.funky", fo.Version)));
            await Dlg("14-delete-old-ask", Ask(F("lib.deleteold.confirm", "0.1.6", modDir + " 0.1.6"), L("lib.deleteold"), MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No));
            await Page("14-delete-old-shared-sub", Lib, 1100, () => _library.ShotMessage(F("lib.deleteold.shared", modDir)));
            await Page("14-delete-old-savesfail-sub", Lib, 1100, () => _library.ShotMessage(F("lib.deleteold.savesfail", "Access to the path is denied")));
        }

        // 15: the "Before playing" page
        await Page("15-game-page", () => { NavTools.IsChecked = true; _tools.ShowGame(); }, 1000);

        // 16: GTA 5: the switch asked for "your own modlist", the outcome lines in the window, the saved-copies button
        if (gm != null)
        {
            var game = Path.Combine(dir, "_gta-game");
            SafeFile.CreateDir(game);
            foreach (var f in new[] { "GTA5_Enhanced.exe", "PlayGTAV.exe" }) if (!File.Exists(Path.Combine(game, f))) SafeFile.WriteAllText(Path.Combine(game, f), "");
            string N(string id) => Core.Loc.T(id switch { "funky" => "build.funky", "current" => "build.current", _ => "build.custom" });
            var size = Services.GtaInstallService.Gb(2_684_354_560);
            await Dlg("16-ask-switch-to-custom", Ask(Views.GtaWindow.Cap(F("gta.sw.ask", Views.GtaWindow.Nom("funky"), Views.GtaWindow.Acc("custom"), size,
                Views.GtaWindow.Cap(Views.GtaWindow.Nom("funky")))), N("custom"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.Yes));
            await Dlg("16-ask-switch-from-custom", Ask(Views.GtaWindow.Cap(F("gta.sw.ask", Views.GtaWindow.Nom("custom"), Views.GtaWindow.Acc("funky"), size,
                Views.GtaWindow.Cap(Views.GtaWindow.Nom("custom")))), N("funky"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.Yes));
            var saves = Services.GtaInstallService.SavesCopies;
            var madeSaves = !Directory.Exists(saves);
            try
            {
                if (madeSaves) SafeFile.CreateDir(saves);
                Views.GtaWindow.ShotPath = @"D:\Games\Grand Theft Auto V Enhanced";
                var (gb, gbg, gw, gh) = Views.GtaWindow.ForShots(Settings, gm, game, pick: Services.GtaInstallService.BuildCustom, status: Views.GtaWindow.Cap(F("gta.sw.done", Views.GtaWindow.Nom("custom"))));
                await Dlg("16-window-switch-done-saves-button-sub", new Border { Background = gbg, Child = gb, Width = gw, Height = gh });
            }
            catch (Exception e) { Err("16-window", e); }
            finally { Views.GtaWindow.ShotPath = null; if (madeSaves) try { SafeFile.DeleteDir(saves, false); } catch { } }
            // "Build it yourself" searched for NVE: its row with the NVE mark (low in the full list)
            if (Views.GtaModsWindow.ForShots(Settings, game, Path.Combine(dir, "_gta-downloads"), search: "NaturalVision") is var (nb, nbg, nw, nh))
                await Dlg("16-build-yourself-nve-row", new Border { Background = nbg, Child = nb, Width = nw, Height = nh });
            await Sheet("16-window-status-lines-sheet-sub", new[]
            {
                F("gta.sw.pending.text", L("gta.build.clean"), Views.GtaWindow.Nom("funky")),
                L("gta.sw.bringing"), L("gta.sw.shelving"),
                L("gta.sw.updated"), L("gta.sw.reverted"),
                F("gta.sw.notrestored", "update.rpf, x64a.rpf"),
                F("gta.sw.err.archives", 3), F("gta.sw.err.space", Services.GtaInstallService.Gb(8L << 30), Services.GtaInstallService.Gb(3L << 30)),
                F("gta.sw.err.manual", "Script Hook V"), F("gta.sw.err.backup", "Access to the path is denied"), F("gta.sw.err.journal", "Access to the path is denied"),
                L("gta.clean.done"), L("gta.clean.same"), F("gta.clean.missing", 2), L("gta.clean.unknown"), L("gta.clean.forcewin32"),
                F("gta.clean.foreign", "scripts\\TrainerV.asi"), F("gta.clean.keptnve", "NVE Vehicles"),
                L("gta.nvedlc.clean.status"),
            });
        }

        // 08: the download window with Fallout 4's real first files, Premium and server lines
        try
        {
            var items = new List<ManualItem>
            {
                new() { ModName = "High FPS Physics Fix", GameDomain = "fallout4", ModId = 44798, FileId = 410628, Size = 675_449, ArchiveName = "HighFPSPhysicsFix-44798-410628.zip" },
                new() { ModName = "Mod Configuration Menu", GameDomain = "fallout4", ModId = 21497, FileId = 409624, Size = 361_589, ArchiveName = "MCM-21497-409624.zip" },
                new() { ModName = "FallUI - Inventory", GameDomain = "fallout4", ModId = 48758, FileId = 254844, Size = 2_818_705, ArchiveName = "FallUI - Inventory-48758-2-2-1-1666954336.rar" },
                new() { ModName = "FallUI - HUD", GameDomain = "fallout4", ModId = 51813, FileId = 257220, Size = 2_375_261, ArchiveName = "FallUI - HUD-51813-1-7-1-1668637124.rar" },
            };
            var fdl = Path.Combine(dir, "_fo4-downloads");
            SafeFile.CreateDir(fdl);
            var w = new Views.ManualDownloadWindow(items, fdl)
            {
                WindowStartupLocation = WindowStartupLocation.Manual, Left = -30000, Top = -30000, ShowInTaskbar = false, ShowActivated = false,
            };
            w.Show();
            await Task.Delay(6000);
            foreach (var state in new[] { "premium", "server" })
            {
                w.ShotState(state);
                await Task.Delay(700);
                await SaveWindowBody(w, Path.Combine(dir, $"{lang}-08-fo4-download-{state}.png"), keep: true);
            }
            w.Close();
        }
        catch (Exception e) { Err("08-fo4-download", e); }

        // 17-18: the update window with the reason it waits
        foreach (var (n, key) in new[] { ("18-update-game-running-sub", "update.gamerunning"), ("18-update-installing-sub", "update.installing") })
            try
            {
                var sample = new Services.LauncherUpdate.Release("0.x.x", // a placeholder, we decided there is no 0.1.31
                     lang == "ru" ? "Что нового\n• Исправления" : "What's new\n• Fixes", null, null);
                var uw = new Views.UpdateWindow(this, sample);
                uw.ShotSay(L(key));
                var body = (FrameworkElement)uw.Content;
                uw.Content = null;
                await Dlg(n, new Border { Background = (Brush)FindResource("Bg"), Child = body, Width = uw.Width });
                uw.Close();
            }
            catch (Exception e) { Err(n, e); }

        // 19: the "Build" window: removing a profile, the graphics line
        await Dlg("19-profile-remove-ask", Ask(F("profile.remove.ask", "Funky - Мой"), "Funky Launcher", MessageBoxButton.YesNo, MessageBoxImage.Question));
        await Dlg("19-profile-remove-savesfail-sub", Ask(F("profile.remove.savesfail", "Access to the path is denied"), "Funky Launcher", MessageBoxButton.OK, MessageBoxImage.Information));
        await Dlg("19-profile-remove-dirfail-sub", Ask(F("profile.remove.dirfail", modDir + @"\profiles\Funky - Мой", "Access to the path is denied"), "Funky Launcher", MessageBoxButton.OK, MessageBoxImage.Information));
        // 21: the mod authors page (the Fallout 4 translators)
        await Page("21-authors", () => ShowAuthors(), 1600);
        // the translator lines are far down the page: the page scrolled to the first one
        var trWord = L("authors.tr").Replace("{0}", "").Trim(',', ' ');
        await Page("21-authors-translator", () => ShowAuthors(), 1600, () =>
        {
            if (FindTextBlock(this, trWord) is not { } tr) return;
            tr.BringIntoView();
            UpdateLayout();
            DependencyObject? up = tr;
            while (up != null && up is not ScrollViewer) up = VisualTreeHelper.GetParent(up);
            if (up is ScrollViewer sv) sv.ScrollToVerticalOffset(sv.VerticalOffset + sv.ViewportHeight / 2); // the line in the middle
        });
        await Sheet("19-graphics-line-sheet-sub", new[] { $"NVIDIA GeForce RTX 4070 · 12 {L("graphics.vram")} · 32 {L("graphics.ram")} · 2560×1440" });
    }
}
