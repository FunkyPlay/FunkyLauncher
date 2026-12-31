// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

public enum ProblemReason { MissingFiles, ModsNotLoaded, ForeignMods, CrashReport, Unknown }

/// <summary>What the "game did not start" window says and its one main button.</summary>
public sealed record ProblemDiagnosis(ProblemReason Reason, string Text, Views.ProblemChoice Main);

/// <summary>
/// the window names only a cause the launcher really found, with one main button:
/// modlist files missing → "Restore the files"; a crash report → send it to support; nothing found → it says so and offers the
/// report. A guess is worded with "maybe".
/// </summary>
public static class LaunchProblem
{
    /// <summary>A crash this soon after the start is a loading one: mods in the game folder come into question.</summary>
    internal static readonly TimeSpan QuickEnd = TimeSpan.FromMinutes(3);

    public static ProblemDiagnosis Diagnose(LaunchReport report, IReadOnlyList<string> missing, IReadOnlyList<string>? foreign = null)
    {
        if (missing.Count > 0)
            return new(ProblemReason.MissingFiles, Loc.F("problem.why.files", missing.Count, string.Join(", ", missing.Take(3)) + (missing.Count > 3 ? "…" : "")),
                Views.ProblemChoice.Repair);
        // the game ran, but the mod loader did nothing in this run
        if (report.ModsLoaded == false) return new(ProblemReason.ModsNotLoaded, Loc.T("problem.why.notloaded"), Views.ProblemChoice.Report);
        // a quick end with mods of the player's own in the game folder: their names, with "maybe"
        if (foreign is { Count: > 0 } && report.RunTime < QuickEnd)
            return new(ProblemReason.ForeignMods, Loc.F("problem.why.foreign", string.Join(", ", foreign.Take(3)) + (foreign.Count > 3 ? "…" : "")), Views.ProblemChoice.Report);
        if (report.CrashFile != null) return new(ProblemReason.CrashReport, Loc.T("problem.why.crash"), Views.ProblemChoice.Report);
        return new(ProblemReason.Unknown, Loc.T("problem.why.none"), Views.ProblemChoice.Report);
    }

    /// <summary>"Send a report to support": the report is made, shown in its folder and the support chat opens with it.</summary>
    public static async Task<string> SendReportAsync(Settings s, Modlist m, string? context = null)
    {
        try
        {
            var file = await ReportService.CreateAsync(s, m, CancellationToken.None, context: context);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"/select,\"{file}\"") { UseShellExecute = true });
            PlayService.OpenSupportChat(Loc.F("report.send.text", Path.GetFileName(file)), s, m, file);
            return Loc.F(AppConfig.NexusEdition ? "start.report.done.nexus" : "start.report.done", Path.GetFileName(file));
        }
        catch (Exception ex) { return Loc.F("start.report.error", FunkyLauncher.Core.PlayerError.Reason(ex)); }
    }

    /// <summary>The modlist's files that are not on disk (a modlist installed from Nexus lists); empty for the others or on error.</summary>
    public static List<string> Missing(Settings s, Modlist m)
    {
        if (!Mo2Profile.IsNexusList(m)) return new();
        try { return NexusInstallService.Verify(s, m).Missing; }
        catch (Exception ex) { AppLog.Write("game did not start: the file check failed: " + ex.Message); return new(); }
    }
}
