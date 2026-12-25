// Funky Launcher - Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Windows;
using System.Windows.Controls;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Views;

/// <summary>"Support" and "Report a flaw" inside the windows that hold the launcher while they are
/// open (manual download, the mods window). They open next to that window and close nothing: the queue goes on.</summary>
public static class HelpButtons
{
    /// <summary>The two buttons, the same texts and actions as in the main window; none in the Nexus version.
    /// <paramref name="report"/> (the manual download window): "Support" alone, it makes the error report itself.</summary>
    public static StackPanel Make(Window owner, double height = 39, bool report = false)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
        if (AppConfig.NexusEdition) { p.Visibility = Visibility.Collapsed; return p; }
        Button B(string text, RoutedEventHandler click)
        {
            var b = new Button { Content = text, Style = (Style)Application.Current.FindResource("SecondaryButton"), Height = height, Padding = new Thickness(18, 0, 18, 0), FontSize = 13.5, Margin = new Thickness(0, 0, 9, 0) };
            b.Click += click;
            p.Children.Add(b);
            return b;
        }
        if (report)
        {
            Button? sb = null;
            sb = B(Loc.T("start.support"), async (_, _) =>
            {
                if (Context() is not { } c) return;
                var text = sb!.Content;
                sb.IsEnabled = false; sb.Content = Loc.T("start.report.working");
                try { await WithReportAsync(owner, c.Item1, c.Item2); }
                finally { sb.Content = text; sb.IsEnabled = true; }
            });
            return p;
        }
        B(Loc.T("start.support"), (_, _) => { if (Context() is { } c) SupportChatWindow.Open(owner, c.Item1, c.Item2); });
        B(Loc.T("flaw.button"), (_, _) => { if (Context() is { } c) FlawWindow.Open(owner, c.Item1, c.Item2); });
        return p;
    }

    /// <summary>--shots: the report goes to this folder, not to the Desktop.</summary>
    internal static string? ReportFolder;

    /// <summary>The error report is made without closing the manual download window: the report is made and the chat opens with it attached; it goes only with "Send", before that it can be
    /// looked through or taken off. The download queue goes on. No report made: the chat opens all the same.</summary>
    private static async Task WithReportAsync(Window owner, Settings s, Modlist m)
    {
        // the report waits in the open chat already: a second press brings the chat forward, no second file
        if (SupportChatWindow.HasReport) { SupportChatWindow.Open(owner, s, m); return; }
        // the last file may arrive meanwhile and close the download window: then over the main window
        Window? Over() => owner.IsVisible ? owner : Application.Current?.MainWindow;
        try
        {
            var file = await ReportService.CreateAsync(s, m, default, ReportFolder, context: Services.Build.Ui.T("окно ручной загрузки, кнопка «Поддержка»", "the manual download window, the “Support” button"));
            SupportChatWindow.Open(Over(), s, m, Loc.F("report.send.text", System.IO.Path.GetFileName(file)), file);
        }
        catch (Exception ex)
        {
            AppLog.Write("report from the manual window: " + ex.Message);
            SupportChatWindow.Open(Over(), s, m, Loc.T("support.write.text"));
        }
    }

    /// <summary>The settings and the modlist in use, from the main window.</summary>
    private static (Settings, Modlist)? Context() =>
        Application.Current?.MainWindow is MainWindow w ? (w.Settings, w.Selected) : null;
}
