// Funky Launcher - Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
// "Support" and "Report a flaw" inside the windows that hold the launcher while they are open.
using System.Text.RegularExpressions;
using FunkyLauncher.Core;
using FunkyLauncher.Views;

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
        T.True("hb3 one button, the text of the main window; the flaw button stays on the modlist page (28.12)",
            help.Contains("Loc.T(\"start.support\")") && !help.Contains("flaw.button") && Src("Views", "LibraryView.xaml.cs").Contains("Loc.T(\"flaw.button\")"));
        T.True("hb4 the same action: the support chat, opened next to this window", help.Contains("SupportChatWindow.Open(owner,") && !help.Contains("FlawWindow"));
        const string Both = "## RU\n\n**Intro RU**\n\n### Что нового\n- один\n- два\n\n### Сборки\nтри\n\n---\n## EN\n\n**Intro EN**\n\n### What's new\n- one\n\n### Modlists\nx";
        T.Is("hb30 the update window, Russian: only the Russian section", UpdateWindow.NotesFor(Both, "ru"), "- один\n- два");
        T.Is("hb30b English: only the English one", UpdateWindow.NotesFor(Both, "en"), "- one");
        T.Is("hb30c the old form without marks", UpdateWindow.NotesFor("Что нового в 0.1.9\nа\nWhat's new in 0.1.9\nb", "ru") + "|" + UpdateWindow.NotesFor("Что нового в 0.1.9\nа\nWhat's new in 0.1.9\nb", "en"), "а|b");
        T.Is("hb30d notes without such a heading are shown whole", UpdateWindow.NotesFor("Fixes", "ru"), "Fixes");
        T.True("hb31 the support chat takes pictures, reports and .txt/.log, nothing else", new[] { "a.png", "a.JPG", "a.zip", "a.txt", "a.LOG" }.All(SupportChatWindow.Accepted) && !new[] { "a.exe", "a.7z", "a.dmp", "a" }.Any(SupportChatWindow.Accepted));
        T.True("hb5 pressing them closes nothing and stops no queue (no Close, no ShowDialog, no cancel)", !Regex.IsMatch(help, @"\.Close\(|ShowDialog|Cancel|DialogResult"));
        T.True("hb6 the Nexus version: no buttons (it has no support chat or flaw report)", help.Contains("if (AppConfig.NexusEdition) { p.Visibility = Visibility.Collapsed; return p; }"));
        // 0.2.1: the "Help the project" quest of the About page: the site's page per language, nothing but a browser, not in the Nexus version
        var about = Src("Views", "AboutView.cs");
        var wasLang = Loc.Lang;
        T.Is("hb20 the codes, Russian: CloudTips, Boosty, Ko-fi and PayPal", string.Join("|", FunkyLauncher.Views.SupportCodes.For("ru").Select(c => c.Url)), "https://pay.cloudtips.ru/p/0d4946ba|https://boosty.to/by.funky/donate|https://ko-fi.com/funkyplay|https://paypal.me/FunkyPlay");
        T.Is("hb20b English: Ko-fi and PayPal", string.Join("|", FunkyLauncher.Views.SupportCodes.For("en").Select(c => c.Url)), "https://ko-fi.com/funkyplay|https://paypal.me/FunkyPlay");
        Loc.Set("ru"); T.True("hb21 the support quest is shown in Russian", FunkyLauncher.Views.AboutView.SupportOn);
        Loc.Set("en"); T.True("hb21b ...and in English", FunkyLauncher.Views.AboutView.SupportOn);
        Loc.Set(wasLang);
        var codes = Src("Views", "SupportCodes.cs");
        T.True("hb22 a button only opens the browser (no request, no statistics event)", codes.Contains("go.Click += (_, _) => PlayService.OpenUrl(url);") && !Regex.IsMatch(codes, "HttpClient|Stats\\."));
        // the services take money, no word of paying next to them; the policy names every service of the page
        T.True("hb25 Russian: \"Деньги принимает сервис\", no \"оплат\"", codes.Contains("Деньги принимает сервис, действуют его условия.") && !Regex.IsMatch(codes, "(?i)оплат"));
        var policy = File.ReadAllText(Path.Combine(BuildChoiceTests.RepoRoot(), "PRIVACY.md"));
        T.True("hb25a PRIVACY.md names CloudTips, Boosty, Ko-fi and PayPal in both languages", policy.Contains("**The CloudTips, Boosty, Ko-fi and PayPal buttons") && policy.Contains("**Кнопки CloudTips, Boosty, Ko-fi и PayPal"));
        // the measurements question is short, "Details" is there before any button and holds the whole list
        var consent = Src("Views", "StatsConsentWindow.cs");
        T.True("hb26 the details are folded at first and stand above the buttons", consent.Contains("Visibility = Visibility.Collapsed }") && consent.IndexOf("Details(Loc.T(\"measure.ask.text\"))") is > 0 and var fold && fold < consent.IndexOf("buttons.Children.Add(B("));
        T.True("hb26a the first question: the tick is empty, its details and the policy's link stand beside it, not in it", consent.Contains("_measure = new CheckBox { Margin") && !consent.Contains("IsChecked = true") && consent.Contains("_measure.Content = new TextBlock") && consent.Contains("root.Children.Add(Details(Loc.T(\"measure.ask.text\"), link2));"));
        foreach (var l in new[] { "ru", "en" })
        {
            Loc.Set(l);
            // the whole list names what Measurements.Body sends
            T.True("hb26c " + l + ": the whole list is whole", (l == "ru" ? new[] { "ноутбук", "класс экрана", "её версию", "длилась игра", "Как шло?", "номером установки" } : new[] { "laptop", "screen class", "its version", "how long you played", "How did it run?", "installation number" }).All(Loc.T("measure.ask.text").Contains));
            T.True("hb26b " + l + ": the tick's text says one summary is sent and is short", Regex.IsMatch(Loc.T("measure.tick"), "уходит один итог|one summary is sent") && Loc.T("measure.tick").Length < 220);
            T.True("hb26 " + l + ": shorter than the whole list, says that a summary is sent, never \"anonymous\"", Loc.T("measure.ask.short") is { Length: > 100 } brief && brief.Length < Loc.T("measure.ask.text").Length && Regex.IsMatch(brief, "отправляет мне один итог|sends me one summary") && !Regex.IsMatch(brief + Loc.T("measure.ask.text"), "(?i)аноним|anonym"));
        }
        Loc.Set(wasLang);
        T.True("hb23 no support quest in the Nexus version", about.Contains("public static bool SupportOn => !AppConfig.NexusEdition;") && about.Contains("if (SupportOn)"));
        T.True("hb24 no Telegram payment service and no game or modlist named next to the codes", !Regex.IsMatch(codes, "(?i)tribute|cyberpunk|fallout|starfield|gta| nights"));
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
