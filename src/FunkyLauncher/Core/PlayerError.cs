// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
namespace FunkyLauncher.Core;

/// <summary>
/// an error whose text is ours, in the player's language, and is shown as it is.
/// Every other exception is technical (English .NET text, "no Data/x.esm"): the player gets <see cref="Reason"/> or
/// <see cref="Say"/>, the raw text goes into the launcher journal and so into the error report.
/// </summary>
public sealed class PlayerError(string message, Exception? inner = null) : InvalidOperationException(message, inner)
{
    /// <summary>The short cause for a "({0})" in a line: a held file, no space, no right to write, else "see the error report".</summary>
    public static string Reason(Exception ex)
    {
        for (var e = ex; e != null; e = e.InnerException)
            if (e is PlayerError or Services.GameCheckException) return e.Message;
        Services.AppLog.Write("error: " + Services.NetErrors.Mask(Services.NetErrors.Describe(ex)).Replace(Environment.NewLine, " | "));
        for (var e = ex; e != null; e = e.InnerException)
        {
            var code = e.HResult & 0xFFFF;
            if (e is IOException && code is 32 or 33) return Loc.T("err.reason.held");  // sharing or lock violation
            if (e is IOException && code is 39 or 112) return Loc.T("err.reason.disk"); // disk full
            if (e is UnauthorizedAccessException) return Loc.T("err.reason.denied");
        }
        return Loc.T("err.reason.report");
    }

    /// <summary>A whole line of its own: our text as it is, a network failure with its known words, anything else "Didn't work (why)".</summary>
    public static string Say(Exception ex)
    {
        for (var e = ex; e != null; e = e.InnerException)
            if (e is PlayerError or Services.GameCheckException) return e.Message;
        var raw = Services.NetErrors.Describe(ex);
        return Services.NetErrors.IsSsl(raw) || Services.NetErrors.IsNoAnswer(raw) ? Services.NetErrors.Friendly("", raw, "action") : Loc.F("err.action", Reason(ex));
    }

    /// <summary>One mod of an install: a file its archive does not have (our list's mistake), or "could not unpack (why)".</summary>
    public static string Mod(string name, Exception ex)
    {
        if (ex is NotInArchive n)
        {
            Services.AppLog.Write($"error: {name}: not in the archive: {n.File}");
            return Loc.F("gta.err.missing", name, Path.GetFileName(n.File.TrimEnd('/', '\\')));
        }
        return Loc.F("addon.err.unpack", name, Reason(ex));
    }
}

/// <summary>A file or folder our list expects and the mod's archive does not have.</summary>
public sealed class NotInArchive(string file) : InvalidOperationException("not in the archive: " + file)
{
    public string File { get; } = file;
}
