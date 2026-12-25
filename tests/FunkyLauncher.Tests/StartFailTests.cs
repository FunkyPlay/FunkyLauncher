// Funky Launcher - Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using FunkyLauncher.Services;
using static FunkyLauncher.Services.StartFail;

namespace FunkyLauncher.Tests;

internal static class StartFailTests
{
    public static void Run(string data)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var ex = new InvalidOperationException("outer", new IOException($"no file {home}\\a.json"));
        foreach (var lang in new[] { "ru", "en" })
        {
            var t = ErrorText(ex, lang);
            T.True($"sf1 {lang}: the real reason is in the message, the Windows user is not", t.Contains("IOException: no file %USERPROFILE%\\a.json") && !t.Contains(home) && !t.Contains("{0}"));
            T.True($"sf2 {lang}: a long reason is cut, no reason does not break it", ErrorText(new Exception(new string('x', 5000)), lang).Length < 900 && ErrorText(null, lang).Contains('?'));
        }
        T.True("sf3 the English message has no Telegram and no Russian", !ErrorText(ex, "en").Contains("Telegram") && !ErrorText(ex, "en").Any(c => c is >= 'а' and <= 'я'));

        var n = 0;
        T.Is("sf4 the other launcher shows its window: this start ends quietly", WaitForOther(() => false, () => ++n > 3, 40, () => { }), Other.Window);
        n = 0;
        T.Is("sf5 the other launcher closes meanwhile: this one goes on", WaitForOther(() => ++n > 3, () => false, 40, () => { }), Other.Free);
        n = 0;
        T.Is("sf6 the other launcher never shows a window: the player is told", WaitForOther(() => false, () => false, 40, () => n++), Other.Hidden);
        T.Is("sf6 ...after the whole wait", n, 40);
        T.Is("sf7 no other launcher found by its name: nothing is claimed", WaitForOther(() => false, () => null, 40, () => { }), Other.Window);

        var app = File.ReadAllText(Path.Combine(BuildChoiceTests.RepoRoot(), "src", "FunkyLauncher", "App.xaml.cs"));
        T.True("sf8 watched from the constructor, before resources and windows", app.Contains("public App() => Services.StartFail.Watch();"));
        T.True("sf9 a second start asks StartFail before it ends", app.Contains("if (!Services.StartFail.Continue(_single)) { Environment.Exit(0); return; }"));
    }
}
