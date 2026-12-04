// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Text;
using System.Text.RegularExpressions;

namespace FunkyLauncher.Services;

/// <summary>
/// 0.1.27 (main chat 04.12, personal data): the error report carries no Windows user name and no computer name.
/// C:\Users\&lt;name&gt; becomes %USERPROFILE% in every file of the report (the launcher's journal, settings, Wabbajack,
/// MO2 and mod logs, crash files); the user name and the computer name met on their own become &lt;user&gt; / &lt;pc&gt;.
/// Binary files (crash dumps) keep their length: the names are overwritten with '*'.
/// </summary>
public static partial class ReportMask
{
    private static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile).TrimEnd('\\');

    /// <summary>Names to hide on their own: user name, the profile folder name, computer name (3+ letters).</summary>
    private static readonly (string Name, string Mark)[] Names = new[]
        {
            (Environment.UserName, "<user>"),
            (Path.GetFileName(Home), "<user>"),
            (Environment.MachineName, "<pc>"),
        }
        .Where(x => !string.IsNullOrWhiteSpace(x.Item1) && x.Item1.Length >= 3)
        .GroupBy(x => x.Item1, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
        .OrderByDescending(x => x.Item1.Length).ToArray();

    // any other profile path (another account, a profile moved by OneDrive): X:\Users\<name> up to the next separator
    [GeneratedRegex(@"\b[A-Za-z]:(?:\\\\|\\|/)+Users(?:\\\\|\\|/)+(?!%USERPROFILE%)[^\\/\r\n""'<>|:*?]+?(?=\\|/|""|'|\s|$)",
        RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex OtherProfile();

    public static string Text(string text)
    {
        if (string.IsNullOrEmpty(text)) return text;
        if (Home.Length > 3)
            foreach (var form in new[] { Home, Home.Replace('\\', '/'), Home.Replace("\\", "\\\\") })
                text = text.Replace(form, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        text = OtherProfile().Replace(text, "%USERPROFILE%");
        // the launcher's own name stays readable even when the user name is one of its words
        text = text.Replace("Funky Launcher", "\u0001FL\u0001", StringComparison.Ordinal);
        foreach (var (name, mark) in Names)
            text = Regex.Replace(text, @"(?<![\p{L}\p{N}_])" + Regex.Escape(name) + @"(?![\p{L}\p{N}_])", mark, RegexOptions.IgnoreCase);
        return text.Replace("\u0001FL\u0001", "Funky Launcher", StringComparison.Ordinal);
    }

    /// <summary>A file's bytes for the report: text is masked (UTF-8 or UTF-16 kept), binary gets the names overwritten.</summary>
    public static byte[] Bytes(byte[] data)
    {
        if (data.Length >= 2 && data[0] == 0xFF && data[1] == 0xFE)
            return Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(Text(Encoding.Unicode.GetString(data, 2, data.Length - 2)))).ToArray();
        var probe = Math.Min(data.Length, 8000);
        if (Array.IndexOf(data, (byte)0, 0, probe) < 0)
        {
            var bom = data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF;
            var s = Encoding.UTF8.GetString(data, bom ? 3 : 0, data.Length - (bom ? 3 : 0));
            var body = Encoding.UTF8.GetBytes(Text(s));
            return bom ? Encoding.UTF8.GetPreamble().Concat(body).ToArray() : body;
        }
        var copy = (byte[])data.Clone();
        foreach (var (name, _) in Names)
            foreach (var v in new[] { name, name.ToUpperInvariant(), name.ToLowerInvariant() }.Distinct())
                foreach (var enc in new[] { Encoding.UTF8, Encoding.Unicode })
                    Overwrite(copy, enc.GetBytes(v), enc == Encoding.Unicode ? Encoding.Unicode.GetBytes(new string('*', v.Length)) : Encoding.UTF8.GetBytes(new string('*', Encoding.UTF8.GetByteCount(v))));
        return copy;
    }

    private static void Overwrite(byte[] data, byte[] find, byte[] with)
    {
        if (find.Length == 0 || find.Length != with.Length) return;
        for (var i = 0; i <= data.Length - find.Length; i++)
        {
            var j = 0;
            while (j < find.Length && data[i + j] == find[j]) j++;
            if (j == find.Length) { Buffer.BlockCopy(with, 0, data, i, with.Length); i += find.Length - 1; }
        }
    }
}
