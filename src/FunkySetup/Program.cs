// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
// A modlist's small installer: gets the official Funky Launcher from GitHub releases (checked by SHA-256), puts it into
// %LOCALAPPDATA%\FunkyLauncher\app and starts it on the install page of this modlist ("--open <id>").
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace FunkySetup;

internal static unsafe class Program
{
    private const string ExeUrl = "https://github.com/FunkyPlay/FunkyLauncher/releases/latest/download/FunkyLauncher.exe";
    private const string HashUrl = ExeUrl + ".sha256";
    private const string ManualUrl = "https://funkylauncher.com/download";

    private static string _id = "", _title = "", _wndTitle = "";
    private static nint _wnd, _text, _bar, _cover;
    private static int _coverW, _coverH, _coverShownH;
    // an installer with a picture is dark, with its own bar and the error inside the window
    private static bool _dark;
    private static int _pct;
    private static bool _errShown;
    private static RECT _barRect;
    private static nint _bgBrush, _link, _linkLabel;
    private const uint Bg = 0x00120B0B, Fg = 0x00FFFFFF, Fg2 = 0x00C8B8B8, Track = 0x002A1E1E, Url = 0x00FFE87A; // #0B0B12 #FFFFFF #B8B8C8 #1E1E2A #7AE8FF (BGR)

    private sealed class SetupError(string text) : Exception(text);
    private static string _error = "";

    // the language of Windows, as in the launcher (Russian for ru/uk/be/kk, English for everything else).
    // The app has no culture data (InvariantGlobalization), so the UI language comes from Windows itself.
    private static readonly bool Ru = (GetUserDefaultUILanguage() & 0x3FF) is 0x19 or 0x22 or 0x23 or 0x3F;
    private static string T(string ru, string en) => Ru ? ru : en;

    [STAThread]
    private static int Main()
    {
        foreach (var a in typeof(Program).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>())
        {
            if (a.Key == "ModlistId") _id = a.Value ?? "";
            if (a.Key == "ModlistTitle") _title = a.Value ?? "";
            if (a.Key == "WindowTitle") _wndTitle = a.Value ?? ""; // an installer of its own (Runner Nights)
        }
        LoadCover();
        _dark = _cover != 0;
        CreateUi();
        var worker = new Thread(Work) { IsBackground = true };
        worker.Start();

        MSG msg;
        while (GetMessageW(&msg, 0, 0, 0) > 0)
        {
            TranslateMessage(&msg);
            DispatchMessageW(&msg);
        }
        if (_error.Length > 0 && _dark) return 1; // the error was shown in the window
        if (_error.Length > 0)
        {
            var answer = MessageBoxW(0,
                T($"Не получилось подготовить Funky Launcher:\n{_error}\n\nСкачать лаунчер вручную с funkylauncher.com/download?",
                  $"Could not get Funky Launcher ready:\n{_error}\n\nDownload the launcher yourself from funkylauncher.com/download?"),
                T($"{_title}: установка", $"{_title}: setup"), 0x4 | 0x30); // Yes/No, warning
            if (answer == 6) Process.Start(new ProcessStartInfo(ManualUrl) { UseShellExecute = true });
            return 1;
        }
        return 0;
    }

    private static void Work()
    {
        try
        {
            // FUNKYSETUP_DEMO (developer tests only, for the design shots): "50" shows the bar at 50 %, "error" the error
            if (Environment.GetEnvironmentVariable("FUNKYSETUP_DEMO") is { Length: > 0 } demo)
            {
                if (demo == "error") throw new SetupError(T("Не получилось скачать. Проверь интернет и запусти файл ещё раз.", "The download failed. Check your internet and run the file again."));
                if (int.TryParse(demo, out var dp)) { Status(T($"Скачиваю Funky Launcher… {dp}%", $"Downloading Funky Launcher… {dp}%"), dp); Thread.Sleep(Timeout.Infinite); }
            }
            // FUNKYLAUNCHER_DATA (developer tests only): the same throwaway folder the launcher uses
            var data = Environment.GetEnvironmentVariable("FUNKYLAUNCHER_DATA") is { Length: > 0 } test
                ? test : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FunkyLauncher");
            var dir = Path.Combine(data, "app");
            Directory.CreateDirectory(dir);
            var exe = Path.Combine(dir, "FunkyLauncher.exe");

            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("FunkySetup/1.0");

            Status(T("Проверяю последнюю версию Funky Launcher…", "Checking the latest Funky Launcher…"), 0);
            string? want = null;
            try { want = http.GetStringAsync(HashUrl).GetAwaiter().GetResult().Trim().Split(' ', '\t', '\r', '\n')[0].ToLowerInvariant(); }
            catch { /* offline: use the copy we have, if any */ }

            var have = File.Exists(exe) ? Sha256(exe) : null;
            if (want == null && have == null) throw new SetupError(T("Не получилось скачать. Проверь интернет и запусти файл ещё раз.", "The download failed. Check your internet and run the file again."));

            if (want != null && have != want)
            {
                var part = exe + ".part";
                using (var resp = http.GetAsync(ExeUrl, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult())
                {
                    resp.EnsureSuccessStatusCode();
                    var total = resp.Content.Headers.ContentLength ?? 0;
                    using var src = resp.Content.ReadAsStream();
                    using var dst = File.Create(part);
                    var buf = new byte[1 << 16];
                    long done = 0;
                    int n, lastPct = -1;
                    while ((n = src.Read(buf, 0, buf.Length)) > 0)
                    {
                        dst.Write(buf, 0, n);
                        done += n;
                        var pct = total > 0 ? (int)(done * 100 / total) : 0;
                        if (pct != lastPct)
                        {
                            lastPct = pct;
                            Status(T($"Скачиваю Funky Launcher… {pct}%", $"Downloading Funky Launcher… {pct}%"), pct);
                        }
                    }
                }
                Status(T("Проверяю файл…", "Checking the file…"), 100);
                if (Sha256(part) != want) { File.Delete(part); throw new SetupError(T("Файл не прошёл проверку, я его не запускаю. Скачай установщик заново.",
                                                                                        "The file did not pass the check, so I did not run it. Download the installer again.")); }
                try { File.Move(part, exe, true); }
                catch when (have != null) { File.Delete(part); } // the launcher is open: it updates itself
            }

            Status(T($"Готово. Открываю {_title}…", $"Done. Opening {_title}…"), 100);
            Process.Start(new ProcessStartInfo(exe, $"--open {_id} --from-setup") { WorkingDirectory = dir, UseShellExecute = false });
            Thread.Sleep(800);
        }
        catch (Exception e)
        {
            _error = e is SetupError || !_dark ? e.Message
                : T("Не получилось скачать. Проверь интернет и запусти файл ещё раз.", "The download failed. Check your internet and run the file again.");
        }
        PostMessageW(_wnd, _dark && _error.Length > 0 ? 0x8001u : 0x0010u, 0, 0); // the error in the window, or WM_CLOSE
    }

    private static string Sha256(string file)
    {
        using var s = File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(s)).ToLowerInvariant();
    }

    private static void Status(string text, int pct)
    {
        fixed (char* t = text) SendMessageW(_text, 0x000C, 0, (nint)t); // WM_SETTEXT
        if (!_dark) { SendMessageW(_bar, 0x0402, pct, 0); return; }     // PBM_SETPOS
        _pct = Math.Clamp(pct, 0, 100);
        fixed (RECT* r = &_barRect) InvalidateRect(_wnd, r, 0);
    }

    // ---- a tiny Win32 window: one line of text and a progress bar
    private static void CreateUi()
    {
        var inst = GetModuleHandleW(null);
        fixed (char* cls = "FunkySetupWnd")
        {
            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                lpfnWndProc = &WndProc,
                hInstance = inst,
                hCursor = LoadCursorW(0, 32512),
                hbrBackground = _dark ? (_bgBrush = CreateSolidBrush(Bg)) : 16, // COLOR_BTNFACE + 1
                lpszClassName = cls,
                hIcon = LoadIconW(inst, (char*)32512),
            };
            RegisterClassExW(&wc);
            var dpi = GetDpiForSystem();
            int S(int v) => v * (int)dpi / 96;
            var title = _wndTitle.Split('|') is { Length: 2 } wt ? T(wt[0], wt[1]) : _wndTitle.Length > 0 ? _wndTitle : T($"{_title}: установка (Funky Launcher)", $"{_title}: setup (Funky Launcher)");
            fixed (char* tt = title)
            {
                int w = S(480), h = S(150);
                int x = (GetSystemMetrics(0) - w) / 2, y = (GetSystemMetrics(1) - h) / 2;
                // FUNKYSETUP_POS (developer tests only): "x,y" of the window, so a test never opens it on another screen
                var at = Environment.GetEnvironmentVariable("FUNKYSETUP_POS")?.Split(',');
                var fixedPos = at is { Length: 2 } && int.TryParse(at[0], out var ax) && int.TryParse(at[1], out var ay) ? (ax, ay) : ((int, int)?)null;
                if (fixedPos is { } fp) (x, y) = fp;
                if (_cover != 0) { _coverShownH = S(448) * _coverH / _coverW; h += _coverShownH; if (fixedPos == null) y = (GetSystemMetrics(1) - h) / 2; }
                _wnd = CreateWindowExW(0, cls, tt, 0x00C80000 | 0x00020000 | 0x10000000, x, y, w, h, 0, 0, inst, null); // caption|sysmenu|minimize|visible
            }
            if (_cover != 0) // the client is a bit narrower than the window: the picture fills it edge to edge
            {
                RECT rc; GetClientRect(_wnd, &rc);
                var shown = (rc.right - rc.left) * _coverH / _coverW;
                SetWindowPos(_wnd, 0, 0, 0, S(480), S(150) + shown, 0x0002 | 0x0004); // NOMOVE|NOZORDER
                _coverShownH = shown;
            }
            var top = _coverShownH;
            var font = CreateFontW(-S(15), 0, 0, 0, 400, 0, 0, 0, 1, 0, 0, 5, 0, "Segoe UI");
            fixed (char* st = "STATIC") fixed (char* empty = T("Подготовка…", "Getting ready…"))
                _text = CreateWindowExW(0, st, empty, 0x50000000, S(16), top + S(16), S(430), S(40), _wnd, 0, inst, null);
            if (!_dark)
                fixed (char* pb = "msctls_progress32")
                    _bar = CreateWindowExW(0, pb, null, 0x50000000, S(16), top + S(62), S(430), S(22), _wnd, 0, inst, null);
            else
            {
                _barRect = new RECT { left = S(16), top = top + S(62), right = S(16) + S(430), bottom = top + S(62) + S(22) };
                // the link to the manual download, shown only with an error, where the bar was (SS_NOTIFY, hidden)
                // the words grey, the address in #7AE8FF (it is the part to click)
                var label = T("Скачать лаунчер вручную: ", "Download the launcher yourself: ");
                int lw;
                var dc = GetDC(_wnd);
                var oldFont = SelectObject(dc, font);
                SIZE sz;
                fixed (char* lp = label) GetTextExtentPoint32W(dc, lp, label.Length, &sz);
                SelectObject(dc, oldFont);
                ReleaseDC(_wnd, dc);
                lw = sz.cx;
                fixed (char* st = "STATIC") fixed (char* lt = label)
                    _linkLabel = CreateWindowExW(0, st, lt, 0x40000000, S(16), top + S(62), lw, S(22), _wnd, 0, inst, null);
                fixed (char* st = "STATIC") fixed (char* ut = "funkylauncher.com/download")
                    _link = CreateWindowExW(0, st, ut, 0x40000100, S(16) + lw, top + S(62), S(430) - lw, S(22), _wnd, 0, inst, null);
                SendMessageW(_linkLabel, 0x0030, font, 1);
                SendMessageW(_link, 0x0030, font, 1);
                SetClassLongPtrW(_link, -12, LoadCursorW(0, 32649)); // a hand over the link
                int on = 1;
                DwmSetWindowAttribute(_wnd, 20, &on, 4); // a dark title bar where Windows allows it
            }
            SendMessageW(_text, 0x0030, font, 1); // WM_SETFONT
        }
    }

    [UnmanagedCallersOnly]
    private static nint WndProc(nint h, uint m, nint w, nint l)
    {
        if (m == 0x0002) { PostQuitMessage(0); return 0; } // WM_DESTROY
        if (m == 0x0138 && _dark) // WM_CTLCOLORSTATIC: light text on the dark window
        {
            SetTextColor(w, l == _link ? Url : l == _linkLabel ? Fg2 : Fg);
            SetBkColor(w, Bg);
            return _bgBrush;
        }
        if (m == 0x8001) // the error: its text in the window, the link instead of the bar
        {
            _errShown = true;
            fixed (char* t = _error) SendMessageW(_text, 0x000C, 0, (nint)t);
            ShowWindow(_linkLabel, 5);
            ShowWindow(_link, 5);
            InvalidateRect(h, null, 1);
            return 0;
        }
        if (m == 0x0111 && l == _link && _link != 0) // WM_COMMAND, STN_CLICKED
        {
            try { Process.Start(new ProcessStartInfo(ManualUrl) { UseShellExecute = true }); } catch { }
            return 0;
        }
        if (m == 0x000F && _cover != 0) // WM_PAINT: the cover on top, scaled smoothly
        {
            PAINTSTRUCT ps;
            var dc = BeginPaint(h, &ps);
            RECT rc; GetClientRect(h, &rc);
            var mem = CreateCompatibleDC(dc);
            var old = SelectObject(mem, _cover);
            SetStretchBltMode(dc, 4); // HALFTONE
            SetBrushOrgEx(dc, 0, 0, 0);
            StretchBlt(dc, 0, 0, rc.right - rc.left, _coverShownH, mem, 0, 0, _coverW, _coverH, 0x00CC0020); // SRCCOPY
            SelectObject(mem, old);
            DeleteDC(mem);
            if (_dark && !_errShown)
            {
                var b = _barRect;
                SetDCBrushColor(dc, Track);
                FillRect(dc, &b, GetStockObject(18)); // DC_BRUSH
                var width = b.right - b.left;
                var fill = width * _pct / 100;
                for (var i = 0; i < fill; i++) // #FF3FD2 → #7AE8FF from left to right
                {
                    var t = width > 1 ? i / (double)(width - 1) : 0;
                    uint r = (uint)(255 + (122 - 255) * t), g = (uint)(63 + (232 - 63) * t), bl = (uint)(210 + (255 - 210) * t);
                    SetDCBrushColor(dc, r | (g << 8) | (bl << 16));
                    var col = new RECT { left = b.left + i, top = b.top, right = b.left + i + 1, bottom = b.bottom };
                    FillRect(dc, &col, GetStockObject(18));
                }
            }
            EndPaint(h, &ps);
            return 0;
        }
        return DefWindowProcW(h, m, w, l);
    }

    /// <summary>a picture of the modlist on top of the window, when the installer was built with one (SetupCover).</summary>
    private static void LoadCover()
    {
        try
        {
            using var r = typeof(Program).Assembly.GetManifestResourceStream("cover.bmp");
            if (r == null) return;
            var file = Path.Combine(Path.GetTempPath(), "FunkySetup-cover-" + Environment.ProcessId + ".bmp");
            using (var f = File.Create(file)) r.CopyTo(f);
            fixed (char* pf = file) _cover = LoadImageW(0, pf, 0, 0, 0, 0x0010); // IMAGE_BITMAP, LR_LOADFROMFILE
            try { File.Delete(file); } catch { }
            if (_cover == 0) return;
            BITMAP bm;
            GetObjectW(_cover, sizeof(BITMAP), &bm);
            _coverW = bm.bmWidth; _coverH = bm.bmHeight;
            if (_coverW <= 0 || _coverH <= 0) _cover = 0;
        }
        catch { _cover = 0; }
    }

    // ---- Win32
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int left, top, right, bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct BITMAP { public int bmType, bmWidth, bmHeight, bmWidthBytes; public ushort bmPlanes, bmBitsPixel; public nint bmBits; }
    [StructLayout(LayoutKind.Sequential)] private struct PAINTSTRUCT { public nint hdc; public int fErase; public RECT rcPaint; public int fRestore, fIncUpdate; public fixed byte rgbReserved[32]; }
    [StructLayout(LayoutKind.Sequential)] private struct SIZE { public int cx, cy; }
    [DllImport("user32")] private static extern nint GetDC(nint h);
    [DllImport("user32")] private static extern int ReleaseDC(nint h, nint dc);
    [DllImport("gdi32")] private static extern int GetTextExtentPoint32W(nint dc, char* s, int n, SIZE* size);
    [DllImport("gdi32")] private static extern nint CreateSolidBrush(uint color);
    [DllImport("gdi32")] private static extern uint SetDCBrushColor(nint dc, uint color);
    [DllImport("gdi32")] private static extern nint GetStockObject(int i);
    [DllImport("gdi32")] private static extern uint SetTextColor(nint dc, uint color);
    [DllImport("gdi32")] private static extern uint SetBkColor(nint dc, uint color);
    [DllImport("user32")] private static extern int FillRect(nint dc, RECT* r, nint brush);
    [DllImport("user32")] private static extern int InvalidateRect(nint h, RECT* r, int erase);
    [DllImport("user32")] private static extern int ShowWindow(nint h, int cmd);
    [DllImport("user32")] private static extern nint SetClassLongPtrW(nint h, int index, nint value);
    [DllImport("dwmapi")] private static extern int DwmSetWindowAttribute(nint h, uint attr, void* value, uint size);
    [DllImport("user32")] private static extern int GetClientRect(nint h, RECT* r);
    [DllImport("user32")] private static extern int SetWindowPos(nint h, nint after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32")] private static extern nint BeginPaint(nint h, PAINTSTRUCT* ps);
    [DllImport("user32")] private static extern int EndPaint(nint h, PAINTSTRUCT* ps);
    [DllImport("user32")] private static extern nint LoadImageW(nint inst, char* name, uint type, int cx, int cy, uint flags);
    [DllImport("gdi32")] private static extern int GetObjectW(nint h, int size, void* buf);
    [DllImport("gdi32")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32")] private static extern int DeleteDC(nint dc);
    [DllImport("gdi32")] private static extern nint SelectObject(nint dc, nint obj);
    [DllImport("gdi32")] private static extern int SetStretchBltMode(nint dc, int mode);
    [DllImport("gdi32")] private static extern int SetBrushOrgEx(nint dc, int x, int y, nint prev);
    [DllImport("gdi32")] private static extern int StretchBlt(nint dc, int x, int y, int w, int h, nint src, int sx, int sy, int sw, int sh, uint rop);
    [StructLayout(LayoutKind.Sequential)]
    private struct WNDCLASSEXW
    {
        public uint cbSize, style;
        public delegate* unmanaged<nint, uint, nint, nint, nint> lpfnWndProc;
        public int cbClsExtra, cbWndExtra;
        public nint hInstance, hIcon, hCursor, hbrBackground;
        public char* lpszMenuName, lpszClassName;
        public nint hIconSm;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG { public nint hwnd; public uint message; public nint wParam, lParam; public uint time; public int x, y; }

    [DllImport("user32")] private static extern ushort RegisterClassExW(WNDCLASSEXW* wc);
    [DllImport("user32")] private static extern nint CreateWindowExW(uint ex, char* cls, char* name, uint style, int x, int y, int w, int h, nint parent, nint menu, nint inst, void* param);
    [DllImport("user32")] private static extern nint DefWindowProcW(nint h, uint m, nint w, nint l);
    [DllImport("user32")] private static extern int GetMessageW(MSG* msg, nint h, uint min, uint max);
    [DllImport("user32")] private static extern int TranslateMessage(MSG* msg);
    [DllImport("user32")] private static extern nint DispatchMessageW(MSG* msg);
    [DllImport("user32")] private static extern void PostQuitMessage(int code);
    [DllImport("user32")] private static extern int PostMessageW(nint h, uint m, nint w, nint l);
    [DllImport("user32")] private static extern nint SendMessageW(nint h, uint m, nint w, nint l);
    [DllImport("user32")] private static extern nint LoadCursorW(nint inst, nint id);
    [DllImport("user32")] private static extern nint LoadIconW(nint inst, char* id);
    [DllImport("user32")] private static extern int GetSystemMetrics(int i);
    [DllImport("user32")] private static extern uint GetDpiForSystem();
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern int MessageBoxW(nint h, string text, string caption, uint type);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] private static extern nint GetModuleHandleW(string? name);
    [DllImport("kernel32")] private static extern ushort GetUserDefaultUILanguage();
    [DllImport("gdi32", CharSet = CharSet.Unicode)] private static extern nint CreateFontW(int h, int w, int esc, int orient, int weight, uint italic, uint underline, uint strike, uint charset, uint outPrec, uint clipPrec, uint quality, uint pitch, string face);
}
