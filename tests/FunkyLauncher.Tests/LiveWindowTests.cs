// Funky Launcher - Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
// the support chat and "Report a flaw" over the whole launcher, clickable while a
// window that holds the launcher is open, not closed with the window they were opened from. Real windows, off screen.
using System.Windows;

using System.Windows.Threading;
using FunkyLauncher.Views;

namespace FunkyLauncher.Tests;

internal static class LiveWindowTests
{
    private static string Src(params string[] p) => File.ReadAllText(Path.Combine(new[] { BuildChoiceTests.RepoRoot(), "src", "FunkyLauncher" }.Concat(p).ToArray()));

    private static Window Off(string title) => new() { Title = title, Width = 300, Height = 200, Left = -30000, Top = -30000, ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual };

    public static void Run(string data)
    {
        var chat = Src("Views", "SupportChatWindow.cs");
        var flaw = Src("Views", "FlawWindow.cs");
        T.True("lw1 the support chat: no owner, over the whole launcher (LiveWindow), opened the same way from every window",
            chat.Contains("LiveWindow.Attach(_open, owner)") && !chat.Contains("{ Owner = owner }"));
        T.True("lw2 'Report a flaw' the same", flaw.Contains("LiveWindow.Attach(_open, owner)") && !flaw.Contains("_open.Owner = owner"));
        T.True("lw3 their own dialogs (file, delete) keep them waiting, as any window", chat.Contains("LiveWindow.OwnDialog(this, () => dlg.ShowDialog(this))")
            && chat.Contains("LiveWindow.OwnDialog(this, () => Dialog.Show(this,") && flaw.Contains("LiveWindow.OwnDialog(this, () => dlg.ShowDialog(this))"));
        T.True("lw4 the windows that hold the launcher stay modal (manual download, mods, 18+ pack): nothing else changes for the install",
            Src("Views", "ModsWindow.cs").Contains("w.ShowDialog()") && Src("Views", "AddonWindow.cs").Contains("ShowDialog()") && Src("Views", "SetupView.xaml.cs").Contains("new ManualDownloadWindow(r.NeedManual"));

        string? error = null;
        var results = new List<(string Name, bool Ok, string Got)>();
        var th = new Thread(() =>
        {
            try
            {
                var main = Off("main"); main.Show();
                var holder = Off("manual download"); holder.Show(); // the window the chat is opened from
                var live = Off("chat"); var box = new System.Windows.Controls.TextBox { Text = "черновик" }; live.Content = box;
                LiveWindow.Attach(live, holder);
                live.Left = -30000; live.Top = -30000; live.ShowActivated = false;
                live.Show();
                holder.Close();
                results.Add(("lw5 the window it was opened from closed: the chat stays open, the draft kept", live.IsVisible && box.Text == "черновик", $"{live.IsVisible} {box.Text}"));
                // a holding window opens (modal, as manual download, "Build it yourself", the 18+ question)
                var dlg = Off("modal"); dlg.Owner = main;
                bool? clickable = null, mainLocked = null;
                var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
                timer.Tick += (_, _) => { timer.Stop(); clickable = LiveWindow.Clickable(live); mainLocked = !LiveWindow.Clickable(main); box.Text += " и ещё"; dlg.Close(); };
                timer.Start();
                dlg.ShowDialog();
                results.Add(("lw6 a holding window open: the chat takes clicks and typing", clickable == true && box.Text == "черновик и ещё", $"{clickable} {box.Text}"));
                results.Add(("lw7 ...while the rest of the launcher stays locked (no second 'Install', no folder change)", mainLocked == true, $"{mainLocked}"));
                results.Add(("lw8 closed again: the launcher and the chat both take clicks", LiveWindow.Clickable(main) && LiveWindow.Clickable(live), ""));
                // its own dialog: the chat waits for it (no second file dialog over the first)
                bool? ownWait = null;
                var own = Off("own file dialog"); own.Owner = live;
                var t2 = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
                t2.Tick += (_, _) => { t2.Stop(); ownWait = !LiveWindow.Clickable(live); own.Close(); };
                t2.Start();
                LiveWindow.OwnDialog(live, () => own.ShowDialog());
                results.Add(("lw9 its own dialog open: the chat itself waits for it", ownWait == true, $"{ownWait}"));
                live.WindowState = WindowState.Minimized; live.WindowState = WindowState.Normal;
                results.Add(("lw10 minimized and back: still open with the draft", live.IsVisible && box.Text == "черновик и ещё", ""));
                live.Close(); main.Close();
            }
            catch (Exception e) { error = e.ToString(); }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        });
        th.SetApartmentState(ApartmentState.STA);
        th.Start();
        th.Join(TimeSpan.FromSeconds(30));
        T.True("lw0 the window check ran", error == null && results.Count == 6, error ?? results.Count.ToString());
        foreach (var r in results) T.True(r.Name, r.Ok, r.Got);
    }
}
