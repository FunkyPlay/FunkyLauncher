// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Text.Json;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Tests;

/// <summary>
/// INSTALL works before the Nexus login, one "Before installing" window
/// with only what is not done, the 18+ answer kept, "Install without 18+" never downloads the 18+ mods.
/// A throwaway modlist "tbe" (base with an "adult18" mod, an 18+ pack) in the launcher's list cache of the test data folder.
/// </summary>
public static class EasyInstallTests
{
    private const long Mb = 1L << 20;

    private static AddonMod Mod(string folder) => new()
    {
        Id = folder, ModFolder = folder, DisplayName = new LocText(),
        Nexus = new AddonNexus { Game = "fallout4", ModId = 1, FileId = 1 },
        Archive = new AddonArchive { LocalFileName = folder + ".zip", Size = 10 * Mb },
    };

    private static void Pack(string id, string kind, params AddonMod[] mods)
    {
        Directory.CreateDirectory(OnlineData.AddonsCache);
        var a = new AddonFile { Schema = 1, ModlistId = id, AddonId = kind == "main" ? id + "-main" : id + "-" + kind, Mods = mods.ToList() };
        File.WriteAllText(Path.Combine(OnlineData.AddonsCache, $"{id}-{kind}.json"), JsonSerializer.Serialize(a));
    }

    private static string Src(params string[] parts) => File.ReadAllText(Path.Combine(new[] { BuildChoiceTests.RepoRoot(), "src", "FunkyLauncher" }.Concat(parts).ToArray()));

    public static void Run(string data)
    {
        Texts();
        Steps();
        NoAdult(data);
        Page();
        Network();
        Resume(data);
        End();
        Gta(data);
        RealData();
        ShotFixes();
        ReportReal();
        FlawUpload();
        NoAdultScreens();
        Report(data);
    }

    /// <summary>summary.txt and mods.txt first
    /// in the error report; the adult mods the player added are named nowhere in the report.</summary>
    private static void Report(string data)
    {
        Pack("trs", "main", Mod("Base A"), Mod("Base B"));
        var m = new Modlist { Id = "trs", Title = "Test Report", Version = "1.0", Game = "Fallout 4", GameVersion = "1.11.191", Installer = "nexus",
            Mo2Profile = "Default", DefaultInstallDir = Path.Combine(data, "trs") };
        var s = new Settings();
        s.InstallDirs["trs"] = m.DefaultInstallDir;
        var dir = m.DefaultInstallDir;
        if (Directory.Exists(dir)) FunkyLauncher.Tests.Held.DeleteDir(dir, true);
        var prof = Path.Combine(dir, "profiles", "Default");
        Directory.CreateDirectory(prof);
        File.WriteAllText(Path.Combine(prof, "modlist.txt"), "# made by a test\r\n+My Nude Body\r\n+Better Lights\r\n-Base B\r\n+Base A\r\n+Extras_separator\r\n");
        File.WriteAllText(Path.Combine(prof, "plugins.txt"), "*Base A.esp\r\n*NudeBody.esp\r\n*BetterLights.esp\r\n");
        foreach (var (f, files) in new[] { ("My Nude Body", new[] { "NudeBody.esp", "NudeBody - Main.ba2" }), ("Better Lights", new[] { "BetterLights.esp" }), ("Base A", new[] { "Base A.esp" }), ("Base B", Array.Empty<string>()) })
        {
            Directory.CreateDirectory(Path.Combine(dir, "mods", f));
            File.WriteAllText(Path.Combine(dir, "mods", f, "meta.ini"), "[General]\r\nversion=" + (f == "Better Lights" ? "2.5" : "1.0") + "\r\n");
            foreach (var x in files) File.WriteAllText(Path.Combine(dir, "mods", f, x), "x");
        }
        Directory.CreateDirectory(Path.Combine(dir, "logs"));
        File.WriteAllText(Path.Combine(dir, "logs", "mo2.log"), "loading My Nude Body: NudeBody.esp, nudebody - main.ba2; Better Lights: BetterLights.esp\r\n");
        Directory.CreateDirectory(Path.Combine(dir, "overwrite"));
        File.WriteAllBytes(Path.Combine(dir, "overwrite", "crash-2.zip"), new byte[] { 0x50, 0x4B, 3, 4, 9, 9 });
        File.WriteAllBytes(Path.Combine(dir, "overwrite", "crash-1.dmp.log"), new byte[] { 0, 1, 2 }.Concat(System.Text.Encoding.UTF8.GetBytes("NudeBody.esp")).Concat(new byte[] { 0 }).ToArray());
        ReportSummary.Problem(s, m, "установка", "Не скачалось 3 файла\nподробности");
        ReportSummary.Run(s, m, new LaunchReport(LaunchResult.ClosedEarly, TimeSpan.FromSeconds(6), null));

        var mods = ReportSummary.ReadMods(s, m);
        T.Is("r1 MO2's list in its window's order, the modlist's and the player's told apart",
            string.Join("|", mods.Select(x => $"{x.Folder}:{(x.On ? 1 : 0)}{(x.Ours ? "o" : "p")}{(x.PlayerAdult ? "a" : "")}{(x.OffByPlayer ? "x" : "")}")),
            "Extras_separator:1o|Base A:1o|Base B:0ox|Better Lights:1p|My Nude Body:1pa");

        var repDir = Path.Combine(data, "trs-report");
        if (Directory.Exists(repDir)) FunkyLauncher.Tests.Held.DeleteDir(repDir, true);
        Directory.CreateDirectory(repDir);
        var zipFile = ReportService.CreateAsync(s, m, CancellationToken.None, repDir, "окно «Игра не запустилась»: тест").GetAwaiter().GetResult();
        using var zip = System.IO.Compression.ZipFile.OpenRead(zipFile);
        T.Is("r2 summary.txt and mods.txt are the first files of the report", string.Join(",", zip.Entries.Take(2).Select(e => e.FullName)), "summary.txt,mods.txt");
        string Read(string n) { using var r = new StreamReader(zip.GetEntry(n)!.Open()); return r.ReadToEnd(); }
        var sum = Read("summary.txt");
        var list = Read("mods.txt");
        T.True("r3 the summary: game, modlist, PC, Nexus, the last problem, where the report comes from",
            new[] { "ИГРА", "СБОРКА", "КОМПЬЮТЕР", "NEXUS", "ПОСЛЕДНЕЕ", "Видеокарта:", "Процессор:", "Оперативная память:", "Windows ", "Экран:", "Файл подкачки:", "Диск сборки:", "Premium:", "Откуда отчёт: окно «Игра не запустилась»: тест" }.All(sum.Contains), sum);
        T.True("r3b the mods: on of all, how they differ from the modlist", sum.Contains("Модов включено 3 из 4") && sum.Contains("выключил 1, добавил сам 2"), sum);
        T.True("r3c the last problem and the last game run", sum.Contains("установка: Не скачалось 3 файла / подробности") && sum.Contains("игра закрылась сразу после запуска, проработала 6 с"), sum);
        T.True("r3d the disks without their letters", !System.Text.RegularExpressions.Regex.IsMatch(sum, @"Диск[^\n]*\b[A-Z]:"), sum);
        T.True("r3e Premium only from the trial download: yes, no or unknown", System.Text.RegularExpressions.Regex.IsMatch(sum, "Premium: (есть|нет|неизвестно)"));
        T.True("r4 mods.txt: every mod in order with its version and whose it is; the player's 18+ mod hidden",
            list.Contains("[выкл] Base B · 1.0 · сборка, выключил игрок") && list.Contains("[вкл] Better Lights · 2.5 · игрока")
            && list.Contains("[вкл] " + ReportSummary.HiddenPlayerMod + " · — · игрока") && list.Contains("Плагины по порядку загрузки:") && list.Contains("[вкл] BetterLights.esp") && list.Contains("[вкл] плагин мода игрока 18+, название скрыто"), list);
        T.True("r4b the card's name is not taken for a user name", sum.Contains("Карточка: Сборка Funky") && ReportMask.Text("Сборка Funky") == "Сборка Funky", sum);
        var everything = string.Join("\n", zip.Entries.Select(e => { using var ms = new MemoryStream(); using (var st = e.Open()) st.CopyTo(ms); return e.FullName + "\n" + System.Text.Encoding.UTF8.GetString(ms.ToArray()); }));
        T.True("r5 the name of the player's 18+ mod is nowhere in the report: mods.txt, the summary, MO2's log, a binary file", !everything.Contains("nude", StringComparison.OrdinalIgnoreCase),
            string.Join(" ", System.Text.RegularExpressions.Regex.Matches(everything, ".{0,30}nude.{0,10}", System.Text.RegularExpressions.RegexOptions.IgnoreCase).Select(x => x.Value)));
        T.True("r5d with a hidden 18+ mod of the player, packed files stay out (their insides cannot be masked)", !zip.Entries.Any(e => e.Name == "crash-2.zip") && zip.Entries.Any(e => e.Name == "crash-1.dmp.log"));
        T.True("r5b the player's ordinary mod keeps its name (support needs it)", everything.Contains("BetterLights.esp") && Read("mo2/mo2.log").Contains("Better Lights"));
        T.True("r5c no computer name in the summary", Environment.MachineName.Length < 3 || !sum.Contains(Environment.MachineName, StringComparison.OrdinalIgnoreCase));
        T.Is("r6 'View' reads the summary from the report", Views.ReportPreview.SummaryOf(zipFile)?.Length > 100 ? "yes" : "no", "yes");
        // FL_REPORT_EXAMPLE=<folder>: an example of both files for the support bot
        if (Environment.GetEnvironmentVariable("FL_REPORT_EXAMPLE") is { Length: > 0 } example)
        {
            Directory.CreateDirectory(example);
            File.WriteAllText(Path.Combine(example, "summary.txt"), sum);
            File.WriteAllText(Path.Combine(example, "mods.txt"), list);
        }
        zip.Dispose();
        // the long description's section headings in bold, the words unchanged
        var parts31 = DetailsLayout.Parts("Intro text.\n\nIn short\n- One.\n\nWhat changes\n\nPolice\nMore cars.\n\nThe mods belong to their authors.\nUnofficial fan project.");
        T.Is("r11 the headings found", string.Join("|", parts31.Where(x => x.Heading).Select(x => x.Text)), "In short|What changes|Police");
        var cat31 = JsonSerializer.Deserialize<CatalogFile>(File.ReadAllText(Path.Combine(BuildChoiceTests.RepoRoot(), "data", "catalog2.json")), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        foreach (var x in cat31.Modlists.Concat(cat31.Variants).Where(x => x.Id != "witcher3"))
            foreach (var lang in new[] { "ru", "en" })
            {
                Loc.Set(lang);
                var text = x.Details!.ToString()!;
                var ps = DetailsLayout.Parts(text);
                T.True($"r11b {x.Id} {lang}: no word lost, 10 headings or more, no list line or sentence among them", string.Concat(ps.Select(p => p.Text)) == text.Replace("\r\n", "\n")
                    && ps.Count(p => p.Heading) >= 10 && ps.Where(p => p.Heading).All(p => !p.Text.StartsWith('-') && !p.Text.EndsWith('.')), ps.Count(p => p.Heading).ToString());
            }
        Loc.Set("ru");
        // mods an update took out are not "off by the player", nor "added"
        File.WriteAllText(Path.Combine(OnlineData.AddonsCache, "trs-order.json"), JsonSerializer.Serialize(new ModOrder { ModlistId = "trs",
            Modlist = new() { "Base A", "Base B", "Radio 2.0" }, Dropped = new() { "Old Weather", "Old Car" } }));
        var before = File.ReadAllText(Path.Combine(prof, "modlist.txt"));
        File.WriteAllText(Path.Combine(prof, "modlist.txt"), before + "-Old Weather\r\n+Old Car\r\n");
        var gone = ReportSummary.ReadMods(s, m).ToDictionary(x => x.Folder);
        T.True("r9 a mod the update took out: marked so, not 'off by the player', not the player's own; on or off",
            new[] { "Old Weather", "Old Car" }.All(x => gone[x].Dropped && !gone[x].OffByPlayer && gone[x].Ours) && !gone["Base A"].Dropped && !gone["Better Lights"].Dropped, string.Join("|", gone.Values));
        T.True("r9b a mod of today's modlist the player switched off is still his", gone["Base B"].OffByPlayer && !gone["Base B"].Dropped);
        var after = ReportSummary.Build(s, m, null, null);
        T.True("r9c the summary: the player's counts without them, their own line", after.Summary.Contains("выключил 1, добавил сам 2") && after.Summary.Contains("убрано обновлением сборки: 2"), after.Summary);
        T.True("r9d mods.txt: 'removed by a modlist update'", after.Mods.Contains("[выкл] Old Weather · — · убрано обновлением сборки") && after.Mods.Contains("[вкл] Old Car · — · убрано обновлением сборки")
            && after.Mods.Contains("[выкл] Base B · 1.0 · сборка, выключил игрок"), after.Mods);
        T.True("r9e no such line when the update took nothing out", !sum.Contains("убрано обновлением"));
        File.Delete(Path.Combine(OnlineData.AddonsCache, "trs-order.json"));
        File.WriteAllText(Path.Combine(prof, "modlist.txt"), before);

        T.True("r6b an older report (no summary) says so, nothing breaks", Views.ReportPreview.SummaryOf(Path.Combine(repDir, "none.zip")) == null && Views.ReportPreview.IsReport(zipFile));

        foreach (var lang in new[] { "ru", "en" })
        {
            Loc.Set(lang);
            foreach (var k in new[] { "report.notice", "report.view", "report.view.title", "report.view.none" })
                T.True($"r7 text {lang} {k}", Loc.T(k) != k && !Loc.T(k).Contains('—') && (lang == "ru" || !Loc.T(k).Any(c => c is >= 'А' and <= 'я')), Loc.T(k));
        }
        Loc.Set("ru");
        T.Is("r7b the consent line word for word ('ты')", Loc.T("report.notice"), "В отчёт войдут игра, версия, включённые моды и данные о твоём компьютере. Имя компьютера и пользователя не отправляем. Уйдёт только после «Отправить».");
        var chat = Src("Views", "SupportChatWindow.cs");
        T.True("r8 the chat: the line and 'View' when a report is attached; only 'Send' sends", chat.Contains("ReportPreview.Notice(") && chat.Contains("_attach.Any(ReportPreview.IsReport)"));
        var flaw = Src("Views", "FlawWindow.cs");
        T.True("r8b 'Report a flaw': the same line and the summary (no file list) goes with it", flaw.Contains("Loc.T(\"report.notice\")") && flaw.Contains("withMods: false")
            && Src("Services", "FlawReport.cs").Contains("summary, // 17.12"));
        T.True("r8c every report says where it comes from, in the launcher's language", Src("Views", "LibraryView.xaml.cs").Contains("context: Services.Build.Ui.T(\"окно «Игра не запустилась»: \", \"the “The game did not start” window: \") + why.Text")
            && Src("Views", "HomeView.xaml.cs").Contains("context: Services.Build.Ui.T(\"карточка «Поддержка»") && Src("Views", "GtaWindow.cs").Contains("SendReportAsync(s, m, Services.Build.Ui.T(\"окно «Игра не запустилась» (GTA V)\"")
            && Src("Views", "FlawWindow.cs").Contains("Services.Build.Ui.T(\"окно «Сообщить о недочёте»\"")
            && Src("Services", "ReportSummary.cs").Contains("R(\"ИГРА\", \"GAME\")"));
        // no Russian in the English summary: every Russian piece of ReportSummary goes through R(ru, en)
        var rsLines = Src("Services", "ReportSummary.cs").Split('\n').Select(l => System.Text.RegularExpressions.Regex.Replace(l, @"//.*$", ""));
        T.True("r8e the summary's Russian lines all have an English twin", rsLines.Where(l => System.Text.RegularExpressions.Regex.IsMatch(l, "[А-Яа-яЁё]")).All(l => l.Contains("R(")));
        T.True("r8d the install's failure and the game's run are remembered for the summary",
            Src("Views", "SetupView.xaml.cs").Contains("ReportSummary.Problem(_main.Settings, Ml,") && Src("Views", "LibraryView.xaml.cs").Contains("ReportSummary.Run(s, m, report)"));
        // the crash line under "ПОСЛЕДНЕЕ": the module from the first lines of the crash report and the log's name
        var crashLog = Path.Combine(dir, "crash-2026-12-17-16-40-02.log");
        File.WriteAllText(crashLog, "Fallout 4 v1.10.163\nBuffout 4 v1.28.6\n\nUnhandled exception \"EXCEPTION_ACCESS_VIOLATION\" at 0x7FF6A1B2C3D4 Fallout4.exe+1B2C3D4\n\n[Compatibility]\n");
        T.Is("r10 the crash line: module, exception and the log", ReportSummary.CrashLine(crashLog),
            "Fallout4.exe+1B2C3D4 (EXCEPTION_ACCESS_VIOLATION), журнал crash-2026-12-17-16-40-02.log");
        File.WriteAllText(crashLog, "something else\n");
        T.Is("r10b no module line: the log's name alone", ReportSummary.CrashLine(crashLog), "журнал crash-2026-12-17-16-40-02.log");
        var sc = new Settings();
        var mc = new Modlist { Id = "fallout4", Title = "Atomic Nights", Game = "Fallout 4", Installer = "nexus" };
        ReportSummary.Run(sc, mc, new LaunchReport(LaunchResult.Ok, TimeSpan.FromMinutes(30), null));
        T.True("r10c no crash report: no crash line", !ReportSummary.Build(sc, mc, null, null, withMods: false).Summary.Contains("Вылет:"));
        File.WriteAllText(crashLog, "Unhandled exception \"EXCEPTION_ACCESS_VIOLATION\" at 0x7FF6A1B2C3D4 Fallout4.exe+1B2C3D4\n");
        ReportSummary.Run(sc, mc, new LaunchReport(LaunchResult.Crashed, TimeSpan.FromMinutes(4), crashLog));
        T.True("r10d a crash: the line under the last run", ReportSummary.Build(sc, mc, null, null, withMods: false).Summary.Contains("Вылет: Fallout4.exe+1B2C3D4 (EXCEPTION_ACCESS_VIOLATION), журнал crash-"));
        // the logs too can be read before "Send": "Open the archive" in the chat; "Report a flaw" sends only the summary
        T.True("r11 the chat: 'Open the archive' opens the zip already made, nothing is sent",
            chat.Contains("() => _attach.FirstOrDefault(ReportPreview.IsReport)") && Src("Views", "ReportPreview.cs").Contains("public static void OpenArchive(string? zip)")
            && !flaw.Contains("OpenArchive"));
        foreach (var lang in new[] { "ru", "en" })
        {
            Loc.Set(lang);
            foreach (var k in new[] { "report.open", "before.age.text", "adult.on.saves" })
                T.True($"r11b text {lang} {k}", Loc.T(k) != k && !Loc.T(k).Contains('—') && !Loc.T(k).Contains("\\n") && (lang == "ru" || !Loc.T(k).Any(c => c is >= 'А' and <= 'я')), Loc.T(k));
        }
        Loc.Set("ru");
        T.True("r11c the saves text: no unverified 'old saves usually load', faces and bodies may break, a new game is safer",
            !Loc.T("adult.on.saves").Contains("обычно загружаются") && Loc.T("adult.on.saves").Contains("сломаться лицо и тело") && Loc.T("adult.on.saves").Contains("\n\n"));
        var privacy = File.ReadAllText(Path.Combine(BuildChoiceTests.RepoRoot(), "PRIVACY.md"));
        // the card as the screen names it; our list's version where MO2 has none
        {
            var vm = Mod("Ver Mod"); vm.Version = "3.2";
            Pack("trv", "main", vm, Mod("No Ver"));
            Pack("trv", "high", Mod("High Mod"));
            Pack("trv", "adult", Mod("Adult Pack Mod"));
            var mv = new Modlist { Id = "trv", Title = "Test Ver", Version = "1.0", Game = "Fallout 4", Installer = "nexus", Mo2Profile = "Default", DefaultInstallDir = Path.Combine(data, "trv") };
            var sv = new Settings();
            sv.InstallDirs["trv"] = mv.DefaultInstallDir;
            if (Directory.Exists(mv.DefaultInstallDir)) FunkyLauncher.Tests.Held.DeleteDir(mv.DefaultInstallDir, true);
            var pv = Path.Combine(mv.DefaultInstallDir, "profiles", "Default");
            Directory.CreateDirectory(pv);
            File.WriteAllText(Path.Combine(pv, "modlist.txt"), "+No Ver\r\n+Ver Mod\r\n+Player Mod\r\n");
            foreach (var f in new[] { "Ver Mod", "No Ver", "Player Mod" })
            {
                Directory.CreateDirectory(Path.Combine(mv.DefaultInstallDir, "mods", f));
                File.WriteAllText(Path.Combine(mv.DefaultInstallDir, "mods", f, "meta.ini"), "[General]\r\nmodid=1\r\n");
            }
            var vs = ReportSummary.ReadMods(sv, mv);
            T.Is("r12 a mod's version: MO2's, else our list's, else none", string.Join("|", vs.Select(x => x.Folder + ":" + x.Version)), "Player Mod:|Ver Mod:3.2|No Ver:");
            File.WriteAllText(Path.Combine(mv.DefaultInstallDir, "ModOrganizer.exe"), "x");
            File.WriteAllText(Path.Combine(mv.DefaultInstallDir, Settings.MarkerName), "{}");
            T.True("r12b installed before the cards (no card picked): 'Текущая', as on the screen", sv.IsInstalled(mv) && ReportSummary.Card(sv, mv) == "Текущая", ReportSummary.Card(sv, mv));
            sv.ActiveBuild["trv"] = SeparateBuild.Funky;
            T.Is("r12c the card picked at install: its name", ReportSummary.Card(sv, mv), "Сборка Funky");
            sv.ActiveBuild["trv"] = SeparateBuild.Custom;
            T.Is("r12d 'Build it yourself' picked: its name", ReportSummary.Card(sv, mv), "Собери сам");
            // the variant by what is installed: an 18+ mod switched on in MO2 means "с 18+", whatever the version
            File.WriteAllText(Path.Combine(pv, "modlist.txt"), "+No Ver\r\n+Ver Mod\r\n-Adult Pack Mod\r\n");
            T.Is("r12e the 18+ pack's mod installed but off: 'без 18+'", ReportSummary.Variant(sv, mv), "без 18+");
            File.WriteAllText(Path.Combine(pv, "modlist.txt"), "+No Ver\r\n+Ver Mod\r\n+Adult Pack Mod\r\n");
            T.Is("r12f the 18+ pack's mod on: 'с 18+'", ReportSummary.Variant(sv, mv), "с 18+");
        }
        // the 18+ words come from the modlist's data; every modlist with 18+ mods says it explicitly
        {
            var catf = System.Text.Json.JsonSerializer.Deserialize<CatalogFile>(File.ReadAllText(Path.Combine(BuildChoiceTests.RepoRoot(), "data", "catalog2.json")))!;
            var all = catf.Modlists.Concat(catf.Variants).ToList();
            var unset = all.Where(x => (ModChoices.AdultInBuild(x) || Addons.Adult(x.Id) != null) && x.SexualThemes == null).Select(x => x.Id).ToList();
            T.True("a18 every modlist with 18+ mods states 'sexualThemes' explicitly (no release without it)", unset.Count == 0, string.Join(", ", unset));
            Loc.Set("ru");
            string Age(string id) => Views.BeforeInstallWindow.AgeText(all.First(x => x.Id == id));
            T.Is("a18b Fallout 4: sexual themes", Age("fallout4"), "Нагота, откровенная одежда и сексуальные темы.");
            T.True("a18c Neon Nights and Starfield: nudity and revealing clothes", Age("neon-nights") == "Нагота и откровенная одежда." && Age("neon-nights-251") == Age("neon-nights") && Age("starfield") == Age("neon-nights"));
            T.True("a18d the in-build 18+ window: the same words by the same data; Neon's separate pack keeps 'sexual content'",
                Loc.T("addon.confirm.text.inbuild.sexual").StartsWith("Здесь есть нагота, откровенная одежда и сексуальные темы.") && Loc.T("addon.confirm.text.inbuild").StartsWith("Здесь есть нагота и откровенная одежда.")
                && Loc.T("addon.confirm.text").Contains("сексуальный контент") && Src("Views", "AddonWindow.cs").Contains("_m.SexualThemes == false ? \"addon.confirm.text.inbuild\" : \"addon.confirm.text.inbuild.sexual\""));
            Loc.Set("en");
            T.True("a18e EN", Views.BeforeInstallWindow.AgeText(all.First(x => x.Id == "fallout4")) == "Nudity, revealing clothes and sexual themes." && Loc.T("before.age.text") == "Nudity and revealing clothes."
                && Loc.T("addon.confirm.text.inbuild.sexual").StartsWith("This includes nudity, revealing clothes and sexual themes."));
            Loc.Set("ru");
            // the launcher says "ты" everywhere; PRIVACY.md is not the launcher
            var vy = new System.Text.RegularExpressions.Regex(@"(?<![А-Яа-яёЁ])(вы|вас|вам|вами|ваш\w*)(?![А-Яа-яёЁ])", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            var formal = Loc.Keys().Where(k => vy.IsMatch(Loc.Ru(k))).ToList();
            T.True("a19 no 'вы' / 'ваш' in the launcher's Russian texts", formal.Count == 0, string.Join(", ", formal));
        }
        T.True("r9b PRIVACY.md: Legal's 'tries to hide', the logs can be read first (RU and EN)",
            privacy.Contains("The launcher tries to hide the names of adult mods") && privacy.Contains("you can open the summary and logs first")
            && privacy.Contains("лаунчер старается скрыть") && privacy.Contains("сводку и журналы можно открыть и прочитать"));
        T.True("r9 PRIVACY.md: Legal's paragraph in English and Russian", privacy.Contains("**Technical summary in reports (only if you send the report).**")
            && privacy.Contains("**Сводка в отчёте (только если вы отправите отчёт).**"));
        FunkyLauncher.Tests.Held.DeleteDir(repDir, true);
        FunkyLauncher.Tests.Held.DeleteDir(dir, true);
    }

    /// <summary>Part 5: the screens of "without 18+".</summary>
    private static void NoAdultScreens()
    {
        var mods = Src("Views", "ModsWindow.cs");
        T.True("e18 'Make it yours' after 'without 18+': the 18+ mods' names and descriptions are not shown, one line instead",
            mods.Contains("_items = _items.Where(i => !hidden.Contains(i.Folder)).ToList();") && mods.Contains("Loc.T(\"mods.adult.hidden\")"));
        T.True("e18b no 'Tested for stability' for the variant without 18+", Src("Views", "SetupView.xaml.cs").Contains("if (Ml.StableTested && !(st.NoAdult && AdultInside))"));
        var set = Src("Views", "SettingsView.xaml.cs");
        T.True("e18c Settings: the answer with its date and 'Change'; from 'without 18+' with a modlist installed the word about saves first",
            set.Contains("AdultChange.Content = Loc.T(\"before.change\")") && set.Contains("Loc.T(\"adult.on.saves\")") && set.Contains("BeforeInstall.Forget(s);"));
        T.True("e18d where 18+ is part of the modlist, no 'not part of the main modlist'", Src("Views", "AddonWindow.cs").Contains("!ModChoices.AdultInBuild(_m) ? \"addon.confirm.text\" : _m.SexualThemes == false ? \"addon.confirm.text.inbuild\""));
        foreach (var lang in new[] { "ru", "en" })
        {
            Loc.Set(lang);
            foreach (var k in new[] { "settings.adult.full", "settings.adult.none", "settings.adult.asked", "adult.on.saves", "mods.adult.hidden", "addon.confirm.text.inbuild" })
                T.True($"e18e text {lang} {k}", Loc.T(k) != k && !Loc.T(k).Contains('—') && (lang == "ru" || !Loc.T(k).Any(c => c is >= 'А' and <= 'я')), Loc.T(k));
            T.True($"e18f {lang} the in-build text has no 'not part of the main modlist'", !Loc.T("addon.confirm.text.inbuild").Contains(lang == "ru" ? "не входит" : "not part"));
        }
        Loc.Set("ru");
        var s = new Settings();
        var m = new Modlist { Id = "tbe", Game = "Fallout 4", Installer = "nexus" };
        BeforeInstall.Answer(s, m, full: false);
        BeforeInstall.Forget(s);
        T.True("e18g 'Change': the answer and its date are forgotten, the next install asks again", s.AdultAnswer == "" && s.AdultAnsweredAt == null && !s.NoAdult);
    }

    /// <summary>Part 5: "without 18+" on the real data of Fallout 4 and Starfield.</summary>
    /// <summary>
    /// FL_REPORT_REAL=<folder>: summary.txt and mods.txt of Fallout 4 and GTA V built from this PC's real launcher
    /// settings and real install folders, read only: the settings are read into memory and never saved, nothing is launched,
    /// nothing is sent; the files go only into the given folder, masked as the report masks them.
    /// </summary>
    private static void ReportReal()
    {
        if (Environment.GetEnvironmentVariable("FL_REPORT_REAL") is not { Length: > 0 } outDir) return;
        var real = System.Text.Json.JsonSerializer.Deserialize<Settings>(File.ReadAllText(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FunkyLauncher", "settings.json")))!;
        var cat = System.Text.Json.JsonSerializer.Deserialize<CatalogFile>(File.ReadAllText(Path.Combine(BuildChoiceTests.RepoRoot(), "data", "catalog2.json")))!;
        var wasLists = Addons.InstalledListsDir;
        // like the window: the lists of the installed version (read only)
        Addons.InstalledListsDir = id => cat.Modlists.FirstOrDefault(x => x.Id == id) is { } il ? Services.ModlistRollback.InstalledLists(real, il) : null;
        foreach (var id in new[] { "fallout4", "gta5" })
        {
            var m = cat.Modlists.First(x => x.Id == id);
            var game = SystemCheck.FindGameAsync(m, CancellationToken.None).GetAwaiter().GetResult();
            var parts = ReportSummary.Build(real, m, game, "пример на данных компьютера, только чтение (17.12)");
            ReportMask.Hidden = ReportMask.HiddenNames(m.Id).Concat(parts.HiddenNames).Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(n => n.Length).ToList();
            var dir = Path.Combine(outDir, id);
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "summary.txt"), ReportMask.Text(parts.Summary), new System.Text.UTF8Encoding(true));
            File.WriteAllText(Path.Combine(dir, "mods.txt"), ReportMask.Text(parts.Mods), new System.Text.UTF8Encoding(true));
            Console.WriteLine($"   real example {id}: {parts.Summary.Length} + {parts.Mods.Length} chars, game {game?.Path ?? "not found"}");
        }
        Addons.InstalledListsDir = wasLists;
        ReportMask.Hidden = Array.Empty<string>();
    }

    /// <summary>our notes on the shots of "Простая установка".</summary>
    private static void ShotFixes()
    {
        var setupSrc = Src("Views", "SetupView.xaml.cs");
        T.True("s9 while the check runs: INSTALL works (a press waits for the check), no second 'Log in to Nexus' button",
            setupSrc.Contains("(noErrors || _checking)") && setupSrc.Contains("|| _checking || _checks.Any(IsNexusRow)") && setupSrc.Contains("while (_checking) await Task.Delay(200);"));
        T.True("s10 waiting out Nexus' limit (Run, nothing busy): 'Continue' on INSTALL", setupSrc.Contains("(!_busy && InstallState.Of(_main.Settings, Ml).State == InstallState.Run)")
            && setupSrc.Contains("var unfinished = Unfinished;"));
        var setup = Src("Views", "SetupView.xaml.cs");
        T.True("s1 while the install runs: one 'Pause' in INSTALL's place, no grey INSTALL",
            setup.Contains("InstallButton.Visibility = running ? Visibility.Collapsed : Visibility.Visible;"));
        T.True("s2 paused, stopped or waiting for the limit: the button says 'Continue'",
            setup.Contains("if (unfinished && !canPlayNow()) InstallButton.Content = Loc.T(\"setup.resume\");") && setup.Contains("if (Unfinished) return Loc.T(\"setup.resume\");"));
        T.True("s3 the bar stays on its percent when stopped", setup.Contains("var part = InstallState.PercentOf(_main.Settings, Ml);"));
        T.True("s4 the limit goes on by itself while the launcher is open (not after 'Pause')",
            setup.Contains("_main.ResumeAfterLimit();") && Src("MainWindow.xaml.cs").Contains("internal void ResumeAfterLimit()"));
        T.True("s5 a first install marks the card the player picked, 'Current' is not made up",
            setup.Contains("s.ActiveBuild[Ml.Id] = ModChoices.Custom(s, Ml) ? SeparateBuild.Custom : SeparateBuild.Funky;"));
        T.True("s6 GTA V 'did not start' says nothing of Mod Organizer and 3 minutes", Src("Views", "GtaWindow.cs").Contains("why, gta: true"));
        T.True("s6b the 'Before installing' window says 'only once' only for 18+ and the login",
            Src("Views", "BeforeInstallWindow.cs").Contains("if (steps.Any(x => x is BeforeInstall.Age or BeforeInstall.Login or BeforeInstall.NexusAdult))"));
        T.True("s6c the GTA disk before the install: no 'nothing in the game was changed'",
            Src("Services", "GtaInstallService.Builds.cs").Contains("Loc.F(\"gta.before.space\""));
        foreach (var lang in new[] { "ru", "en" })
        {
            Loc.Set(lang);
            T.True($"s7 {lang} GTA line without MO2 and 3 minutes", !Loc.T("problem.notstarted.text.gta").Contains("Mod Organizer") && Loc.T("problem.notstarted.text.gta").Contains("5"));
            T.True($"s7b {lang} the drive line has one colon", !Loc.F("disk.short.line", "C:", 1, 2).Contains("::"), Loc.F("disk.short.line", "C:", 1, 2));
            T.True($"s7c {lang} the disk before the GTA install says nothing of a change", !Loc.T("gta.before.space").Contains("ничего не меняли") && !Loc.T("gta.before.space").Contains("changed"));
            foreach (var k in new[] { "build.noadult.line", "problem.notstarted.text.gta", "gta.before.space", "setup.resume", "gta.problem.none" })
                T.True($"s7d {lang} {k}: a text, no long dash", Loc.T(k) != k && !Loc.T(k).Contains('—'));
        }
        Loc.Set("ru");
        T.Is("s8 the button after a stop", Loc.T("setup.resume"), "Продолжить");
    }

    private static void RealData()
    {
        foreach (var id in new[] { "fallout4", "starfield" })
            foreach (var f in Directory.GetFiles(Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons"), id + "-*.json"))
                File.Copy(f, Path.Combine(OnlineData.AddonsCache, Path.GetFileName(f)), true);
        foreach (var (id, game) in new[] { ("fallout4", "Fallout 4"), ("starfield", "Starfield") })
        {
            var m = new Modlist { Id = id, Game = game, Installer = "nexus" };
            var gone = ModChoices.WithoutAdult(m);
            var all = Addons.All(id).SelectMany(a => a.Mods).ToList();
            var off = all.Where(gone).Select(x => x.ModFolder).ToHashSet();
            if (id == "fallout4")
            {
                // the chat's list: 22 mods and 8 translations; 2 of the mods (rights not confirmed) are not in the launcher's lists at all
                T.Is("e17 Fallout 4 without 18+: 26 of the launcher's 394 left out (28.12: the Chinese stealth armour, 3 folders; 25.12: 12 own mods and their 7 Russian folders in place of 11 authors' mods and 6 translations; 22.12: the two preset mods wait with the eyes they need, in no list; Take Cover RU in; 23.12: 16 mods and 4 translations of 0.1.6 back, off)", $"{off.Count} of {all.Count}", "26 of 394");
                T.True("e17b ...the mods that need an 18+ one (presets, Project Valkyrie) and their translations go too",
                    off.Contains("Project Valkyrie") && off.Contains("RU - Project Valkyrie") && !all.Any(x => x.ModFolder is "10 Male Presets" or "Picturesque Presets - 9 Female")
                    && off.Contains("Outcasts and Remnants - Quest Mod Plus") && off.Contains("RU - Outcasts and Remnants - Quest Mod Plus RUS") && off.Contains("Enhanced Blood Textures"));
                // the faces of Piper, Curie and Cait are not in the launcher's lists yet (rights not confirmed), like the eyes they do not need
                T.True("e17c ...LooksMenu and Tales from the Commonwealth stay", all.Any(x => x.ModFolder == "LooksMenu")
                    && all.Any(x => x.ModFolder.EndsWith("Tales from the Commonwealth")) && !off.Any(x => x.StartsWith("LooksMenu") || x.EndsWith("Tales from the Commonwealth")));
            }
            else
            {
                T.Is("e17d Starfield without 18+: the chat's 10 mods and the KZ translation (23.12: 4 mods and 1 translation of 0.1.4 back, off)", $"{off.Count} of {all.Count}", "11 of 503"); // two mods out; 40 authors' mods, 6 Russian text folders and 1 translation out, 11 own mods in
                T.True("e17e ...the body and skin replacements go, the clothes made for ZBB stay (no file of theirs needs it)",
                    off.Any(x => x.StartsWith("ZBB - ZoNEs Beautiful Body")) && off.Any(x => x.StartsWith("STARQUEEN")) && off.Contains("KZ Aggregation of Scraps - RU"));
            }
            T.True($"e17f {id}: with 'install it all' nothing of this is left out by the 18+ answer", new Settings { AdultAnswer = "full" } is var full
                && all.Where(ModChoices.Filter(full, m)).Count() == all.Where(ModChoices.Filter(new Settings(), m)).Count());

            // the variant without 18+ has no file from a Nexus page marked Adult, nor a mod marked 18+ by its chat
            var no18 = new Settings { AdultAnswer = "none" };
            var left = all.Where(ModChoices.Filter(no18, m)).Where(x => x.AdultOnNexus == true || x.Adult18 || ModChoices.IsAdult(m, x)).Select(x => x.ModFolder).ToList();
            T.True($"e19 {id} without 18+: not one mod of a Nexus page marked Adult (or marked 18+) is left", left.Count == 0, string.Join(", ", left));
            var marked = all.Count(x => x.AdultOnNexus == true || x.Adult18 || ModChoices.IsAdult(m, x));
            T.True($"e19a {id}: the data has the marks at all (the check above is not empty)", marked > 0, marked.ToString());

            // the Russian names: the lines of the plugins left out are skipped, so the patch never lists a master that is not there
            var goneP = ModChoices.PluginsGone(no18, m);
            T.True($"e19b {id}: no plugin a kept mod needs is counted as gone",
                !all.Where(ModChoices.Filter(no18, m)).SelectMany(x => x.Plugins).Any(goneP.Contains));
            T.True($"e19c {id}: with 'install it all' no line is skipped", ModChoices.PluginsGone(new Settings { AdultAnswer = "full" }, m).Count == 0);
            var spec = TranslationService.Spec(m);
            var tmp = Path.Combine(Path.GetTempPath(), "fl-e19-" + id);
            Directory.CreateDirectory(tmp);
            foreach (var d in spec?.Dicts ?? new())
            {
                var src = Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons", d.Path.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(src)) { T.True($"e19d {id} dictionary {d.Path} is in the repo", false); continue; }
                var lines = File.ReadAllLines(src);
                var expect = lines.Skip(1).Count(l => l.IndexOf('\t') > 0 && goneP.Contains(l[..l.IndexOf('\t')].Trim()));
                var (file, skipped) = TranslationService.WithoutPlugins(src, goneP, tmp);
                var after = File.ReadAllLines(file);
                T.True($"e19d {id} {Path.GetFileName(src)}: {expect} lines of the plugins left out skipped, the header and the rest kept",
                    skipped == expect && after.Length == lines.Length - expect && after[0] == lines[0]
                    && !after.Skip(1).Any(l => l.IndexOf('\t') > 0 && goneP.Contains(l[..l.IndexOf('\t')].Trim()))
                    && (expect > 0 ? file != src : file == src), $"{skipped} of {expect}");
                if (id == "starfield" && Path.GetFileName(src) == "starfield-funky-names-ru.tsv")
                    T.Is("e19e Starfield: the 82 lines of KZ_AOS.esm (77) and EclipticNoSuit.esm (5)", skipped.ToString(), "82");
            }
            FunkyLauncher.Tests.Held.DeleteDir(tmp, true);

            // "To download" and the number of files of the note come from one count and both drop without 18+
            var empty = Path.Combine(Path.GetTempPath(), "fl-e19f-" + id);
            // MO2 with its size, as in the launcher's own list
            Catalog.Mo2 = JsonDocument.Parse(File.ReadAllText(Path.Combine(BuildChoiceTests.RepoRoot(), "data", "catalog2.json"))).RootElement.GetProperty("mo2").Deserialize<Mo2Source>();
            var sAll = new Settings { AdultAnswer = "full" }; sAll.InstallDirs[id] = empty; sAll.ModlistLang[id] = "ru";
            var sNo = new Settings { AdultAnswer = "none" }; sNo.InstallDirs[id] = empty; sNo.ModlistLang[id] = "ru";
            var (_, getAll, _) = DiskSpace.Archives(sAll, m);
            var (_, getNo, _) = DiskSpace.Archives(sNo, m);
            int fAll = DiskSpace.FilesToGet(sAll, m), fNo = DiskSpace.FilesToGet(sNo, m);
            var wAll = ModChoices.Filter(sAll, m); var wNo = ModChoices.Filter(sNo, m);
            foreach (var big in all.Where(x => wAll(x) && !wNo(x)).Select(x => (x.ModFolder, Size: (x.Archives.Count > 0 ? x.Archives : new List<AddonArchive> { x.Archive }).Sum(a => a.Size)))
                         .OrderByDescending(x => x.Size).Take(6))
                Console.WriteLine($"   e19f {id} left out: {big.ModFolder} {big.Size / 1073741824.0:0.00} GB");
            Console.WriteLine($"   e19f {id}: with 18+ {getAll / 1073741824.0:0.0} GB, {fAll} files; without {getNo / 1073741824.0:0.0} GB, {fNo} files");
            // 200: MO2 and the translators' archives are in the count too
            var modsOnly = all.Where(x => wAll(x) && x.Install.Type != "bundled").SelectMany(x => x.Archives.Count > 0 ? x.Archives : new List<AddonArchive> { x.Archive }).ToList();
            var tr = TranslationDeltaService.TranslatorArchives(sAll, m, _ => true); var trNo = TranslationDeltaService.TranslatorArchives(sNo, m, f => all.Any(x => x.ModFolder == f && wNo(x)));
            Console.WriteLine($"   200 {id}: translators' archives {tr.Count}, {tr.Sum(a => a.Size)} bytes, without 18+ {trNo.Count}; MO2 {Catalog.Mo2?.Size}");
            if (id == "fallout4")
            {
                T.Is("200 fallout4: all seven translators' archives counted, six without 18+", $"{tr.Count} {trNo.Count}", "7 6");
                var sEn = new Settings { AdultAnswer = "full" }; sEn.InstallDirs[id] = empty; sEn.ModlistLang[id] = "en";
                T.Is("200b the English version: none", TranslationDeltaService.TranslatorArchives(sEn, m, _ => true).Count, 0);
                var dl = Path.Combine(empty, "downloads"); sAll.DownloadDirs[id] = dl; Directory.CreateDirectory(dl);
                var one = Path.Combine(dl, tr[0].LocalFileName);
                using (var fs = File.Create(one)) fs.SetLength(tr[0].Size);
                var (_, less, _) = DiskSpace.Archives(sAll, m);
                T.True("200c an archive already in the folder: not to download", getAll - less == tr[0].Size && DiskSpace.FilesToGet(sAll, m) == fAll - 1, $"{getAll - less} {tr[0].Size}");
                File.Delete(one);
                Directory.CreateDirectory(empty); foreach (var f in new[] { "ModOrganizer.exe", "uibase.dll", "usvfs_x64.dll" }) File.Copy(typeof(DiskSpace).Assembly.Location, Path.Combine(empty, f), true); // whole, not the exe alone
                var (_, noMo2, _) = DiskSpace.Archives(sAll, m);
                T.True("200d MO2: its size counted until it is in the folder, never as a file to confirm on Nexus", DiskSpace.FilesToGet(sAll, m) == fAll && Catalog.Mo2 is { Size: > 0 } mm && getAll - noMo2 == mm.Size, $"{getAll - noMo2} {Catalog.Mo2?.Size}");
                FunkyLauncher.Tests.Held.DeleteDir(empty, true);
            }
            T.True($"e19f {id}: without 18+ less to download and fewer files", getNo < getAll && fNo < fAll && fNo > 0, $"{getAll}/{getNo} {fAll}/{fNo}");
        }
        // a new player's
        // "Build it yourself" saves the required mods only (SetupView.PickBuild), the size and the files counted from them
        foreach (var f in Directory.GetFiles(Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons"), "neon-nights-251-*.json"))
            File.Copy(f, Path.Combine(OnlineData.AddonsCache, Path.GetFileName(f)), true);
        foreach (var (id, game) in new[] { ("neon-nights-251", "Cyberpunk 2077"), ("starfield", "Starfield") })
        {
            var m = new Modlist { Id = id, Game = game, Installer = "nexus" };
            var dir = Path.Combine(Path.GetTempPath(), "fl-e19g-" + id);
            var sAll = new Settings { AdultAnswer = "full" }; sAll.InstallDirs[id] = dir; sAll.ModlistLang[id] = "ru";
            var sCore = new Settings { AdultAnswer = "full" }; sCore.InstallDirs[id] = dir; sCore.ModlistLang[id] = "ru";
            var core = ModChoices.CoreOnly(sCore, m);
            if (core != null) ModChoices.Save(sCore, m, core.Select(x => (x.Key, x.Value)));
            var (_, getAll, _) = DiskSpace.Archives(sAll, m);
            var (_, getCore, _) = DiskSpace.Archives(sCore, m);
            int fAll = DiskSpace.FilesToGet(sAll, m), fCore = DiskSpace.FilesToGet(sCore, m);
            Console.WriteLine($"   e19g {id}: whole {getAll / 1073741824.0:0.0} GB, {fAll} files; required only {getCore / 1073741824.0:0.0} GB, {fCore} files");
            T.True($"e19g {id}: 'Build it yourself' with the required mods only: less to download and fewer files", core != null && getCore < getAll && fCore < fAll, $"{getAll}/{getCore} {fAll}/{fCore}");
        }
        NeonAdultQuestion();
    }

    /// <summary>
    /// Neon Nights 2.50 asks about 18+ in the picked card, its 18+ stays a pack
    /// of its own. The age answer of another modlist never switches its 18+ on or off: new install yes / without, installed with
    /// 18+ off and "yes" elsewhere, installed with 18+ on, an update and "Check files" (the same packs) — the set is as before.
    /// </summary>
    private static void NeonAdultQuestion()
    {
        foreach (var f in Directory.GetFiles(Path.Combine(BuildChoiceTests.RepoRoot(), "data", "addons"), "neon-nights-*.json"))
            if (!Path.GetFileName(f).StartsWith("neon-nights-251")) File.Copy(f, Path.Combine(OnlineData.AddonsCache, Path.GetFileName(f)), true);
        var m = new Modlist { Id = "neon-nights", Game = "Cyberpunk 2077", Installer = "nexus" };
        var adult = Addons.Adult(m.Id)!;
        T.True("e19h Neon 2.50: no 'adultInBuild' in its data, the 18+ pack is its own (17 mods)", !ModChoices.AdultInBuild(m) && adult.Mods.Count == 17, adult.Mods.Count.ToString());
        T.True("e19h2 ...so the question is in the card", Views.SetupView.AdultInCard(m));
        T.True("e19h3 Atomic, Nova, Runner (18+ inside): no question in the card, the age window as before",
            !Views.SetupView.AdultInCard(new Modlist { Id = "fallout4", Installer = "nexus" }) && !Views.SetupView.AdultInCard(new Modlist { Id = "starfield", Installer = "nexus" }));
        var all = Addons.All(m.Id).SelectMany(a => a.Mods).ToList();
        string Set(Settings s) { var w = ModChoices.Filter(s, m); return string.Join("|", all.Where(w).Select(x => x.ModFolder).OrderBy(x => x)); }
        var dir = Path.Combine(Path.GetTempPath(), "fl-e19h");
        Settings S(string answer, bool packOn, bool wish)
        {
            var s = new Settings { AdultAnswer = answer }; s.InstallDirs[m.Id] = dir; s.ModlistLang[m.Id] = "ru";
            AddonService.Prefs(s, adult).On = packOn; if (wish) s.AdultWanted.Add(m.Id);
            return s;
        }
        var baseline = S("", false, false);
        var (_, getOff, _) = DiskSpace.Archives(baseline, m);
        var on0 = S("", true, false); var (_, getOn, _) = DiskSpace.Archives(on0, m);
        T.True("e19h4 the 18+ pack adds to the download only when it is on", getOn > getOff, $"{getOff}/{getOn}");
        foreach (var (name, s, packOn) in new[]
        {
            ("new install, 'I'm 18'", S("full", false, true), false),
            ("new install, 'Install without 18+'", S("none", false, false), false),
            ("installed, 18+ off, 'yes' from another modlist", S("full", false, false), false),
            ("installed, 18+ on, 'without 18+' from another modlist", S("none", true, false), true),
            ("installed, 18+ on, 'yes'", S("full", true, false), true),
        })
        {
            var before = Set(s);
            ModChoices.SyncPacks(s, m); // the install, the update and "Check files" sync the packs from the choices first
            T.True($"e19h5 {name}: the 18+ pack's switch is as it was ({packOn})", AddonService.Prefs(s, adult).On == packOn);
            T.True($"e19h6 {name}: the mods of the modlist are the same as without any answer", Set(s) == before && before == Set(baseline));
            T.True($"e19h7 {name}: no age window from the 18+-inside path", ModChoices.WantedAdult(s, m) == 0);
            var (_, get, _) = DiskSpace.Archives(s, m);
            T.True($"e19h8 {name}: the download as before for its own 18+ state", get == (packOn ? getOn : getOff), $"{get}");
            T.True($"e19h9 {name}: installed, the card shows the pack's own state", Views.SetupView.AdultTicked(s, m, adult, true, null, false) == packOn);
            T.True($"e19h10 {name}: update, on stays on, off stays off unless wished on this page",
                Views.SetupView.AdultTicked(s, m, adult, false, null, true) == (packOn || s.AdultWanted.Contains(m.Id)));
        }
        T.True("e19h11 new install: the card shows the wish made on this page, not the age answer",
            Views.SetupView.AdultTicked(S("full", false, false), m, adult, false, null, false) == false && Views.SetupView.AdultTicked(S("", false, true), m, adult, false, null, false));
    }

    /// <summary>Part 6: GTA V in the same order (INSTALL before the login, one window, "Pause", the download going on by itself, the reason).</summary>
    private static void Gta(string data)
    {
        var gta = new Modlist { Id = "tbg2", Game = "GTA V", Installer = "gta" };
        var key = GtaBackground.Key("funky", 0, Path.Combine(data, "no-such-gta"));
        T.Is("e14 the GTA state keeps the build, its version and the game folder", GtaBackground.Parse(key)?.To + " " + GtaBackground.Parse(key)?.Level, "funky 0");
        var s = new Settings();
        InstallState.Set(s, gta, InstallState.Paused, key);
        GtaBackground.Start(s, gta, _ => { });
        T.True("e14b 'Pause': the GTA download does not go on by itself", !GtaBackground.Running && InstallState.Of(s, gta).State == InstallState.Paused);
        InstallState.Set(s, gta, InstallState.Run, key);
        GtaBackground.Start(s, gta, _ => { });
        T.True("e14c the game folder is gone: nothing runs, it is not tried again at every start", !GtaBackground.Running && InstallState.Of(s, gta).State == InstallState.Stopped);
        var st = new BeforeInstall.State(false, "", true, false, false, false, true, false, true);
        T.Is("e14d GTA V's window: the login and the disk, no 18+ question", string.Join(",", BeforeInstall.Open(st)), "login,disk");

        var w = Src("Views", "GtaWindow.cs");
        T.True("e15 INSTALL before the Nexus login: the one window asks it (with the disk), only what is left",
            w.Contains("BeforeInstallWindow.Ask(this, false, new BeforeInstallWindow.Context") && w.Contains("NexusDownloads = GtaInstallService.NeedsNexus(p0, downloads)"));
        T.True("e15b the archives come first, the game untouched; INSTALL is 'Pause' meanwhile",
            w.Contains("if (!await FetchAsync(p0, downloads, progress") && w.Contains("_fetch != null ? Loc.T(\"inst.pause\")")
            && w.Contains("if (_fetch != null) { _fetch.Cancel(); return; }") && w.Contains("await InstallAsync();"));
        T.True("e15c closing the window lets the download go on; the game folder only by the button",
            w.Contains("if (!_busy || _fetch != null) Close();") && w.Contains("if (!IsVisible) { AppLog.Write(\"gta: archives downloaded with the window closed"));
        T.True("e15d a new build does not start with archives missing; the disk answered 'install anyway' is kept",
            w.Contains("!(check.NoSpace && spaceAccepted) && (newBuild ||"));
        var bg = Src("Services", "GtaBackground.cs");
        T.True("e15e the download going on by itself never writes into the game folder", bg.Contains("GtaInstallService.PrefetchAsync(") && !bg.Contains("SwitchAsync(")
            && !bg.Contains("InstallScriptHook") && bg.Contains("GtaInstallService.GameRunning()"));
        T.True("e15f 'Pause' stops between files too", Src("Services", "GtaInstallService.Builds.cs").Contains("token.ThrowIfCancellationRequested(); // 17.12"));
        T.True("e15g the GTA download counts as an install (no launcher update offered meanwhile)", Src("MainWindow.xaml.cs").Contains("|| Services.GtaBackground.Running"));
        T.True("e16 GTA V did not come up: the window says it found no cause, a guess with 'maybe', the report as the main button",
            w.Contains("WatchStart(_s, _m, mods);") && w.Contains("new ProblemDiagnosis(ProblemReason.Unknown, Loc.T(\"gta.problem.none\"), ProblemChoice.Report)"));
        foreach (var lang in new[] { "ru", "en" })
        {
            Loc.Set(lang);
            foreach (var k in new[] { "gta.fetch.done", "gta.problem.none" })
                T.True($"e16b text {lang} {k}", Loc.T(k) != k && !Loc.T(k).Contains('—') && (lang == "ru" || !Loc.T(k).Any(c => c is >= 'А' and <= 'я')), Loc.T(k));
        }
        Loc.Set("ru");
        T.True("e16c the GTA guess says 'maybe'", Loc.T("gta.problem.none").Contains("Возможно"));
    }

    /// <summary>Part 4: "The modlist is installed" with PLAY on the same page, the subscribe window later, "The game did not start".</summary>
    private static void End()
    {
        foreach (var lang in new[] { "ru", "en" })
        {
            Loc.Set(lang);
            var files = LaunchProblem.Diagnose(new LaunchReport(LaunchResult.NotStarted, TimeSpan.Zero, null), new[] { "Body", "Outfits" });
            T.True($"e11 {lang} files missing: the cause named, with 'maybe' for the guess, the main button restores them",
                files.Reason == ProblemReason.MissingFiles && files.Main == FunkyLauncher.Views.ProblemChoice.Repair && files.Text.Contains("Body")
                && (lang == "ru" ? files.Text.Contains("Возможно") : files.Text.Contains(" may ")), files.Text); // the our EN: "may have"
            var crash = LaunchProblem.Diagnose(new LaunchReport(LaunchResult.Crashed, TimeSpan.FromMinutes(3), @"C:\x\crash.txt"), Array.Empty<string>());
            T.True($"e11b {lang} a crash report: the report is the main button", crash.Reason == ProblemReason.CrashReport && crash.Main == FunkyLauncher.Views.ProblemChoice.Report);
            var none = LaunchProblem.Diagnose(new LaunchReport(LaunchResult.ClosedEarly, TimeSpan.FromSeconds(5), null), Array.Empty<string>());
            T.True($"e11c {lang} nothing found: it says so and offers the report to support", none.Reason == ProblemReason.Unknown && none.Main == FunkyLauncher.Views.ProblemChoice.Report
                && none.Text.Contains(lang == "ru" ? "не нашёл причину" : "found no cause"), none.Text);
            foreach (var k in new[] { "problem.files.button", "problem.send", "inst.done", "inst.pause", "inst.paused", "inst.resuming", "inst.resume.needs", "inst.limit.wait", "inst.net.waiting", "inst.continue" })
                T.True($"e11d text {lang} {k}", Loc.T(k) != k && !Loc.T(k).Contains('—') && (lang == "ru" || !Loc.T(k).Any(c => c is >= 'А' and <= 'я')), Loc.T(k));
        }
        Loc.Set("ru");
        var lib = Src("Views", "LibraryView.xaml.cs");
        T.True("e12 the window gets what the launcher found (modlist files checked first)", lib.Contains("LaunchProblem.Diagnose(report, await Task.Run(() => LaunchProblem.Missing(_main.Settings, m)),"));
        var win = Src("Views", "LaunchProblemWindow.xaml.cs");
        T.True("e12b one main button: the report is not shown twice", win.Contains("ReportButton.Visibility = _why.Main == ProblemChoice.Report ? Visibility.Collapsed"));
        var setup = Src("Views", "SetupView.xaml.cs");
        T.True("e13 the end: 'The modlist is installed' in green, PLAY on the same page", setup.Contains("ProgressText.Foreground = (Brush)FindResource(\"Ok\");")
            && setup.Contains("PlayButton.Visibility = canPlay && !_busy"));
        T.True("e13b the subscribe window is not shown over the finished install", !setup.Contains("SubscribeWindow.ShowOnce(") && setup.Contains("SubscribePending.Add(Ml.Id)"));
        var main = Src("MainWindow.xaml.cs");
        T.True("e13c ...it comes at the next start, once, not over an install, only after the first PLAY",
            main.Contains("if (InstallRunning || OwnedWindows.Count > 0 || !IsVisible) return;") && main.Contains("Settings.SubscribePending.FirstOrDefault(Settings.PlayedOnce.Contains)")
            && main.Contains("Settings.SubscribePending.Remove(id);") && lib.Contains("s.PlayedOnce.Add(m.Id)"));
        T.True("e13d EN keeps its own rule (once ever), RU once per modlist", Src("Views", "SubscribeWindow.cs").Contains("if (s.SubscribeShown) return;"));
    }

    /// <summary>Part 3: "Pause", the install going on by itself at the launcher's start, no launcher update offered meanwhile.</summary>
    private static void Resume(string data)
    {
        var fo = new Modlist { Id = "tbr", Game = "Fallout 4", Installer = "nexus", DefaultInstallDir = Path.Combine(data, "tbr") };
        var sf = new Modlist { Id = "tbq", Game = "Starfield", Installer = "nexus", DefaultInstallDir = Path.Combine(data, "tbq") };
        var gta = new Modlist { Id = "tbg", Game = "GTA V", Installer = "gta" };
        var list = new[] { fo, sf, gta };
        var s = new Settings();
        InstallState.Set(s, fo, InstallState.Run);
        s.Save();
        // the launcher was closed in the middle of the download (or the PC restarted): the next start reads it back
        var back = Settings.Load();
        T.Is("e9 closed in the middle of a download: at the next start it goes on by itself", InstallState.ToResume(back, list, _ => false, DateTime.Now)?.Id, "tbr");
        T.Is("e9b ...not while the game runs", InstallState.ToResume(back, list, _ => true, DateTime.Now)?.Id ?? "none", "none");
        InstallState.After(back, fo, InstallOutcome.Cancelled, paused: true, limit: false, null);
        T.Is("e9c 'Pause': it does not go on by itself", InstallState.ToResume(back, list, _ => false, DateTime.Now)?.Id ?? "none", "none");
        T.Is("e9d ...it waits for the button", InstallState.Of(back, fo).State, InstallState.Paused);
        InstallState.Set(back, fo, InstallState.Run);
        InstallState.After(back, fo, InstallOutcome.Failed, paused: false, limit: false, null);
        T.Is("e9e stopped for a reason the player fixes (old login, manual files, error): not again by itself", InstallState.ToResume(back, list, _ => false, DateTime.Now)?.Id ?? "none", "none");
        InstallState.Set(back, fo, InstallState.Run);
        InstallState.After(back, fo, InstallOutcome.Failed, paused: false, limit: true, null);
        T.True("e9f the Nexus limit: its time is kept, nothing starts before it",
            back.NexusWaitUntil is { } until && until > DateTime.Now.AddMinutes(50) && InstallState.ToResume(back, list, _ => false, DateTime.Now) == null);
        // the limit without a pause: once Nexus' time is over, it goes on by itself; the bar keeps its percent
        T.Is("e9f2 ...after Nexus' time the install stopped by the limit goes on by itself", InstallState.ToResume(back, list, _ => false, DateTime.Now.AddHours(2))?.Id ?? "none", "tbr");
        InstallState.Set(back, fo, InstallState.Paused, null, 0.52);
        InstallState.Set(back, fo, InstallState.Paused);
        T.Is("e9f3 the percent reached is kept for the bar", InstallState.PercentOf(back, fo).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), "0.52");
        InstallState.After(back, fo, InstallOutcome.Failed, paused: true, limit: false, null, 0.6);
        T.Is("e9f4 'Pause' during the limit: only by the button", InstallState.Of(back, fo).State, InstallState.Stopped);
        InstallState.Clear(back, fo);
        InstallState.Set(back, sf, InstallState.Run, Path.Combine(data, "tbq-0.2"));
        T.Is("e9g ...and after it the unfinished one goes on (an update keeps its folder)",
            InstallState.ToResume(back, list, _ => false, DateTime.Now.AddHours(2))?.Id + " " + Path.GetFileName(InstallState.Of(back, sf).UpdateDir), "tbq tbq-0.2");
        InstallState.After(back, sf, InstallOutcome.Success, false, false, null);
        T.True("e9h done: forgotten", InstallState.Of(back, sf).State == null);
        InstallState.Set(back, gta, InstallState.Run);
        T.True("e9i GTA V is not continued from here (its own window)", InstallState.ToResume(back, new[] { gta }, _ => false, DateTime.Now.AddHours(2)) == null);

        var setup = Src("Views", "SetupView.xaml.cs");
        T.True("e10 'Pause' during an install, its stop is not 'goes on by itself'", setup.Contains("CancelButton.Content = Loc.T(\"inst.pause\")")
            && setup.Contains("InstallState.After(s, Ml, outcome, _pausing"));
        T.True("e10b going on by itself never opens a window: what needs the player waits for the button",
            setup.Contains("await InstallAsync(auto: true)") && Src("Views", "BeforeInstallWindow.cs").Contains("if (auto) {"));
        T.True("e10c an unfinished update goes on like an install", setup.Contains("if (Updating) await InstallAsync(Mo2Profile.IsNexusList(Ml) ? null : dir ?? s.UpdateDir(Ml), auto: true);"));
        var main = Src("MainWindow.xaml.cs");
        T.True("e10d the launcher's start goes on with it", main.Contains("_ = ResumeUnfinishedAsync()"));
        T.True("e10e no launcher update offered while an install runs or goes on by itself", main.Contains("!_startLooked && Settings.InstallRuns.Any(r => r.Value.State == Services.InstallState.Run")
            && Src("Views", "HomeView.xaml.cs").Contains("while (_main.InstallRunning)"));
        var all = string.Join("\n", Directory.GetFiles(Path.Combine(BuildChoiceTests.RepoRoot(), "src", "FunkyLauncher"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains("\\obj\\") && !f.Contains("\\bin\\")).Select(File.ReadAllText));
        T.True("e10f nothing goes into the Windows start-up", !all.Contains(@"CurrentVersion\Run") && !all.Contains("Startup\")"));
    }

    /// <summary>Part 2: the connection is waited out, the Nexus limit and the other reasons stop with their reason, no Premium explained once.</summary>
    /// <summary>(flaws #25, 26, 28): the screenshot goes with its length and goes again after a broken connection (a local port, no network).</summary>
    private static void FlawUpload()
    {
        // each connection: 'x' = cut in the middle of the body, a number = that answer after the whole body
        (List<string> Heads, List<int> Got, string Result) Try(byte[] body, params string[] plan)
        {
            var l = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            l.Start();
            var heads = new List<string>(); var got = new List<int>();
            var serve = Task.Run(async () =>
            {
                foreach (var step in plan)
                {
                    using var c = await l.AcceptTcpClientAsync();
                    var st = c.GetStream();
                    var all = new MemoryStream(); var buf = new byte[65536]; var head = -1;
                    while (true)
                    {
                        var n = await st.ReadAsync(buf);
                        if (n == 0) break;
                        all.Write(buf, 0, n);
                        if (head < 0) { head = System.Text.Encoding.Latin1.GetString(all.ToArray()).IndexOf("\r\n\r\n", StringComparison.Ordinal); if (head >= 0) head += 4; }
                        if (head >= 0 && step == "x" && all.Length > head + 1000) { c.Client.LingerState = new System.Net.Sockets.LingerOption(true, 0); break; }
                        if (head >= 0 && all.Length >= head + body.Length) break;
                    }
                    heads.Add(System.Text.Encoding.Latin1.GetString(all.ToArray(), 0, Math.Max(head, 0))); got.Add((int)all.Length - head);
                    if (step != "x") await st.WriteAsync(System.Text.Encoding.ASCII.GetBytes($"HTTP/1.1 {step} X\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"));
                }
            });
            string result;
            try
            {
                using var r = FlawReport.PostAsync($"http://127.0.0.1:{((System.Net.IPEndPoint)l.LocalEndpoint).Port}/flaw", body, true, CancellationToken.None, pauseMs: 10).GetAwaiter().GetResult();
                result = ((int)r.StatusCode).ToString();
            }
            catch (PlayerError ex) { result = ex.Message; }
            serve.Wait(5000); l.Stop();
            return (heads, got, result);
        }
        var big = new byte[6 * 1024 * 1024];
        var ok = Try(big, "200");
        T.True("f1 the screenshot goes with its length, not in chunks", ok.Result == "200" && ok.Got[0] == big.Length
            && ok.Heads[0].Contains($"Content-Length: {big.Length}", StringComparison.OrdinalIgnoreCase) && !ok.Heads[0].Contains("chunked", StringComparison.OrdinalIgnoreCase), ok.Result);
        var cut = Try(big, "x", "504", "200");
        T.True("f2 cut once, then 504: it goes again by itself and arrives whole", cut.Result == "200" && cut.Heads.Count == 3 && cut.Got[2] == big.Length, cut.Result + " " + cut.Heads.Count);
        var dead = Try(big, "504", "504", "504");
        T.Is("f3 three tries, then the player's text", dead.Result, Loc.T("chat.err.slow"));
        var broken = Try(big, "x", "x", "x");
        T.True("f4 three cuts: a plain text, no 'copying content to a stream'", broken.Result.StartsWith(Loc.T("chat.err.net").Split('{')[0]) && !broken.Result.Contains("copying content", StringComparison.OrdinalIgnoreCase), broken.Result);
        T.Is("f5 another answer (429) comes back at once", Try(big, "429").Result, "429");
        T.True("f6 nothing with a file is streamed without a length any more", !Src("Services", "FlawReport.cs").Contains("PostAsJsonAsync"));
    }

    private static void Network()
    {
        var setup = Src("Views", "SetupView.xaml.cs");
        T.True("e8 no question when Nexus does not answer before the install: it starts and waits", !setup.Contains("Loc.T(\"nexus.reach.text\")"));
        T.True("e8b 'Logged in without Premium' is explained once", setup.Contains("if (_main.Settings.NoPremiumExplained)") && setup.Contains("_main.Settings.NoPremiumExplained = true;"));
        var manual = Src("Views", "ManualDownloadWindow.xaml.cs");
        T.True("e8c 'Log in again' stays in the manual window for a Premium player with the wrong login", manual.Contains("ReloginButton.Visibility = CanRelogin && PremiumAsked"));
        var dl = Src("Services", "AddonService.cs");
        T.True("e8d an old login, the limit and a removed file stop at once (not waited out)", dl.Contains("LoginExpired = true;") && dl.Contains("RateLimited = true;")
            && dl.Contains("return DownloadOutcome.Gone;"));
        T.True("e8e after the fifth pause no more often than every 5 minutes", AddonService.NetForeverPause >= TimeSpan.FromMinutes(5) || AddonService.NetForeverPause == TimeSpan.FromMilliseconds(1));
        T.Is("e8f the five growing pauses", string.Join(",", Src("Services", "AddonService.cs").Contains("NetRetryPauses = { TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30) }")
            && Src("Services", "AddonService.cs").Contains("NetWaitPauses = { TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(5) }")
            && Src("Services", "AddonService.cs").Contains("NetForeverPause = TimeSpan.FromMinutes(5)")), "True");
    }

    private static void Texts()
    {
        var keys = new[]
        {
            "before.title", "before.intro", "before.age.title", "before.age.text", "before.age.full", "before.age.none", "before.age.legal",
            "before.age.full.title", "before.age.none.title", "before.age.none.hint", "before.change", "before.ok", "before.login.title",
            "before.login.hint", "before.login.go", "before.login.wj", "before.login.wait", "before.login.fail", "before.login.done",
            "before.n18.title", "before.n18.hint", "before.n18.open", "before.path.title", "before.path.hint", "before.path.use", "before.path.keep",
            "before.files.title", "before.files.hint", "before.disk.title", "before.anyway", "before.starting", "setup.blocked",
        };
        foreach (var lang in new[] { "ru", "en" })
        {
            Loc.Set(lang);
            foreach (var k in keys)
            {
                var t = Loc.T(k);
                T.True($"e0 text {lang} {k}", t != k && !t.Contains('—') && (lang == "ru" || !t.Any(c => c is >= 'А' and <= 'я' or 'ё' or 'Ё')), t);
            }
        }
        // word for word, right in the window
        Loc.Set("ru");
        T.Is("e0b the line of Legal (RU)", Loc.T("before.age.legal"), "Нажимая «Мне есть 18», ты подтверждаешь, что тебе исполнилось 18 и такой контент разрешён законом там, где ты живёшь.");
        Loc.Set("en");
        T.Is("e0c the line of Legal (EN)", Loc.T("before.age.legal"), "By pressing “I’m 18 or older”, you confirm that you are 18 or older and that such content is legal where you live.");
        T.True("e0d the EN button starts with the words the line names", Loc.T("before.age.full").StartsWith("I’m 18 or older"));
        Loc.Set("ru");
        T.True("e0e the RU button starts with the words the line names", Loc.T("before.age.full").StartsWith("Мне есть 18"));
    }

    private static void Steps()
    {
        static string Open(bool hasAdult = true, string answer = "", bool nexus = true, bool login = false, bool shown = false, bool wanted = true,
            bool plain = true, bool files = false, bool disk = false) =>
            string.Join(",", BeforeInstall.Open(new BeforeInstall.State(hasAdult, answer, nexus, login, shown, wanted, plain, files, disk)));
        T.Is("e1 a new player: 18+ first, then the login, then 18+ on Nexus", Open(), "age,login,nexus18");
        T.Is("e1b ...and every other question in the same window, after them", Open(plain: false, files: true, disk: true), "age,login,nexus18,path,files,disk");
        T.Is("e2 answered and logged in, Nexus 18+ done: no window", Open(answer: "full", login: true, shown: true), "");
        T.Is("e2b the answer is kept: not asked again at the next install or update", Open(answer: "none", login: true), "");
        T.Is("e2c without 18+: no 'show 18+ on Nexus'", Open(answer: "none"), "login");
        T.Is("e2d all 18+ mods switched off in 'Make it yours': no 'show 18+ on Nexus'", Open(answer: "full", wanted: false), "login");
        T.Is("e2e a modlist with no 18+: no age question", Open(hasAdult: false), "login");
        T.Is("e2f a modlist Wabbajack installs (no Nexus lists): no login step here", Open(hasAdult: false, nexus: false), "");
        T.Is("e2g 'show 18+ on Nexus' is asked once", Open(answer: "full", shown: true), "login");
    }

    private static void NoAdult(string data)
    {
        var a1 = Mod("Nude"); a1.Adult18 = true;
        var marked = Mod("MarkedOnNexus"); marked.AdultOnNexus = true;
        var ru = Mod("Body RU"); ru.OnlyWith = "adult";
        Pack("tbe", "main", Mod("Core"), a1, marked, Mod("Weather"));
        Pack("tbe", "adult", Mod("Body"), Mod("Outfits"));
        Pack("tbe", "ru", ru, Mod("Weather RU"));
        var order = new ModOrder { ModlistId = "tbe", Modlist = new() { "Core", "Nude", "MarkedOnNexus", "Weather", "Body", "Outfits" }, AdultInBuild = true };
        File.WriteAllText(Path.Combine(OnlineData.AddonsCache, "tbe-order.json"), JsonSerializer.Serialize(order));
        var m = new Modlist { Id = "tbe", Game = "Fallout 4", Installer = "nexus", DefaultInstallDir = Path.Combine(data, "tbe") };
        var main = Addons.Base("tbe")!;
        var adult = Addons.Adult("tbe")!;
        var all = main.Mods.Concat(adult.Mods).Concat(Addons.Russian("tbe")!.Mods).ToList();

        var s = new Settings();
        T.Is("e3 not answered yet: Funky's modlist with the 18+ mods", string.Join(",", all.Where(ModChoices.Filter(s, m)).Select(x => x.ModFolder)),
            "Core,Nude,MarkedOnNexus,Weather,Body,Outfits,Body RU,Weather RU");
        BeforeInstall.Answer(s, m, full: false);
        T.Is("e3b without 18+: the 18+ mods are not downloaded (adult18, Nexus mark, the 18+ pack, its translation)",
            string.Join(",", all.Where(ModChoices.Filter(s, m)).Select(x => x.ModFolder)), "Core,Weather,Weather RU");
        T.Is("e3c ...the same through the download list of each pack", string.Join(",", AddonService.Wanted(s, m, adult, true).Select(x => x.ModFolder)) + "|"
            + string.Join(",", AddonService.Wanted(s, m, main, true).Select(x => x.ModFolder)), "|Core,Weather");
        T.True("e3d ...the 18+ pack is off (the install does not add it)", !AddonService.Prefs(s, adult).On);
        T.Is("e3e ...no 18+ mod wanted: no age window before an update", ModChoices.WantedAdult(s, m), 0);
        T.True("e3f the answer is kept with its date", s.AdultAnswer == "none" && s.AdultAnsweredAt != null && s.NoAdult);
        // an update: the new version brings one more 18+ mod; the player without 18+ does not get it
        var newer = Mod("NewOutfit"); newer.Adult18 = true;
        Pack("tbe", "main", Mod("Core"), a1, marked, Mod("Weather"), newer, Mod("NewWeather"));
        T.Is("e4 an update without 18+ does not add the new 18+ mod", string.Join(",", Addons.Base("tbe")!.Mods.Where(ModChoices.Filter(s, m)).Select(x => x.ModFolder)),
            "Core,Weather,NewWeather");
        // the answer saved and read back (settings.json on this PC only)
        s.Save();
        var back = Settings.Load();
        T.True("e4b the answer stays after a restart", back.AdultAnswer == "none" && back.AdultAnsweredAt != null);
        BeforeInstall.Forget(s);
        T.True("e5 'Change': the question is asked again", s.AdultAnswer == "" && s.AdultAnsweredAt == null);
        BeforeInstall.Answer(s, m, full: true);
        T.True("e5b 'I am 18': the 18+ mods come back, the age is confirmed for the 18+ pack",
            adult.Mods.All(ModChoices.Filter(s, m)) && AddonService.Prefs(s, adult).On && AddonService.Prefs(s, adult).ConfirmedAt != null);
        // other modlists keep their own 18+ add-on: the answer does not take mods out of a modlist without 18+ inside
        var other = new Modlist { Id = "tbz", Game = "Cyberpunk 2077", Installer = "nexus" };
        var mz = Mod("Marked"); mz.AdultOnNexus = true;
        Pack("tbz", "main", Mod("Base"), mz);
        File.WriteAllText(Path.Combine(OnlineData.AddonsCache, "tbz-order.json"), JsonSerializer.Serialize(new ModOrder { ModlistId = "tbz", Modlist = new() { "Base", "Marked" } }));
        var none = new Settings { AdultAnswer = "none" };
        T.True("e5c a modlist without 18+ inside is not changed by the answer", Addons.Base("tbz")!.Mods.All(ModChoices.Filter(none, other)));
        foreach (var f in Directory.GetFiles(OnlineData.AddonsCache, "tb?-*.json").Where(f => Path.GetFileName(f).StartsWith("tbe-") || Path.GetFileName(f).StartsWith("tbz-"))) File.Delete(f);
    }

    private static void Page()
    {
        var check = Src("Services", "SystemCheck.cs");
        T.True("e6 the Nexus login is no stop: INSTALL works before it", check.Contains("new CheckItem(CheckState.Warning, Loc.T(\"check.nexus.no\")")
            && !check.Contains("new CheckItem(CheckState.Error, Loc.T(\"check.nexus.no\")"));
        var setup = Src("Views", "SetupView.xaml.cs");
        T.True("e6b INSTALL grey only for real stops, the reason under it", setup.Contains("BlockedText.Text = stops.Count > 0"));
        T.True("e6c the old chain of windows is gone (age, path, files, disk: one window)", setup.Contains("if (!await BeforeInstallAsync(auto)) return;")
            && !setup.Contains("AdultAgeOk()") && !setup.Contains("DiskSpace.Confirm(_main, _main.Settings, Ml, update: Installed)") && !setup.Contains("\"plainpath.text\""));
        T.True("e6d reinstalling over the player's own modlist stays an explicit question, not remembered",
            setup.Contains("Loc.T(\"inst.wj.reinstall.text\")") && !setup.Contains("ReinstallAccepted"));
        var win = Src("Views", "BeforeInstallWindow.cs");
        T.True("e7 the window starts the install by itself once every step is done", win.Contains("var all = steps.All(Done);") && win.Contains("DialogResult = true"));
        T.True("e7b closed: nothing is installed (the result is false)", win.Contains("return w.ShowDialog() == true;"));
        T.True("e7c the Legal line stands in the age card under the two buttons", win.Contains("Loc.T(\"before.age.legal\")"));
        T.Is("e7d 'Open' leads to Nexus' content blocking settings", BeforeInstall.NexusAdultUrl, "https://www.nexusmods.com/settings/content-blocking");
    }
}
