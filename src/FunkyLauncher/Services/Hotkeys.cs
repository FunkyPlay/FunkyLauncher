// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Runtime.InteropServices;

namespace FunkyLauncher.Services;

/// <summary>
/// 28.11: the player's own global hotkeys (Tools → My saves → Hotkeys). Keys asked for before the main window exists are
/// registered when it appears (MainWindow calls Attach and passes WM_HOTKEY to Pressed).
/// </summary>
public static class Hotkeys
{
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr h, int id);

    private const int FirstId = 0xF100;
    private static IntPtr _hwnd;
    private static readonly Dictionary<string, (int Id, uint Mods, uint Vk, Action Run)> Keys = new();

    public static void Attach(IntPtr hwnd)
    {
        _hwnd = hwnd;
        foreach (var (name, k) in Keys.ToList())
            if (!RegisterHotKey(_hwnd, k.Id, k.Mods | 0x4000, k.Vk)) { Keys.Remove(name); AppLog.Write($"hotkey {name}: taken by another program"); }
    }

    /// <summary>Registers (or replaces) a key; false = another program owns it.</summary>
    public static bool Set(string name, uint mods, uint vk, Action run)
    {
        Remove(name);
        var id = FirstId + Math.Abs(name.GetHashCode() % 0x400);
        while (Keys.Values.Any(k => k.Id == id)) id++;
        if (_hwnd != IntPtr.Zero && !RegisterHotKey(_hwnd, id, mods | 0x4000, vk)) return false; // 0x4000 = no repeat
        Keys[name] = (id, mods, vk, run);
        return true;
    }

    public static void Remove(string name)
    {
        if (!Keys.Remove(name, out var k)) return;
        if (_hwnd != IntPtr.Zero) UnregisterHotKey(_hwnd, k.Id);
    }

    /// <summary>WM_HOTKEY: true when the id is one of ours.</summary>
    public static bool Pressed(int id)
    {
        foreach (var (name, k) in Keys)
            if (k.Id == id)
            {
                try { k.Run(); } catch (Exception ex) { AppLog.Write($"hotkey {name}: {ex.Message}"); }
                return true;
            }
        return false;
    }
}
