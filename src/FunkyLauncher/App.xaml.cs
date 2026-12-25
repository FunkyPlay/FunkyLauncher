// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace FunkyLauncher;

public partial class App : Application
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_CAPTION_COLOR = 35; // Windows 11

    private static Mutex? _single;

    public App() => Services.StartFail.Watch(); // before the resources and the main window: an error there must be told too

    protected override void OnStartup(StartupEventArgs e)
    {
        // the shots mode writes only inside its test data folder (SafeFile.Guard); without one it does not start
        // only in our working build (-p:FunkyShots=true), never in the player's
#if SHOTS
        if (e.Args.Contains("--shots"))
        {
            if (Environment.GetEnvironmentVariable("FUNKYLAUNCHER_DATA") is not { Length: > 0 }) { Environment.Exit(2); return; } // Shutdown let the window open first, and it wrote the real settings
            Environment.SetEnvironmentVariable("FUNKYLAUNCHER_SANDBOX", "1");
        }
#endif
        // hidden guard of recording mode: waits for the launcher to exit and puts the desktop back
        if (Services.ModeGuard.RunIfGuard(e.Args)) { Environment.Exit(0); return; }
        // developer test: install a Nexus-list modlist without the window, then exit
        if (Services.TestInstall.Is(e.Args))
        {
            var code = Task.Run(() => Services.TestInstall.RunAsync(e.Args)).GetAwaiter().GetResult();
            Environment.Exit(code);
            return;
        }
        // started by the previous version after an update: let it close first (it holds the lock below)
        Services.LauncherUpdate.WaitForPrevious(e.Args);
        Services.LauncherUpdate.CleanupOld();
        // one launcher per data folder: a second start only brings the running window to the front
        // (two copies wrote the same settings and modlist.txt at once)
        var key = "FunkyLauncher." + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(Core.AppConfig.DataDir.ToLowerInvariant())))[..16];
        _single = new Mutex(true, key + ".single", out var first);
        var show = new EventWaitHandle(false, EventResetMode.AutoReset, key + ".show");
        if (!first)
        {
            // "--open <modlistId>" (a modlist's small installer): the running launcher opens that modlist
            FunkyLauncher.MainWindow.WriteOpenRequest(e.Args);
            show.Set();
            // its window comes up and this start ends; it closes meanwhile: this one goes on; it hangs without a window: say so
            if (!Services.StartFail.Continue(_single)) { Environment.Exit(0); return; }
        }
        new Thread(() =>
        {
            while (show.WaitOne())
                Dispatcher.Invoke(() =>
                {
                    if (MainWindow is not FunkyLauncher.MainWindow w) return;
                    w.Show();
                    if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
                    w.Activate();
                    w.TakeOpenRequest();
                });
        }) { IsBackground = true }.Start();


        // every launcher window gets a dark title bar, whatever the Windows theme is
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((s, _) => DarkTitleBar((Window)s)));
        Services.Looks.Apply(Core.Settings.Load()); // the theme: before the main window takes its colours
        base.OnStartup(e);
    }

    public static void DarkTitleBar(Window w)
    {
        try
        {
            var hwnd = new WindowInteropHelper(w).Handle;
            if (hwnd == IntPtr.Zero) return;
            var on = 1;
            DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref on, sizeof(int));
            // iOS style 11.12: the title bar takes the top colour of the window's background (the main window: the top of its
            // gradient, #1B1A2B; the other windows: their plain fill, #121220). Mica / Acrylic is not used: WPF draws the whole
            // client area opaque, and the transparent-client workaround breaks the --shots pictures and software rendering.
            var bg = w is MainWindow ? Current?.TryFindResource("WindowBackdrop") as System.Windows.Media.Brush : w.Background;
            var c = bg switch
            {
                System.Windows.Media.SolidColorBrush { Color.A: > 0 } sb => sb.Color,
                System.Windows.Media.GradientBrush { GradientStops.Count: > 0 } gb => gb.GradientStops[0].Color,
                _ => System.Windows.Media.Color.FromRgb(0x12, 0x12, 0x20),
            };
            var color = c.R | (c.G << 8) | (c.B << 16); // COLORREF 0x00BBGGRR
            DwmSetWindowAttribute(hwnd, DWMWA_CAPTION_COLOR, ref color, sizeof(int));
            // the first frame of a window (before WPF draws its content) is the launcher background, not white
            if (HwndSource.FromHwnd(hwnd)?.CompositionTarget is { } ct)
                ct.BackgroundColor = System.Windows.Media.Color.FromRgb(c.R, c.G, c.B);
        }
        catch { /* older Windows: keep the default title bar */ }
    }
}
