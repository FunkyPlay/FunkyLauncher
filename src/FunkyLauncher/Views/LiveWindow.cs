// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using ComponentDispatcher = System.Windows.Interop.ComponentDispatcher;
using System.Windows.Threading;

namespace FunkyLauncher.Views;

/// <summary>
/// the support chat and "Report a flaw" work as a chat on a site: over the whole
/// launcher and any of its windows, from every screen, never closed nor locked by the window it was opened from.
/// The safest way for the install: the windows that hold the launcher (manual download, the mod list, the 18+ pack, the
/// questions) stay modal for everything else; only this window is made clickable again while one of them is open
/// (WPF disables every window of the thread for a modal one, we enable just this one back). So a second "Install", a
/// folder change or closing the launcher stay locked as before.
/// - no owner: closing or minimizing the window it was opened from leaves it as it is, with what was typed;
/// - over the launcher's windows while the launcher is in front, not over the game or other programs;
/// - closed with the main window (the launcher closing).
/// </summary>
public static class LiveWindow
{
    [DllImport("user32.dll")] private static extern bool EnableWindow(IntPtr hWnd, bool enable);
    [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr hWnd);

    /// <summary>Set before <see cref="Window.Show"/>: no owner, placed over <paramref name="near"/> (else the main window).</summary>
    public static void Attach(Window w, Window? near)
    {
        w.Owner = null;
        w.ShowInTaskbar = true;
        var over = near is { IsVisible: true } ? near : Application.Current?.MainWindow is { IsVisible: true } mw ? mw : null;
        if (over != null && over.WindowState != WindowState.Minimized)
        {
            w.WindowStartupLocation = WindowStartupLocation.Manual;
            var width = double.IsNaN(w.Width) ? 560 : w.Width;
            var height = double.IsNaN(w.Height) ? 680 : w.Height;
            w.Left = over.Left + Math.Max(0, (over.ActualWidth - width) / 2);
            w.Top = over.Top + Math.Max(0, (over.ActualHeight - height) / 2);
        }
        else w.WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var app = Application.Current;
        // while a question or another holding window is open it comes first (never hidden under this one); this one stays
        // clickable and comes to the front on a click, and is on top again once that window is closed
        void On(object? s, EventArgs e) => w.Topmost = !ComponentDispatcher.IsThreadModal || Own(w);
        void Off(object? s, EventArgs e) => w.Topmost = false;
        // a modal window opened anywhere in the launcher: this one is enabled back right after WPF disabled it
        void Modal(object? s, EventArgs e)
        {
            if (Own(w)) return; // its own file dialog: this window waits for it, as any window does
            w.Topmost = false;
            w.Dispatcher.BeginInvoke(DispatcherPriority.Background, () => Enable(w));
        }
        void ModalEnd(object? s, EventArgs e) { if (!ComponentDispatcher.IsThreadModal && app?.Windows.OfType<Window>().Any(x => x.IsActive) != false) w.Topmost = true; }
        void MainClosed(object? s, EventArgs e) => w.Close();
        var main = app?.MainWindow;
        if (app != null) { app.Activated += On; app.Deactivated += Off; w.Topmost = !ComponentDispatcher.IsThreadModal && (app.Windows.OfType<Window>().Any(x => x.IsActive) || main == null); }
        System.Windows.Interop.ComponentDispatcher.EnterThreadModal += Modal;
        System.Windows.Interop.ComponentDispatcher.LeaveThreadModal += ModalEnd;
        if (main != null && main != w) main.Closed += MainClosed;
        w.Closed += (_, _) =>
        {
            if (app != null) { app.Activated -= On; app.Deactivated -= Off; }
            System.Windows.Interop.ComponentDispatcher.EnterThreadModal -= Modal;
            System.Windows.Interop.ComponentDispatcher.LeaveThreadModal -= ModalEnd;
            if (main != null) main.Closed -= MainClosed;
            OwnDialogs.Remove(w);
        };
        // opened while a modal window is open (its "Support" button): enabled from the start
        w.SourceInitialized += (_, _) => w.Dispatcher.BeginInvoke(DispatcherPriority.Background, () => Enable(w));
    }

    private static readonly HashSet<Window> OwnDialogs = new();
    private static bool Own(Window w) => OwnDialogs.Contains(w);

    /// <summary>The window's own modal dialog (pick a file): while it is open the window is not enabled back.</summary>
    public static T OwnDialog<T>(Window w, Func<T> show)
    {
        OwnDialogs.Add(w);
        try { return show(); }
        finally { OwnDialogs.Remove(w); }
    }

    internal static void Enable(Window w)
    {
        var h = new WindowInteropHelper(w).Handle;
        if (h != IntPtr.Zero && w.IsVisible && !Own(w) && !IsWindowEnabled(h)) EnableWindow(h, true);
    }

    /// <summary>For the tests: whether the window takes clicks (Win32 enabled).</summary>
    internal static bool Clickable(Window w) => new WindowInteropHelper(w).Handle is var h && h != IntPtr.Zero && IsWindowEnabled(h);
}
