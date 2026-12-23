// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Runtime.InteropServices;

/// <summary>a stand-in for BodySlide.exe in the tests: this program started with "--groupbuild". It shows real Windows dialogs
/// (class #32770) far outside the screen and writes files as a build does. The preset says how: "progress" = a progress window to the
/// end; "failed" = then a window "Failed" that waits for an answer (at most 15 s).</summary>
internal static class BodySlideStandIn
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowEx(int ex, string cls, string title, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr p);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr h);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);

    private const int Popup = unchecked((int)0x80000000), Visible = 0x10000000, Child = 0x40000000, ToolNoFocus = 0x08000080;

    public static int Run(string[] args)
    {
        string Arg(string n) => args[Array.IndexOf(args, n) + 1];
        var to = Arg("--targetdir"); var how = Arg("--preset");
        File.WriteAllText("args.txt", string.Join(" ", args));
        _ = new System.Windows.Forms.ProgressBar().Handle; // registers the progress bar's class
        // another language in "progress": known by its bar, not by the title
        var w = CreateWindowEx(ToolNoFocus, "#32770", how == "progress" ? "Обработка" : "Processing Outfits", Popup | Visible, -32000, -32000, 300, 100, 0, 0, 0, 0);
        var bar = CreateWindowEx(0, "msctls_progress32", "", Child | Visible, 0, 0, 200, 20, w, 0, 0, 0);
        if (w == 0 || bar == 0) return 3;
        void Pump(int ms) { for (var t = 0; t < ms; t += 20) { System.Windows.Forms.Application.DoEvents(); Thread.Sleep(20); } }
        for (var i = 0; i < 12; i++) { Pump(150); File.WriteAllText(Path.Combine(to, $"{i}.nif"), "x"); }
        if (!IsWindowVisible(w)) File.WriteAllText("hidden.txt", "");
        DestroyWindow(w);
        if (how != "failed") return 0;
        CreateWindowEx(ToolNoFocus, "#32770", "Failed", Popup | Visible, -32000, -32000, 300, 100, 0, 0, 0, 0);
        Pump(15000);
        return 0;
    }
}
