// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
namespace FunkyLauncher.Services;

/// <summary>28.11: extra items in the tray icon menu (e.g. "Cancel the shutdown" after the game). While there are any, the icon is shown.</summary>
public static class TrayItems
{
    private static readonly List<(string Id, string Text, Action Click)> Items = new();
    public static event Action? Changed;

    public static IReadOnlyList<(string Id, string Text, Action Click)> List { get { lock (Items) return Items.ToList(); } }

    public static void Add(string id, string text, Action click)
    {
        lock (Items) { Items.RemoveAll(i => i.Id == id); Items.Add((id, text, click)); }
        Changed?.Invoke();
    }

    public static void Remove(string id)
    {
        lock (Items) if (Items.RemoveAll(i => i.Id == id) == 0) return;
        Changed?.Invoke();
    }
}
