using Microsoft.Win32;

namespace FunkyLauncher.Core;

/// <summary>the two Microsoft parts ScriptHookVDotNet Enhanced 1.1.0.6 (Chiheb-Bacha, the one in our modlist)
/// needs. Its README says nothing about them; its files do: the .asi and both dlls are built for .NETFramework v4.8 (mscoree),
/// the .asi loads vcruntime140.dll (Visual C++ 2015 or newer, x64). Read only, nothing is installed.</summary>
public static class Runtimes
{
    /// <summary>.NET Framework 4.8: the "Release" number Microsoft gives for it (NDP\v4\Full).</summary>
    public const int Net48Release = 528040;

    public static int? NetRelease()
    {
        try
        {
            using var k = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey(@"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full");
            return k?.GetValue("Release") is int r ? r : null;
        }
        catch { return null; }
    }

    /// <summary>Visual C++ v14 x64: the newest of the installer's registry entry (both views; they can differ) and the
    /// x64 file the .asi loads (vcruntime140.dll in System32). Null when none is there.</summary>
    public static Version? VcX64()
    {
        Version? best = null;
        void Take(Version? v) { if (v != null && v.Major == 14 && (best == null || v > best)) best = v; }
        foreach (var path in new[] { @"SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64", @"SOFTWARE\WOW6432Node\Microsoft\VisualStudio\14.0\VC\Runtimes\x64" })
            try
            {
                using var k = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey(path);
                if (k?.GetValue("Installed") is int i && i == 1 && k.GetValue("Version") is string s) Take(ParseVc(s));
            }
            catch { }
        try
        {
            if (Environment.Is64BitOperatingSystem && Environment.Is64BitProcess)
            {
                foreach (var n in new[] { "vcruntime140.dll", "vcruntime140_1.dll" })
                {
                    var f = Path.Combine(Environment.SystemDirectory, n);
                    if (File.Exists(f) && System.Diagnostics.FileVersionInfo.GetVersionInfo(f).FileVersion is { } fv) Take(ParseVc(fv));
                }
            }
        }
        catch { }
        return best;
    }

    public static Version? ParseVc(string s) => Version.TryParse(s.Trim().TrimStart('v', 'V'), out var v) ? v : null;

    public static string NetName(int release) => release switch
    {
        >= 533320 => "4.8.1",
        >= Net48Release => "4.8",
        >= 461808 => "4.7.2",
        >= 394802 => "4.6.2",
        _ => Loc.Lang == "en" ? "4.x older than 4.6.2" : "4.x старше 4.6.2",
    };

    /// <summary>The report line, in the launcher's language: both parts, and "no" or "old" when one is missing.</summary>
    public static string Line(int? net, Version? vc)
    {
        var en = Loc.Lang == "en";
        var no = en ? "no" : "нет";
        return ".NET Framework: " + (net is { } r ? NetName(r) + (r < Net48Release ? (en ? " (4.8 needed, old)" : " (нужна 4.8, старая)") : "") : no)
            + "; Visual C++ x64: " + (vc is { } v ? $"{v.Major}.{v.Minor}" : no);
    }

    /// <summary>What is missing for ScriptHookVDotNet (empty: both are there).</summary>
    public static IReadOnlyList<string> MissingForShvdn(int? net, Version? vc)
    {
        var l = new List<string>();
        if (net is not { } r || r < Net48Release) l.Add("dotnet48");
        if (vc == null) l.Add("vcx64");
        return l;
    }
}
