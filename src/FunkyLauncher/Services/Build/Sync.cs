// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using FunkyLauncher.Core;
using Microsoft.Win32;

namespace FunkyLauncher.Services.Build;

/// <summary>
/// №36 (free since 27.11, Funky): launcher settings sync between PCs through a cloud folder — no server, no passwords.
/// The settings that mean the same on another PC (as in the move file) and the player's own profiles and presets lie as
/// one file in "&lt;cloud folder&gt;\FunkyLauncher Sync\settings.json"; the cloud app (OneDrive, Google Drive, Yandex Disk,
/// Dropbox) uploads it, another PC with the same cloud takes it at start. Paths, saves and modlist folders never travel.
/// Not in the Nexus version.
/// </summary>
public static class Sync
{
    public sealed record CloudFolder(string Name, string Path);

    private static bool Shots => Environment.GetCommandLineArgs().Any(a => a.Equals("--shots", StringComparison.OrdinalIgnoreCase));

    public static void Start()
    {
        if (AppConfig.NexusEdition) return;
        BuildTools.Add("sync", "⇄", () => Ui.T("Синхронизация между ПК", "Sync between PCs"),
            () => Ui.T("Настройки лаунчера, твои профили и пресеты: одинаковые на всех твоих ПК через папку облака.", "Launcher settings, your profiles and presets: the same on all your PCs through a cloud folder."),
            () => { var r = new StackPanel(); Fill(r); return r; }, "settings"); // 28.11: in Settings
        if (Shots) return; // --shots only draws the pages
        var t = new DispatcherTimer { Interval = TimeSpan.FromMinutes(15) };
        t.Tick += (_, _) => { try { Out(); } catch (Exception ex) { BuildTools.Log("sync out: " + ex.Message); } };
        t.Start();
        if (Application.Current is { } app)
        {
            app.Exit += (_, _) => { try { Out(); } catch { } };
            app.Dispatcher.BeginInvoke(() => { try { In(); } catch (Exception ex) { BuildTools.Log("sync in: " + ex.Message); } }, DispatcherPriority.ApplicationIdle);
        }
    }

    /// <summary>Cloud folders found on this PC.</summary>
    public static List<CloudFolder> Detect()
    {
        var list = new List<CloudFolder>();
        void Add(string name, string? path)
        {
            if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path) && !list.Any(x => string.Equals(x.Path, path, StringComparison.OrdinalIgnoreCase)))
                list.Add(new CloudFolder(name, path));
        }
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Add("OneDrive", Environment.GetEnvironmentVariable("OneDriveConsumer") ?? Environment.GetEnvironmentVariable("OneDrive"));
        try { using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\OneDrive"); Add("OneDrive", k?.GetValue("UserFolder") as string); } catch { }
        Add(Ui.T("Яндекс Диск", "Yandex Disk"), Path.Combine(home, "YandexDisk"));
        Add(Ui.T("Яндекс Диск", "Yandex Disk"), Path.Combine(home, "Яндекс.Диск"));
        Add("Dropbox", Path.Combine(home, "Dropbox"));
        foreach (var d in DriveInfo.GetDrives())
        {
            try
            {
                if (!d.IsReady || !(d.VolumeLabel?.Contains("Google Drive", StringComparison.OrdinalIgnoreCase) ?? false)) continue;
                foreach (var sub in new[] { "My Drive", "Мой диск" }) Add("Google Drive", Path.Combine(d.RootDirectory.FullName, sub));
            }
            catch { }
        }
        return list;
    }

    private static string? SyncFile => BuildData.Current.SyncFolder is { Length: > 0 } f ? Path.Combine(f, "FunkyLauncher Sync", "settings.json") : null;

    /// <summary>Writes this PC's settings to the cloud folder when they changed.</summary>
    public static void Out()
    {
        var d = BuildData.Current;
        if (!d.SyncOn || SyncFile is not { } file || !Directory.Exists(d.SyncFolder)) return;
        var body = new JsonObject { ["settings"] = MoveFile.PortableSettings(), ["tools"] = MoveFile.PortableTools() };
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(body.ToJsonString())));
        if (hash == d.SyncHash && File.Exists(file)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        body["kind"] = "funky-sync";
        body["pc"] = Environment.MachineName;
        body["date"] = DateTime.UtcNow.ToString("o");
        File.WriteAllText(file + ".tmp", body.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        File.Move(file + ".tmp", file, overwrite: true);
        d.SyncHash = hash; d.SyncApplied = DateTime.UtcNow; BuildData.Save();
        BuildTools.Log("sync out");
    }

    /// <summary>Settings written by ANOTHER PC after our last sync are applied here; true when something was taken.</summary>
    public static bool In()
    {
        var d = BuildData.Current;
        if (!d.SyncOn || SyncFile is not { } file || !File.Exists(file)) return false;
        var o = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
        if (o["kind"]?.GetValue<string>() is { } k && k != "funky-sync") return false;
        var pc = o["pc"]?.GetValue<string>() ?? "";
        var date = DateTime.TryParse(o["date"]?.GetValue<string>(), null, System.Globalization.DateTimeStyles.RoundtripKind, out var dt) ? dt.ToUniversalTime() : DateTime.MinValue;
        if (pc == Environment.MachineName || date <= (d.SyncApplied ?? DateTime.MinValue)) return false;
        if (o["settings"] is JsonObject so) MoveFile.ApplySettings(so);
        if (o["tools"] is JsonObject to) MoveFile.ApplyTools(to);
        d.SyncApplied = date; BuildData.Save();
        Looks.Apply(BuildTools.Settings);
        BuildTools.Log("sync in from " + pc);
        try { BuildTools.Notify(Ui.T("Настройки синхронизированы", "Settings synced"), Ui.T("Взяты с ПК ", "Taken from PC ") + pc); } catch { }
        BuildTools.RefreshUi();
        return true;
    }

    private static void Fill(StackPanel root)
    {
        root.Children.Clear();
        var d = BuildData.Current;
        root.Children.Add(Ui.Text(Ui.T("Пути, сохранения и папки сборок у каждого ПК свои. Сервера нет: файл загружает само приложение облака.",
            "Paths, saves and modlist folders stay on each PC. There is no server: the cloud app uploads the file."), bottom: 8));
        // iOS style (Design 11.12): the switch on the right of its row, as the other switches in Settings
        var on = new CheckBox { Content = new TextBlock { Text = Ui.T("Синхронизировать настройки", "Sync settings"), FontSize = 13, TextWrapping = TextWrapping.Wrap },
            IsChecked = d.SyncOn, Style = Application.Current?.TryFindResource("SwitchRowApp") as Style };
        root.Children.Add(on);
        var folderText = Ui.Text(Ui.T("Папка: ", "Folder: ") + (d.SyncFolder.Length > 0 ? Ui.ShownPath(d.SyncFolder) : Ui.T("не выбрана", "not picked")), top: 6);
        root.Children.Add(folderText);
        var status = Ui.Text(d.SyncApplied is DateTime a ? Ui.T("Последняя синхронизация: ", "Last sync: ") + a.ToLocalTime().ToString("dd.MM.yyyy HH:mm") : "", 12.5, Ui.Cyan, top: 4);
        Button? now = null;
        // Advisor 11.12: "Sync now" is grey and off until sync is on and a folder is picked
        void CanSync() { if (now != null) now.IsEnabled = d.SyncOn && d.SyncFolder.Length > 0; }
        void Pick(string f) { d.SyncFolder = f; BuildData.Save(); folderText.Text = Ui.T("Папка: ", "Folder: ") + Ui.ShownPath(f); CanSync(); }
        var found = Detect();
        on.Click += (_, _) =>
        {
            d.SyncOn = on.IsChecked == true;
            if (d.SyncOn && d.SyncFolder.Length == 0 && found.Count > 0) Pick(found[0].Path);
            BuildData.Save();
            BuildTools.Log("sync: " + d.SyncOn);
            CanSync();
        };
        var row = Ui.Row(Ui.Button(Ui.T("Выбрать папку облака…", "Pick a cloud folder…"), () =>
        {
            var dlg = new OpenFolderDialog();
            if (dlg.ShowDialog() == true) Pick(dlg.FolderName);
        }, height: 30));
        foreach (var c in found.Take(3))
            row.Children.Add(Ui.Button(c.Name, () => Pick(c.Path), height: 30));
        row.Children.Add(now = Ui.Button(Ui.T("Синхронизировать сейчас", "Sync now"), () =>
        {
            try
            {
                if (!d.SyncOn || d.SyncFolder.Length == 0) { status.Text = Ui.T("Включи синхронизацию и выбери папку.", "Turn sync on and pick a folder."); return; }
                var got = In();
                d.SyncHash = ""; Out();
                status.Text = (got ? Ui.T("Взяты настройки другого ПК. ", "Took another PC's settings. ") : "") + Ui.T("Настройки этого ПК записаны: ", "This PC's settings written: ") + DateTime.Now.ToString("HH:mm");
            }
            catch (Exception ex) { status.Text = Ui.T("Не получилось: ", "Failed: ") + ex.Message; }
        }, height: 30)); // Design 11.12: no pink main button in Settings, a glass one
        CanSync();
        root.Children.Add(row);
        root.Children.Add(status);
        if (found.Count == 0) root.Children.Add(Ui.Text(Ui.T("Облако на этом ПК не найдено: выбери любую папку, которую твоё облако загружает.", "No cloud found on this PC: pick any folder your cloud app uploads."), 12, top: 6));
    }
}
