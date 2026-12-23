// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO.Compression;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Views;

/// <summary>
/// before a report leaves, the player sees one line of what goes with it and can open the summary.
/// Nothing is sent from here: only the "Send" of the chat or of "Report a flaw" sends.
/// </summary>
public static class ReportPreview
{
    /// <summary>The attached file is a launcher's error report (it carries summary.txt).</summary>
    public static bool IsReport(string file) =>
        Path.GetFileName(file).StartsWith("FunkyLauncher-report-", StringComparison.OrdinalIgnoreCase)
        && file.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);

    /// <summary>The summary inside a report; null if it has none (an older report).</summary>
    public static string? SummaryOf(string zip)
    {
        try
        {
            using var z = ZipFile.OpenRead(zip);
            if (z.GetEntry("summary.txt") is not { } e) return null;
            using var r = new StreamReader(e.Open());
            return r.ReadToEnd();
        }
        catch { return null; }
    }

    /// <summary>The line before sending: what goes, and "View".</summary>
    /// <param name="archive">the zip already made; null = no
    /// "Open the archive" ("Report a flaw" sends only the summary).</param>
    public static TextBlock Notice(Func<string?> summary, Window owner, Func<string?>? archive = null)
    {
        var t = new TextBlock { FontSize = 12, FontWeight = FontWeights.Light, LineHeight = 17, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
        t.SetResourceReference(TextBlock.ForegroundProperty, "Secondary");
        t.Inlines.Add(new System.Windows.Documents.Run(Loc.T("report.notice") + " "));
        var view = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(Loc.T("report.view"))) { TextDecorations = null };
        view.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Link");
        view.Click += (_, _) => Show(owner, summary() ?? Loc.T("report.view.none"));
        t.Inlines.Add(view);
        if (archive != null)
        {
            t.Inlines.Add(new System.Windows.Documents.Run(" · "));
            var open = new System.Windows.Documents.Hyperlink(new System.Windows.Documents.Run(Loc.T("report.open"))) { TextDecorations = null };
            open.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Link");
            open.Click += (_, _) => OpenArchive(archive());
            t.Inlines.Add(open);
        }
        return t;
    }

    /// <summary>The zip opened in Explorer, as it is: nothing is sent, nothing changes.</summary>
    public static void OpenArchive(string? zip)
    {
        if (zip == null || !File.Exists(zip)) return;
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{zip}\"") { UseShellExecute = true }); }
        catch (Exception ex) { AppLog.Write("report: open the archive failed: " + ex.Message); }
    }

    public static void Show(Window owner, string text) => Make(owner, text).ShowDialog();

    /// <summary>The window, not shown.</summary>
    internal static Window Make(Window? owner, string text)
    {
        var w = new Window
        {
            Title = Loc.T("report.view.title"), Width = 680, Height = 640, MinWidth = 420, MinHeight = 300, Owner = owner,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false,
        };
        w.SetResourceReference(Window.BackgroundProperty, "WindowBackdrop");
        var box = new TextBox
        {
            Text = text, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            FontFamily = new FontFamily("Consolas, Segoe UI"), FontSize = 12.5, Padding = new Thickness(14), Margin = new Thickness(14),
            BorderThickness = new Thickness(0), Background = Brushes.Transparent,
            // the app's TextBox style is a one-line field (Height 32, centred): the summary had no room
            Height = double.NaN, VerticalContentAlignment = VerticalAlignment.Top, VerticalAlignment = VerticalAlignment.Stretch,
        };
        box.SetResourceReference(Control.ForegroundProperty, "Text");
        w.Content = box;
        return w;
    }
}
