// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Collections.Concurrent;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using FunkyLauncher.Services;
using FunkyLauncher.Views;
using Microsoft.Web.WebView2.Core;

namespace FunkyLauncher.Tests;

/// <summary>
/// Four players in a week: the connection to Nexus' file server is reset before the file begins. The real manual download
/// window with the real built-in browser; the browser is told that every address is a small server on this PC, so Nexus
/// itself is never asked.
/// </summary>
internal static class NetRetryTests
{
    private static readonly ConcurrentDictionary<string, int> Hits = new();
    private static readonly byte[] Body = Encoding.ASCII.GetBytes(new string('x', 5000));
    /// <summary>How a path answers its n-th request: ok, reset, hang, gone (403).</summary>
    private static Func<string, int, string> _answer = (_, _) => "ok";

    // which try of the launcher the request belongs to: the browser itself asks two or three times on a reset
    private static ManualDownloadWindow? _w;
    private static bool _shown;
    private static int Tries => _w?.NetTries ?? 0;

    private static int Hit(string path) => Hits.TryGetValue(path, out var n) ? n : 0;

    private static async Task Serve(TcpListener l, X509Certificate2 cert)
    {
        while (true)
        {
            TcpClient c;
            try { c = await l.AcceptTcpClientAsync(); } catch { return; }
            _ = Task.Run(async () =>
            {
                try
                {
                    using var ssl = new SslStream(c.GetStream());
                    await ssl.AuthenticateAsServerAsync(cert);
                    var buf = new byte[16384]; var got = 0;
                    while (!Encoding.ASCII.GetString(buf, 0, got).Contains("\r\n\r\n"))
                    {
                        var n = await ssl.ReadAsync(buf.AsMemory(got));
                        if (n == 0) return;
                        got += n;
                    }
                    var path = Encoding.ASCII.GetString(buf, 0, got).Split(' ')[1].Split('?')[0];
                    var hit = Hits.AddOrUpdate(path, 1, (_, k) => k + 1);
                    var how = _answer(path, hit);
                    if (how == "reset") { c.Client.LingerState = new LingerOption(true, 0); c.Client.Close(); return; }
                    if (how == "hang") { await Task.Delay(20000); return; }
                    var file = path.EndsWith(".zip");
                    var body = how == "gone" ? Encoding.UTF8.GetBytes("<html><body>gone</body></html>") : file ? Body
                        : Encoding.UTF8.GetBytes($"<html><body>mod page<a id=\"slow\" href=\"https://files.nexus-cdn.com/3333/{path.Split('/')[^1]}.zip?md5=k\">Slow download</a></body></html>");
                    var head = $"HTTP/1.1 {(how == "gone" ? "403 Forbidden" : "200 OK")}\r\nContent-Length: {body.Length}\r\nConnection: close\r\n"
                        + (file && how == "ok" ? "Content-Type: application/zip\r\nContent-Disposition: attachment; filename=f.zip\r\n\r\n" : "Content-Type: text/html\r\n\r\n");
                    await ssl.WriteAsync(Encoding.ASCII.GetBytes(head)); await ssl.WriteAsync(body); await ssl.FlushAsync();
                }
                catch { }
                finally { c.Close(); }
            });
        }
    }

    public static void Run(string data)
    {
        T.True("nr1 the connection errors are tried again, an answer of the site, a certificate or our own stop are not",
            ManualDownloadWindow.IsNet(CoreWebView2WebErrorStatus.ConnectionReset) && ManualDownloadWindow.IsNet(CoreWebView2WebErrorStatus.Timeout)
            && !ManualDownloadWindow.IsNet(CoreWebView2WebErrorStatus.ConnectionAborted) && !ManualDownloadWindow.IsNet(CoreWebView2WebErrorStatus.OperationCanceled)
            && !ManualDownloadWindow.IsNet(CoreWebView2WebErrorStatus.CertificateIsInvalid) && !ManualDownloadWindow.IsNet(CoreWebView2WebErrorStatus.Unknown));
        T.True("nr2 few tries, every pause longer than the one before", ManualDownloadWindow.NetPauses.Length is >= 3 and <= 5 && ManualDownloadWindow.NetPauses[0] >= 5
            && ManualDownloadWindow.NetPauses.Zip(ManualDownloadWindow.NetPauses.Skip(1)).All(p => p.Second > p.First));

        using var rsa = RSA.Create(2048);
        using var raw = new CertificateRequest("CN=localhost", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1).CreateSelfSigned(DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddDays(2));
        using var cert = X509CertificateLoader.LoadPkcs12(raw.Export(X509ContentType.Pfx), null);
        var l = new TcpListener(IPAddress.Loopback, 0); l.Start();
        _ = Serve(l, cert);
        Environment.SetEnvironmentVariable("WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS",
            $"--host-resolver-rules=\"MAP * 127.0.0.1:{((IPEndPoint)l.LocalEndpoint).Port}\" --ignore-certificate-errors --disable-quic --no-proxy-server");

        var results = new List<(string Name, bool Ok, string Got)>();
        string? error = null;
        var (pauses, shortPause, answer) = (ManualDownloadWindow.NetPauses, ManualDownloadWindow.ShortPause, ManualDownloadWindow.NetAnswerSeconds);
        var th = new Thread(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            Dispatcher.CurrentDispatcher.InvokeAsync(async () =>
            {
                try { await Live(data, results); }
                catch (Exception e) { error = e.ToString(); }
                finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
            });
            Dispatcher.Run();
        }) { IsBackground = true };
        th.SetApartmentState(ApartmentState.STA);
        th.Start();
        var ended = th.Join(TimeSpan.FromSeconds(200));
        l.Stop();
        Environment.SetEnvironmentVariable("WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS", null);
        (ManualDownloadWindow.NetPauses, ManualDownloadWindow.ShortPause, ManualDownloadWindow.NetAnswerSeconds) = (pauses, shortPause, answer);
        T.True("nr0 the live check ran", ended && error == null && results.Count == 13, error ?? $"{ended} {results.Count}");
        foreach (var r in results) T.True(r.Name, r.Ok, r.Got);
    }

    private static async Task Live(string data, List<(string, bool, string)> results)
    {
        // the launcher's styles without the launcher: "new App" would start it (StartupUri), so only its resources are read
        var app = System.Windows.Application.Current ?? new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var xaml = File.ReadAllText(Path.Combine(BuildChoiceTests.RepoRoot(), "src", "FunkyLauncher", "App.xaml"));
        int from = xaml.IndexOf("<Application.Resources>") + "<Application.Resources>".Length, to = xaml.IndexOf("</Application.Resources>");
        app.Resources = (ResourceDictionary)System.Windows.Markup.XamlReader.Parse(
            "<ResourceDictionary xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" "
            + "xmlns:v=\"clr-namespace:FunkyLauncher.Views;assembly=FunkyLauncher\">" + xaml[from..to] + "</ResourceDictionary>");
        ManualDownloadWindow.NetPauses = new[] { 1, 1, 1 };
        ManualDownloadWindow.ShortPause = 1;
        ManualDownloadWindow.NetAnswerSeconds = 4;
        var inst = BindingFlags.NonPublic | BindingFlags.Instance;
        void Add(string name, bool ok, string got = "") => results.Add((name, ok, got));

        async Task With(string name, Func<string, int, string> how, Func<ManualDownloadWindow, List<ManualItem>, Func<Func<bool>, int, Task<bool>>, Func<Task>, Task> act)
        {
            Hits.Clear(); _answer = how;
            var dir = Path.Combine(data, "nr-" + name); Directory.CreateDirectory(dir);
            var items = Enumerable.Range(1, 3).Select(i => new ManualItem { ModName = "Mod " + i, GameDomain = "g", ModId = i, FileId = i, Size = Body.Length, ArchiveName = $"m{i}.zip" }).ToList();
            var w = new ManualDownloadWindow(items, dir) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -30000, Top = -30000, ShowInTaskbar = false, ShowActivated = false };
            _w = w;
            w.Show();
            async Task<bool> Until(Func<bool> ok, int s) { for (var i = 0; i < s * 10; i++) { if (ok()) return true; await Task.Delay(100); } return ok(); }
            var guard = (WebGuard)typeof(ManualDownloadWindow).GetField("_guard", inst)!.GetValue(w)!;
            // the player's click on "Slow download" of the page that is open
            async Task Click()
            {
                for (var i = 0; i < 150; i++)
                {
                    if (guard.Web.CoreWebView2 is { } c && await c.ExecuteScriptAsync("(function(){var a=document.getElementById('slow');if(!a||document.readyState!='complete')return false;a.click();return true;})()") == "true") return;
                    await Task.Delay(100);
                }
            }
            try { await act(w, items, Until, Click); }
            finally { w.Close(); }
        }
        // Chromium asks once more by itself on a reset: one opening of an address that is reset = two requests here, sometimes three
        const string F = "/3333/1.zip", P1 = "/g/mods/1", P2 = "/g/mods/2";
        void Press(ManualDownloadWindow w, string button) => typeof(ManualDownloadWindow).GetMethod(button, inst)!.Invoke(w, new object[] { w, new RoutedEventArgs() });

        // one more browser of the same profile kept open: the windows below do not wait for it to start anew each time
        var keep = new Window { Width = 300, Height = 200, Left = -30000, Top = -30000, ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual };
        var keepWeb = new Microsoft.Web.WebView2.Wpf.WebView2(); keep.Content = keepWeb; keep.Show();
        await WebProfile.InitAsync(keepWeb);

        await With("ok", (_, _) => "ok", async (w, items, until, click) =>
        {
            await click();
            var done = await until(() => items[0].Done && Hit(P2) == 1, 20);
            Add("nr3 a good connection: one request for the file, the next mod opens as before", done && Hit(F) == 1 && !w.WebFailed && !w.NetWaiting, $"{done} {Hit(F)}");
        });
        await With("twice", (p, n) => p == F && Tries < 2 ? "reset" : "ok", async (w, items, until, click) =>
        {
            var failed = false;
            await click();
            var waited = await until(() => { failed |= w.WebFailed; return w.NetWaiting; }, 15);
            var done = await until(() => { failed |= w.WebFailed; return items[0].Done; }, 30);
            Add("nr4 reset twice, then the file: the launcher gets it by itself, 'The page didn't open' is never shown", waited && done && !failed, $"{waited} {done} {failed}");
            Add("nr5 ...only the file was asked again, once per pause; the mod's page was not", Hit(F) is >= 3 and <= 9 && Hit(P1) == 1, $"{Hit(F)} {Hit(P1)}");
            Add("nr6 ...and the next mod opens with its page in view", await until(() => Hit(P2) == 1 && !w.NetCovered, 15), $"{Hit(P2)}");
        });
        await With("always", (p, _) => p == F ? "reset" : "ok", async (w, items, until, click) =>
        {
            await click();
            var failed = await until(() => w.WebFailed, 30);
            await Task.Delay(500);
            var asked = Hit(F);
            await Task.Delay(8000); // the browser's own reload of its error page would come after 1 and 5 s
            Add("nr7 it never comes: after all tries 'The page didn't open', and nothing is asked any more", failed && w.WebFailed && asked is >= 4 and <= 12 && Hit(F) == asked, $"{failed} {asked} {Hit(F)}");
            Press(w, "Skip_Click");
            var next = await until(() => Hit(P2) == 1 && !w.WebFailed, 20);
            Add("nr8 'Skip' over that message opens the next mod", next && Hit(F) == asked, $"{next} {Hit(P2)} {Hit(F)}");
            await click();
            Add("nr9 ...and its file downloads", await until(() => items[1].Done, 20));
        });
        await With("skip", (p, _) => p == F ? "reset" : "ok", async (w, items, until, click) =>
        {
            ManualDownloadWindow.NetPauses = new[] { 30, 60 };
            await click();
            await until(() => w.NetWaiting, 15);
            await Task.Delay(700);
            var asked = Hit(F);
            await Task.Delay(8000); // the browser's own reload would come after 1 and 5 s
            Add("nr15 during the pause nothing is asked, by the browser itself either", w.NetWaiting && Hit(F) == asked, $"{asked} {Hit(F)}");
            Press(w, "Skip_Click");
            var next = await until(() => Hit(P2) == 1 && !w.NetWaiting && !w.NetCovered, 15);
            await Task.Delay(1500);
            Add("nr10 'Skip' during the wait: the next mod, the old file is not asked again", next && Hit(F) <= 3, $"{next} {Hit(F)}");
            ManualDownloadWindow.NetPauses = new[] { 1, 1, 1 };
        });
        await With("gone", (p, n) => p != F || Hit(P1) > 1 ? "ok" : Tries == 0 ? "reset" : "gone", async (w, items, until, click) =>
        {
            await click();
            var page = await until(() => Hit(P1) == 2 && !w.NetCovered, 20);
            await click();
            Add("nr11 the link is no longer good: the mod's page opens for a new one", page && await until(() => items[0].Done, 20), $"{page} {Hit(P1)}");
        });
        await With("hang", (p, n) => p != F || Tries > 1 ? "ok" : Tries == 0 ? "reset" : "hang", async (w, items, until, click) =>
        {
            await click();
            Add("nr12 a try with no answer at all does not hang: the next try brings the file", await until(() => items[0].Done, 30), $"{Hit(F)}");
        });
        await With("page", (p, n) => p == P1 && Tries == 0 && !_shown ? "reset" : "ok", async (w, items, until, click) =>
        {
            await until(() => w.NetWaiting, 15);
            _shown = true;
            var back = await until(() => Hit(P1) >= 2 && !w.NetWaiting && !w.NetCovered && !w.WebFailed, 20);
            await click();
            Add("nr13 the mod's page itself broke off: it opens again and works", back && await until(() => items[0].Done, 20), $"{back} {Hit(P1)}");
        });
        keep.Close(); keepWeb.Dispose();
        // the journal: every reset was seen at once (a browser hidden under the message told of it late, and to the wrong mod)
        var log = File.ReadAllLines(Path.Combine(FunkyLauncher.Core.AppConfig.DataDir, "launcher.log")).Where(x => x.Contains("manual net:")).ToList();
        Add("nr14 only the server that never answered was waited for; nothing was put down to another mod", log.Count(x => x.Contains("no answer")) == 1 && !log.Any(x => x.Contains("Mod 2")),
            string.Join(" | ", log.Where(x => x.Contains("no answer") || x.Contains("Mod 2"))));
    }
}
