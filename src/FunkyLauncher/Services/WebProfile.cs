// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using FunkyLauncher.Core;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace FunkyLauncher.Services;

/// <summary>
/// The launcher's own browser profile (WebView2), shared by the manual-download window and the
/// built-in browser, so the Nexus login is remembered. Also handles "log out of Nexus".
/// </summary>
public static class WebProfile
{
    private static string Folder => Path.Combine(AppConfig.DataDir, "WebView2");
    private static string LogoutFlag => Path.Combine(AppConfig.DataDir, "nexus-logout.flag");
    private static Task<CoreWebView2Environment>? _env;

    /// <summary>
    /// Microsoft's installer of the WebView2 runtime. (support #456–#458, a "tweaked" Windows): the full
    /// "Evergreen Standalone" installer x64 — it needs no further download, unlike the small bootstrapper (2124703).
    /// </summary>
    public const string RuntimeUrl = "https://go.microsoft.com/fwlink/?linkid=2124701";

    /// <summary>Microsoft's WebView2 page (all installers), shown as text to copy.</summary>
    public const string RuntimePage = "https://developer.microsoft.com/microsoft-edge/webview2/";

    public static async Task InitAsync(WebView2 web)
    {
        try
        {
            _env ??= CoreWebView2Environment.CreateAsync(null, Folder);
            await web.EnsureCoreWebView2Async(await _env);
            // the launcher does not answer Nexus's cookie window for the player (it would act on the page instead of
            // them); the manual download window says to make that choice first ("manual.hint.cookies")
        }
        catch (Exception ex)
        {
            // a failed start must not stick: the next window (or "Try again") creates the browser anew
            _env = null;
            AppLog.Write($"webview2 start failed (admin {LowRights.IsAdminToken()}, runtime {RuntimeVersion() ?? "none"}): {ex.GetType().Name}: {ex.Message}");
            throw;
        }
        if (File.Exists(LogoutFlag))
        {
            // the player logged out of Nexus: forget the browser login too
            await web.CoreWebView2.Profile.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.Cookies);
            try { SafeFile.Delete(LogoutFlag); } catch { }
        }
    }

    /// <summary>The browser process died: the next start makes a new environment.</summary>
    public static void Reset() => _env = null;

    /// <summary>The installed WebView2 runtime version, or null when it is not installed.</summary>
    public static string? RuntimeVersion()
    {
        try { return CoreWebView2Environment.GetAvailableBrowserVersionString(); }
        catch { return null; }
    }

    /// <summary>The exception means "the WebView2 runtime is not installed".</summary>
    public static bool IsNoRuntime(Exception ex) => ex is WebView2RuntimeNotFoundException || RuntimeVersion() == null;

    /// <summary>(support #581): only Wabbajack's saved login, the browser login stays (it already sees Premium);
    /// the player asked for it with "Log in again" in the manual download window.</summary>
    public static void ForgetWabbajackLogin()
    {
        if (File.Exists(WabbajackService.NexusLoginFile)) SafeFile.Delete(WabbajackService.NexusLoginFile);
        AppLog.Write("nexus: Wabbajack's login forgotten for a new login (manual window, Premium seen on the site)");
    }

    /// <summary>Logs out of Nexus: removes Wabbajack's saved login and clears the browser login next time it opens.</summary>
    public static void LogOutNexus()
    {
        if (File.Exists(WabbajackService.NexusLoginFile)) SafeFile.Delete(WabbajackService.NexusLoginFile);
        SafeFile.CreateDir(AppConfig.DataDir);
        SafeFile.WriteAllText(LogoutFlag, DateTime.Now.ToString("O"));
    }
}
