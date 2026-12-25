// Funky Launcher - Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Diagnostics;
using System.Runtime.InteropServices;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>
/// The launcher never closes without a word: an error that ends it, and an older launcher left in the background without a window
/// (then every new start closed at once), are told in a plain Windows message. Nothing of WPF is used: it may be the part that failed.
/// </summary>
public static class StartFail
{
    private static int _told;

    /// <summary>Called first of all, before the resources and the windows are made.</summary>
    public static void Watch() => AppDomain.CurrentDomain.UnhandledException += (_, e) => Tell(e.ExceptionObject as Exception);

    internal static void Tell(Exception? ex)
    {
        if (Interlocked.Exchange(ref _told, 1) != 0) return; // one message, whatever fails after it
        AppLog.Write("launcher closed by an error: " + (ex?.ToString() ?? "unknown"));
        Show(ErrorText(ex, Language()));
    }

    internal static string ErrorText(Exception? ex, string lang)
    {
        var real = ex?.GetBaseException();
        var why = real == null ? "?" : $"{real.GetType().Name}: {real.Message}";
        // the player sends a picture of this window: his Windows name is not needed in it
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (home.Length > 3) why = why.Replace(home, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        if (why.Length > 400) why = why[..400] + "…";
        return Loc.Pick("start.fail", lang).Replace("{0}", why);
    }

    internal enum Other { Free, Window, Hidden }

    /// <summary>Another launcher holds the lock: waits for its window (it was asked to show it) or for the lock to be free.</summary>
    internal static Other WaitForOther(Func<bool> takeLock, Func<bool?> hasWindow, int tries, Action pause)
    {
        for (var i = 0; ; i++)
        {
            if (takeLock()) return Other.Free;
            if (hasWindow() != false) return Other.Window; // null = no other launcher found by name (a renamed file): nothing to claim
            if (i >= tries) return Other.Hidden;
            pause();
        }
    }

    /// <summary>True: the other launcher has closed meanwhile and this one goes on. Otherwise this start ends.</summary>
    public static bool Continue(Mutex single)
    {
        var got = WaitForOther(() =>
        {
            try { return single.WaitOne(0); } catch (AbandonedMutexException) { return true; }
        }, OtherHasWindow, 40, () => Thread.Sleep(500));
        if (got == Other.Free) return true;
        if (got == Other.Hidden)
        {
            AppLog.Write("another launcher is running without a window: told the player");
            Show(Loc.Pick("start.hidden", Language()));
        }
        return false;
    }

    /// <summary>Has any other launcher a window on the screen; null when there is no other launcher.</summary>
    private static bool? OtherHasWindow()
    {
        bool? any = null;
        foreach (var p in Process.GetProcesses())
            using (p)
                try
                {
                    if (p.Id == Environment.ProcessId || !p.ProcessName.StartsWith("FunkyLauncher", StringComparison.OrdinalIgnoreCase)) continue;
                    if (p.MainWindowHandle != 0) return true;
                    any = false;
                }
                catch { } // it has just closed
        return any;
    }

    /// <summary>The player's language; the settings may be what is broken, then the language of Windows.</summary>
    private static string Language()
    {
        try { if (Settings.Load().Language is { Length: > 0 } l) return l; } catch { }
        return Loc.DefaultLang();
    }

    internal static void Show(string text, nint owner = 0)
    {
        if (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_SANDBOX") == "1" && owner == 0) return; // our test runs wait for nobody
        MessageBoxW(owner, text, "Funky Launcher", 0x10 | 0x10000); // error icon, brought to the front
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(nint owner, string text, string title, uint type);
}
