// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Diagnostics;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>
/// Mod Organizer's program files, whole or not. The unpacking was
/// broken off after ModOrganizer.exe and before uibase.dll and usvfs_x64.dll; the launcher looked at the exe only, so PLAY did
/// nothing, "Verify files" said all good and a reinstall skipped it. Now the files it cannot run without are looked at in all
/// three places, and what is missing is put back from the official archive. Nothing of the player's is deleted.
/// </summary>
public static class Mo2Files
{
    public const string Exe = "ModOrganizer.exe";

    /// <summary>Set in the exception's Data when the archive did not come: the downloader's own words name a button ("Continue")
    /// the library page does not have.</summary>
    public const string NoDownload = "mo2.download";

    /// <summary>What every Mod Organizer 2 has beside its exe; without them Windows does not start it.</summary>
    private static readonly string[] Any = { "uibase.dll", "usvfs_x64.dll" };

    /// <summary>What 2.5.2 (the version of our modlists) loads at its start and to run a game. Not here: files other working installs
    /// of the same version do without (dxcompiler.dll, dxil.dll, a plugin of another game) and what a player may take out himself.</summary>
    private static readonly string[] Own =
    {
        "usvfs_x86.dll", "usvfs_proxy_x64.exe", "usvfs_proxy_x86.exe",
        @"dlls\7z.dll", @"dlls\archive.dll", @"dlls\libbsarch.dll", @"dlls\liblz4.dll",
        @"dlls\Qt6Core.dll", @"dlls\Qt6Gui.dll", @"dlls\Qt6Network.dll", @"dlls\Qt6Widgets.dll",
        @"dlls\Qt6WebChannel.dll", @"dlls\Qt6WebSockets.dll", @"dlls\Qt6WebEngineCore.dll", @"dlls\Qt6WebEngineWidgets.dll",
        @"platforms\qwindows.dll",
    };

    /// <summary>The program files that are not there or are cut short (relative paths). Empty: Mod Organizer is whole.
    /// No exe at all: just the exe, it is "not installed".</summary>
    public static List<string> Missing(string dir)
    {
        var exe = Path.Combine(dir, Exe);
        if (!File.Exists(exe)) return new() { Exe };
        var want = new[] { Exe }.Concat(Any).Concat(IsOwnVersion(exe) ? Own : Array.Empty<string>());
        var bad = want.Where(f => !Whole(Path.Combine(dir, f))).ToList();
        // the folder of its plugins (the game support among them) is moved in one go: there or not
        try
        {
            if (IsOwnVersion(exe) && !(Directory.Exists(Path.Combine(dir, "plugins")) && Directory.EnumerateFiles(Path.Combine(dir, "plugins"), "*.dll").Any()))
                bad.Add("plugins");
        }
        catch (Exception ex) { AppLog.Write("Mod Organizer 2, plugins not looked at: " + ex.Message); }
        return bad;
    }

    private static bool Whole(string file) => File.Exists(file) && NexusInstallService.LooksLikePe(file);

    /// <summary>The exe is of the version in the catalog (the player may have put in another one: it has other files).</summary>
    internal static bool IsOwnVersion(string exe)
    {
        try
        {
            var v = FileVersionInfo.GetVersionInfo(exe);
            var have = new Version(v.FileMajorPart, v.FileMinorPart, v.FileBuildPart);
            return Version.TryParse(Catalog.Mo2?.Version ?? "2.5.2", out var own) && have == new Version(own.Major, own.Minor, Math.Max(own.Build, 0));
        }
        catch { return false; }
    }

    /// <summary>The names in a sentence: "a.dll", "a.dll, b.dll", "a.dll, b.dll, c.dll и ещё 2".</summary>
    internal static string Names(IReadOnlyList<string> missing) =>
        string.Join(", ", missing.Take(3).Select(Path.GetFileName)) + (missing.Count > 3 ? " " + Loc.F("play.masters.more", missing.Count - 3) : "");

    /// <summary>One line for the lists of missing files: "Mod Organizer 2 (uibase.dll, usvfs_x64.dll)".</summary>
    public static string Say(IReadOnlyList<string> missing) =>
        $"Mod Organizer 2 ({string.Join(", ", missing.Take(3).Select(Path.GetFileName))}{(missing.Count > 3 ? ", …" : "")})";

    /// <summary>
    /// Official release (catalog "mo2": url + sha256): laid down when it is not there, completed when files are missing.
    /// True = something was put in. Throws a <see cref="PlayerError"/> when it is still not whole afterwards.
    /// </summary>
    public static async Task<bool> EnsureAsync(string installDir, string downloads, Action<string> say, CancellationToken token)
    {
        var gone = await Task.Run(() => Missing(installDir), token);
        if (gone.Count == 0) return false;
        var fresh = !File.Exists(Path.Combine(installDir, Exe));
        if (!fresh) AppLog.Write($"Mod Organizer 2 is not whole in {installDir}: {string.Join(", ", gone)}; put in again");
        var src = Catalog.Mo2 ?? throw new InvalidOperationException("Mod Organizer 2: no download source in the catalog");
        SafeFile.CreateDir(downloads);
        var archive = Path.Combine(downloads, Path.GetFileName(new Uri(src.Url).LocalPath));
        if (!File.Exists(archive) || !await HashOk(archive, src.Sha256, token))
        {
            var dl = new UiProgress<int>(p => say(Loc.F("inst.mo2.download", p)));
            // said before the first byte, else the screen kept "Checking the game…" while the server was silent
            say(Loc.F("inst.mo2.download", 0));
            try { await WabbajackService.DownloadFileAsync(src.Url, archive, dl, token); }
            catch (Exception ex) when (ex is not OperationCanceledException) { ex.Data[NoDownload] = true; throw; }
            if (!await HashOk(archive, src.Sha256, token)) throw new PlayerError(Loc.F("addon.err.hash", "Mod Organizer 2"));
        }
        say(Loc.T("inst.mo2.unpack"));
        var tmp = Path.Combine(installDir, ".mo2-unpack");
        if (Directory.Exists(tmp)) SafeFile.DeleteDir(tmp, true);
        var code = 0;
        try { await Archives.ExtractAsync(archive, tmp, token); }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { code = 1; AppLog.Write("Mod Organizer 2 unpack: " + ex.Message); }
        var root = tmp;
        // some releases have one top folder
        while (!File.Exists(Path.Combine(root, Exe)) && Directory.Exists(root) && Directory.GetDirectories(root) is { Length: 1 } one && Directory.GetFiles(root).Length == 0)
            root = one[0];
        if (code != 0 || !File.Exists(Path.Combine(root, Exe)))
        {
            if (Directory.Exists(tmp)) SafeFile.DeleteDir(tmp, true);
            throw new PlayerError(Loc.F("addon.err.unpack", "Mod Organizer 2", Loc.T("err.reason.report")));
        }
        // files of another version do not go together with ours: then all of them are ours; the same version keeps what is whole
        var all = fresh || !IsOwnVersion(Path.Combine(installDir, Exe));
        await Task.Run(() => Lay(root, installDir, all), token);
        try { SafeFile.DeleteDir(tmp, true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppLog.Write("Mod Organizer 2, the unpack folder stays: " + ex.Message); }
        var still = await Task.Run(() => Missing(installDir), token);
        if (still.Count == 0) { if (!fresh) AppLog.Write("Mod Organizer 2 is whole again"); return true; }
        AppLog.Write($"Mod Organizer 2 is still not whole: {string.Join(", ", still)}");
        throw new PlayerError(Loc.F("mo2.gone", Names(still)));
    }

    /// <summary>Moves the unpacked program in, ModOrganizer.exe last: broken off in the middle, it is not taken for installed.</summary>
    internal static void Lay(string root, string dir, bool all)
    {
        foreach (var e in Directory.EnumerateFileSystemEntries(root).ToList())
        {
            // an antivirus drops its own short-lived copy ("X.DLL.….FL-NEW.tmp") beside a file just written: not ours to move
            if (Path.GetFileName(e).Contains(SafeFile.TmpSuffix, StringComparison.OrdinalIgnoreCase)) continue;
            var dst = Path.Combine(dir, Path.GetFileName(e));
            if (Directory.Exists(e))
            {
                if (!Directory.Exists(dst)) SafeFile.MoveDir(e, dst);
                else Lay(e, dst, all);
            }
            else if (!Path.GetFileName(e).Equals(Exe, StringComparison.OrdinalIgnoreCase)) MoveIn(e, dst, all);
        }
        var exe = Path.Combine(root, Exe);
        if (File.Exists(exe)) MoveIn(exe, Path.Combine(dir, Exe), all);
    }

    internal static void MoveIn(string src, string dst, bool all)
    {
        var program = Path.GetExtension(dst).ToLowerInvariant() is ".dll" or ".exe";
        if (!all && File.Exists(dst) && (!program || NexusInstallService.LooksLikePe(dst))) return;
        // a file just written is held for a moment by an antivirus: tried again like a folder (SafeFile.MoveDir)
        for (var i = 0; ; i++)
            try { SafeFile.Move(src, dst, overwrite: true); return; }
            // taken away meanwhile (an antivirus): the check at the end says whether Mod Organizer can do without it
            catch (FileNotFoundException) when (!File.Exists(src)) { AppLog.Write("Mod Organizer 2, gone right after unpacking: " + Path.GetFileName(src)); return; }
            catch (Exception ex) when (i < SafeFile.MoveTries && ex is (IOException or UnauthorizedAccessException) && File.Exists(src))
            { Thread.Sleep(SafeFile.MoveWaitMs); }
    }

    private static async Task<bool> HashOk(string file, string sha256, CancellationToken token)
    {
        await using var f = File.OpenRead(file);
        return Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(f, token)).Equals(sha256, StringComparison.OrdinalIgnoreCase);
    }
}
