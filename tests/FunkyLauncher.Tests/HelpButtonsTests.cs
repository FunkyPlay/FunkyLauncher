// Funky Launcher - Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
// "Support" and "Report a flaw" inside the windows that hold the launcher while they are open.
using System.Text.RegularExpressions;
using FunkyLauncher.Core;

namespace FunkyLauncher.Tests;

internal static class HelpButtonsTests
{
    private static string Src(params string[] p) => File.ReadAllText(Path.Combine(new[] { BuildChoiceTests.RepoRoot(), "src", "FunkyLauncher" }.Concat(p).ToArray()));

    public static void Run(string data)
    {
        var help = Src("Views", "HelpButtons.cs");
        var manual = Src("Views", "ManualDownloadWindow.xaml.cs") + Src("Views", "ManualDownloadWindow.xaml");
        var addon = Src("Views", "AddonWindow.cs");
        var setup = Src("Views", "SetupView.xaml.cs");
        T.True("hb1 the manual download window has \"Support\" alone", manual.Contains("HelpHost.Content = HelpButtons.Make(this, report: true)") && manual.Contains("x:Name=\"HelpHost\""));
        var one = help[help.IndexOf("        if (report)")..]; one = one[..one.IndexOf("return p;")];
        T.True("hb1a ...no flaw button and no separate report button there", Regex.Matches(one, @"\bB\(").Count == 1 && one.Contains("B(Loc.T(\"start.support\")") && !help.Contains("start.support.report"));
        var made = help[help.IndexOf("Task WithReportAsync")..];
        T.True("hb1b ...it makes the report and opens the chat with it attached", made.Contains("ReportService.CreateAsync(") && Regex.IsMatch(made, @"SupportChatWindow\.Open\(Over\(\), s, m, [^\n]*, file\);") && one.Contains("WithReportAsync(owner"));
        T.True("hb1c ...nothing is sent by the press itself", !Regex.IsMatch(help, @"SendAsync|SupportChat\.Send"));
        T.True("hb1d ...a report that waits in the chat is not made twice; no report made: the chat opens all the same", made.IndexOf("SupportChatWindow.HasReport") is > 0 and var h && h < made.IndexOf("CreateAsync(") && made[made.IndexOf("catch")..].Contains("SupportChatWindow.Open("));
        T.True("hb2 the mods window has them too, outside the part each step clears", addon.Contains("HelpButtons.Make(this") && addon.Contains("Children = { help,"));
        foreach (var w in new[] { "ModsWindow.cs", "GtaModsWindow.cs" })
        {
            var src = Src("Views", w);
            T.True($"hb10 {w} (\"Build it yourself\"): the two buttons at the bottom left, next to its own buttons", src.Contains("HelpButtons.Make(this)") && src.Contains("Children = { help, buttons }") && src.Contains("DockPanel.SetDock(help, Dock.Left)"));
        }
        // the manual download window gets them in its constructor: every way a player opens it (setup, mods window, GTA) has them
        var ctor = manual[manual.IndexOf("public ManualDownloadWindow(List<ManualItem> items")..];
        T.True("hb11 the manual window puts them in its constructor, not only in the shots", ctor[..ctor.IndexOf("\n    }")].Contains("HelpHost.Content = HelpButtons.Make(this, report: true)"));
        T.True("hb3 the same texts as in the main window (start.support, flaw.button), no new line",
            help.Contains("Loc.T(\"start.support\")") && help.Contains("Loc.T(\"flaw.button\")") && Src("Views", "LibraryView.xaml.cs").Contains("Loc.T(\"flaw.button\")"));
        T.True("hb4 the same actions: the support chat and the flaw window, opened next to this window", help.Contains("SupportChatWindow.Open(owner,") && help.Contains("FlawWindow.Open(owner,"));
        T.True("hb5 pressing them closes nothing and stops no queue (no Close, no ShowDialog, no cancel)", !Regex.IsMatch(help, @"\.Close\(|ShowDialog|Cancel|DialogResult"));
        T.True("hb6 the Nexus version: no buttons (it has no support chat or flaw report)", help.Contains("if (AppConfig.NexusEdition) { p.Visibility = Visibility.Collapsed; return p; }"));
        // 0.2.1: the "Help the project" quest of the About page: the site's page per language, nothing but a browser, not in the Nexus version
        var about = Src("Views", "AboutView.cs");
        var wasLang = Loc.Lang;
        T.Is("hb20 the support button: the site's page", FunkyLauncher.Views.AboutView.SupportUrl, "https://funkylauncher.com/podderzhat-proekt/");
        Loc.Set("ru"); T.True("hb21 the support quest is shown in Russian", FunkyLauncher.Views.AboutView.SupportOn);
        Loc.Set("en"); T.True("hb21b ...and not in English", !FunkyLauncher.Views.AboutView.SupportOn);
        Loc.Set(wasLang);
        T.True("hb22 the button only opens the browser (no request, no statistics event)", about.Contains("go.Click += (_, _) => PlayService.OpenUrl(SupportUrl);"));
        T.True("hb23 no support quest in the Nexus version", about.Contains("public static bool SupportOn => !AppConfig.NexusEdition && Loc.Lang != \"en\";") && about.Contains("if (SupportOn)"));
        T.True("hb24 no payment service address inside the launcher", !Regex.IsMatch(about, "(?i)boosty|tribute|support-the-project"));
        var was = Loc.Lang;
        Loc.Set("en");
        var en = Loc.T("start.support") + " " + Loc.T("flaw.button");
        Loc.Set("ru");
        var ru = Loc.T("start.support") + " " + Loc.T("flaw.button");
        Loc.Set(was);
        T.Is("hb7 English: no Russian letters", en, "Support Report a flaw");
        T.Is("hb7a Russian", ru, "Поддержка Сообщить о недочёте");
        // every window that holds the launcher during an install is one of these two, or a small choice that closes at once
        var modal = Regex.Matches(setup, @"(new (\w+)\([^\n]*\)[^\n]*\.ShowDialog\(\))|((\w+)\.ShowDialog\()").Count;
        var holders = Regex.Matches(setup, @"new (ManualDownloadWindow|AddonWindow)\(").Count;
        T.True($"hb8 the windows of an install that hold the launcher are the manual download and mods windows ({holders} places)", holders >= 7 && modal > 0);
        // during an ordinary install (none of these windows) nothing disables the main window, its side Support button or the flaw button
        var main = Src("MainWindow.xaml.cs");
        T.True("hb9 an ordinary install leaves the main window's Support and flaw buttons usable",
            !Regex.IsMatch(main + setup + Src("Views", "LibraryView.xaml.cs"), @"(SupportSideButton|FlawButton|ReportButton)\.IsEnabled\s*=\s*false|(?<![\w.])IsEnabled\s*=\s*false;|_main\.IsEnabled\s*=\s*false"));
    }
}
