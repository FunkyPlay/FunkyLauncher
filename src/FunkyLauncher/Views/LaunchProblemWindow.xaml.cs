// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Windows;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Views;

public enum ProblemChoice { None, Repair, Rollback, Report }

/// <summary>"The game did not start / crashed" — offers repair, rollback to the previous version, or a report.</summary>
public partial class LaunchProblemWindow : Window
{
    public ProblemChoice Choice { get; private set; } = ProblemChoice.None;

    private readonly ProblemDiagnosis _why;

    /// <param name="why">the cause the launcher found and the one main button; null = from the report alone.</param>
    /// <param name="gta">GTA V starts without Mod Organizer and is watched 5 minutes: its own line.</param>
    /// <param name="runtimes">GTA 5, the Microsoft parts really missing (Runtimes.MissingForShvdn): a line and a
    /// button each, under the cause line, which stays.</param>
    public LaunchProblemWindow(LaunchReport report, PreviousInstall? previous, ProblemDiagnosis? why = null, bool gta = false, IReadOnlyList<string>? runtimes = null)
    {
        InitializeComponent();
        _why = why ?? LaunchProblem.Diagnose(report, Array.Empty<string>());
        (TitleText.Text, BodyText.Text) = report.Result switch
        {
            LaunchResult.NotStarted => (Loc.T("problem.notstarted.title"), Loc.T(gta ? "problem.notstarted.text.gta" : "problem.notstarted.text")),
            LaunchResult.ClosedEarly => (Loc.T("problem.early.title"), Loc.F("problem.early.text", (int)report.RunTime.TotalSeconds)),
            _ => (Loc.T("problem.crash.title"), Loc.F("problem.crash.text", Math.Max(1, (int)report.RunTime.TotalMinutes))),
        };
        // the cause the launcher really found (or that it found none), one main button
        HelpText.Text = _why.Text;
        CrashText.Text = report.CrashFile != null ? Loc.F("problem.crashfile", report.CrashFile) : "";
        RepairButton.Content = _why.Main == ProblemChoice.Repair ? Loc.T("problem.files.button")
            : Loc.T(AppConfig.NexusEdition ? "problem.report" : "problem.send");
        RollbackButton.Content = previous != null ? Loc.F("problem.rollback", previous.Version) : "";
        RollbackButton.Visibility = previous != null ? Visibility.Visible : Visibility.Collapsed;
        ReportButton.Content = Loc.T(AppConfig.NexusEdition ? "problem.report" : "problem.send");
        // the report is the main button already: not twice
        ReportButton.Visibility = _why.Main == ProblemChoice.Report ? Visibility.Collapsed : Visibility.Visible;
        if (_why.Main == ProblemChoice.Report) { SmallButtons.Columns = 1; CloseButton.Margin = new Thickness(0); }
        CloseButton.Content = Loc.T("problem.close");
        var missing = (runtimes ?? []).Where(p => p is "vcx64" or "dotnet48").ToList();
        foreach (var part in missing) AddRuntime(part);
        // a Microsoft part is missing = the cause is found: "the launcher found no cause" would contradict it
        if (HidesNoCause(_why, missing)) HelpText.Visibility = Visibility.Collapsed;
    }

    /// <summary>The "no cause found" paragraph goes when Visual C++ or .NET is missing (that is the cause the window names).</summary>
    internal static bool HidesNoCause(ProblemDiagnosis why, IReadOnlyCollection<string> missing) =>
        why.Reason == ProblemReason.Unknown && missing.Count > 0;

    /// <summary>Microsoft's own pages: the latest Visual C++ x64 and .NET Framework 4.8.</summary>
    public const string VcPage = "https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist";
    public const string NetPage = "https://dotnet.microsoft.com/download/dotnet-framework/net48";
    /// <summary>winget's id of Microsoft's Visual C++ 2015-2022 x64 installer (the Software page installs the same way).</summary>
    public const string VcWinget = "Microsoft.VCRedist.2015+.x64";

    private void AddRuntime(string part)
    {
        var vc = part == "vcx64";
        RuntimePanel.Visibility = Visibility.Visible;
        var text = new System.Windows.Controls.TextBlock { Text = Loc.T(vc ? "gta.rt.vc" : "gta.rt.net"), FontSize = 13, LineHeight = 20, TextWrapping = TextWrapping.Wrap,
            Foreground = (System.Windows.Media.Brush)FindResource("Text"), Margin = new Thickness(0, 10, 0, 0) };
        var button = new System.Windows.Controls.Button { Content = Loc.T(vc ? "gta.rt.vc.button" : "gta.rt.page"), Style = (Style)FindResource("SecondaryButton"),
            Height = 40, Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(18, 0, 18, 0) };
        var page = vc ? VcPage : NetPage;
        var opened = !vc;
        button.Click += async (_, _) =>
        {
            if (opened) { PlayService.OpenUrl(page); return; }
            // like the Software page: winget downloads Microsoft's installer and runs it (Windows asks for admin rights)
            if (!await WingetService.AvailableAsync()) { opened = true; button.Content = Loc.T("gta.rt.page"); PlayService.OpenUrl(page); return; }
            button.IsEnabled = false;
            button.Content = Loc.T("soft.installing");
            string? error;
            try { error = await WingetService.InstallAsync(VcWinget, "winget"); }
            catch (Exception e) { error = e.Message; }
            AppLog.Write("gta: Visual C++ from the problem window: " + (error ?? "installed"));
            button.IsEnabled = true;
            if (error == null) { button.Content = "✓ " + Loc.T("soft.installed"); button.IsEnabled = false; return; }
            opened = true; // it did not go: the page, with the reason in the log
            button.Content = Loc.T("gta.rt.page");
        };
        RuntimePanel.Children.Add(text);
        RuntimePanel.Children.Add(button);
    }

    internal ProblemDiagnosis Why => _why;

    private void Repair_Click(object sender, RoutedEventArgs e) { Choice = _why.Main; Close(); }
    private void Rollback_Click(object sender, RoutedEventArgs e) { Choice = ProblemChoice.Rollback; Close(); }
    private void Report_Click(object sender, RoutedEventArgs e) { Choice = ProblemChoice.Report; Close(); }
    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
