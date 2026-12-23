// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO;
using System.IO.Compression;
using System.Windows;
using System.Windows.Controls;
using FunkyLauncher.Core;
using Microsoft.Win32;

namespace FunkyLauncher.Services.Build;

/// <summary>
/// Cloud save copy without any cloud API: every save backup is zipped into the local folder of
/// a cloud app (OneDrive, Google Drive, Yandex Disk, Dropbox) — that app uploads it. Only files in our own
/// "FunkyLauncher Backups" sub-folder are ever created or pruned. Not in the Nexus version.
/// </summary>
public static class CloudSaves
{
    public const string SubFolder = "FunkyLauncher Backups";

    public static void Start()
    {
        if (AppConfig.NexusEdition) return;
        BackupService.Created += (_, title, dir) => Task.Run(() => Copy(title, dir)); // never slows down PLAY
        BuildTools.Add("cloud", "☁", () => Ui.T("Облако", "Cloud"),
            () => Ui.T("Каждый бэкап сохранений архивом в папку облака: переустановил Windows или сменил ПК, сохранения целы.", "Every save backup goes as an archive into a cloud folder: a reinstalled Windows or a new PC, your saves survive."),
            () => { var r = new StackPanel(); Fill(r); return r; }, "saves");
        // the copy is on, but its folder is gone (cloud app removed, disk letter changed): say so once at start
        if (FolderMissing && !FunkyLauncher.Core.DevShots.On)
            Application.Current?.Dispatcher.BeginInvoke(() => { try { BuildTools.Notify("Funky Launcher", Ui.T($"Папка облака не найдена: {BuildData.Current.CloudFolder}. Копии сохранений в облако не идут. Выбери папку: Библиотека → сборка → «Сохранения» → «Облако».", $"The cloud folder isn't found: {BuildData.Current.CloudFolder}. Save copies don't go to the cloud. Pick a folder: Library → the modlist → \"Saves\" → \"Cloud\".")); } catch { } });
    }

    public static bool FolderMissing => BuildData.Current.CloudOn && BuildData.Current.CloudFolder.Length > 0 && !Directory.Exists(BuildData.Current.CloudFolder);

    private static string Safe(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return name.Trim().Length > 0 ? name.Trim() : "modlist";
    }

    /// <summary>Zips one save backup into the cloud folder and keeps the newest N there.</summary>
    public static void Copy(string modlistTitle, string backupDir)
    {
        var d = BuildData.Current;
        if (!d.CloudOn || string.IsNullOrWhiteSpace(d.CloudFolder) || !Directory.Exists(d.CloudFolder)) return;
        var files = Path.Combine(backupDir, "files");
        if (!Directory.Exists(files)) return;
        try
        {
            var target = Path.Combine(d.CloudFolder, SubFolder, Safe(modlistTitle));
            SafeFile.CreateDir(target);
            var zip = Path.Combine(target, Path.GetFileName(backupDir.TrimEnd('\\')) + ".zip");
            var tmp = zip + ".part";
            if (File.Exists(tmp)) SafeFile.Delete(tmp);
            SafeFile.Guard(tmp); ZipFile.CreateFromDirectory(files, tmp, CompressionLevel.Fastest, includeBaseDirectory: false);
            SafeFile.Move(tmp, zip, overwrite: true); // the cloud app sees only a finished archive
            foreach (var old in new DirectoryInfo(target).GetFiles("*.zip").OrderByDescending(f => f.LastWriteTimeUtc).Skip(Math.Max(1, d.CloudKeep)))
                SafeFile.Delete(old.FullName); // our own old archives only
            lock (d) { d.CloudLast = DateTime.Now; d.CloudLastFile = zip; d.CloudError = ""; }
            BuildTools.Log("cloud copy " + zip);
        }
        catch (Exception ex) { lock (d) d.CloudError = ex.Message; BuildTools.Log("cloud copy: " + ex.Message); }
        BuildData.Save();
    }

    /// <summary>The cloud copies of a modlist, newest first (on a new PC the cloud app has already downloaded them).</summary>
    public static List<FileInfo> Copies(string modlistTitle, IEnumerable<string>? formerTitles = null)
    {
        var d = BuildData.Current;
        if (string.IsNullOrWhiteSpace(d.CloudFolder)) return new();
        // a renamed modlist (Neon Nights 2.51 → Runner Nights): the copies under its old name are its own too
        var dirs = (formerTitles ?? Array.Empty<string>()).Prepend(modlistTitle).Select(t => new DirectoryInfo(Path.Combine(d.CloudFolder, SubFolder, Safe(t))));
        try { return dirs.Where(x => x.Exists).SelectMany(x => x.GetFiles("*.zip")).OrderByDescending(f => f.LastWriteTimeUtc).ToList(); }
        catch { return new(); }
    }

    /// <summary>
    /// Puts a cloud copy back: the archive is unpacked into a temporary backup folder and restored the launcher's own way —
    /// it first backs up the saves that are there now, so nothing is lost.
    /// </summary>
    public static async Task RestoreAsync(Modlist m, string zip)
    {
        var tmp = Path.Combine(Path.GetTempPath(), "FunkyLauncher-cloud-restore", Path.GetFileNameWithoutExtension(zip));
        try
        {
            if (Directory.Exists(tmp)) SafeFile.DeleteDir(tmp, true); // our own temporary folder
            await Task.Run(() => { SafeFile.Guard(Path.Combine(tmp, "files", "x")); ZipFile.ExtractToDirectory(zip, Path.Combine(tmp, "files")); });
            await BackupService.RestoreAsync(BuildTools.Settings, m, new BackupInfo { Dir = tmp }, CancellationToken.None);
        }
        finally { try { if (Directory.Exists(tmp)) SafeFile.DeleteDir(tmp, true); } catch { } }
    }

    private static void Fill(StackPanel root)
    {
        root.Children.Clear();
        var d = BuildData.Current;
        root.Children.Add(Ui.Text(Ui.T("Каждый бэкап сохранений сразу копируется архивом в папку облака на этом ПК: программа облака сама загрузит его в интернет. Без паролей от облака: лаунчер их не знает.",
            "Every save backup is copied as an archive into a cloud folder on this PC: the cloud app uploads it. No cloud passwords: the launcher never sees them."), bottom: 8));
        var status = Ui.Text("", 12.5, Ui.Cyan, top: 8);
        void ShowStatus() => status.Text = !d.CloudOn ? Ui.T("Выключено.", "Off.")
            : d.CloudFolder.Length == 0 ? Ui.T("Выбери папку облака.", "Pick a cloud folder.")
            : d.CloudError.Length > 0 ? Ui.T("Ошибка последней копии: ", "Last copy failed: ") + d.CloudError
            : d.CloudLast is DateTime t ? Ui.T($"Последняя копия: {t:dd.MM.yyyy HH:mm} → {d.CloudLastFile}", $"Last copy: {t:dd.MM.yyyy HH:mm} → {d.CloudLastFile}")
            : Ui.T($"Готово. Копия появится в «{Path.Combine(d.CloudFolder, SubFolder)}» после следующего бэкапа.", $"Ready. A copy appears in \"{Path.Combine(d.CloudFolder, SubFolder)}\" after the next backup.");

        var found = Sync.Detect();
        var enable = new CheckBox { Content = Ui.T("Копировать бэкапы сохранений в облако", "Copy save backups to the cloud"), IsChecked = d.CloudOn };
        enable.Click += (_, _) => { d.CloudOn = enable.IsChecked == true; if (d.CloudOn && d.CloudFolder.Length == 0 && found.Count > 0) d.CloudFolder = found[0].Path; BuildData.Save(); BuildTools.Log("cloud: " + d.CloudOn); Fill(root); };
        root.Children.Add(enable);
        root.Children.Add(Ui.Text(Ui.T("Папка: ", "Folder: ") + (d.CloudFolder.Length > 0 ? d.CloudFolder : Ui.T("не выбрана", "not picked")), 12.5, top: 4));
        var row = Ui.Row();
        foreach (var c in found.Take(3))
            row.Children.Add(Ui.Button((string.Equals(c.Path, d.CloudFolder, StringComparison.OrdinalIgnoreCase) ? "✓ " : "") + c.Name, () => { d.CloudFolder = c.Path; BuildData.Save(); Fill(root); }, height: 30));
        row.Children.Add(Ui.Button(Ui.T("Другая папка…", "Another folder…"), () =>
        {
            var dlg = new OpenFolderDialog();
            if (dlg.ShowDialog() == true) { d.CloudFolder = dlg.FolderName; BuildData.Save(); Fill(root); }
        }, height: 30));
        root.Children.Add(row);
        if (found.Count == 0) root.Children.Add(Ui.Text(Ui.T("Облако на этом ПК не найдено: выбери любую папку, которую твоё облако загружает.", "No cloud found on this PC: pick any folder your cloud app uploads."), 12, top: 4));
        var keep = Ui.Row(Ui.Text(Ui.T("Хранить в облаке последних:", "Keep in the cloud:"), 13, top: 6));
        ((TextBlock)keep.Children[0]).Margin = new Thickness(0, 6, 10, 0);
        foreach (var k in new[] { 3, 5, 10, 20 })
            keep.Children.Add(Ui.Button((d.CloudKeep == k ? "✓ " : "") + k, () => { d.CloudKeep = k; BuildData.Save(); Fill(root); }, primary: d.CloudKeep == k, height: 30));
        root.Children.Add(keep);
        root.Children.Add(status);
        ShowStatus();

        // a new PC or a reinstalled Windows: pick the same cloud folder, then put a copy back
        root.Children.Add(new Border { Height = 16 });
        var m = BuildTools.Selected;
        root.Children.Add(Ui.Title(Ui.T("Вернуть сохранения из облака", "Put saves back from the cloud")));
        if (m == null || Catalog.Find(m.Id) is not { } ml) { root.Children.Add(Ui.Text(Ui.T("Выбери установленную сборку в Библиотеке.", "Pick an installed modlist in Library."))); return; }
        var copies = Copies(m.Title, ml.FormerTitles);
        if (copies.Count == 0) { root.Children.Add(Ui.Text(Ui.T($"В облаке нет копий «{m.Name}».", $"No cloud copies of \"{m.Name}\"."))); return; }
        root.Children.Add(Ui.Text(Ui.T("Текущие сохранения сначала уйдут в обычный бэкап: ничего не потеряется.", "The current saves go to a normal backup first: nothing is lost."), 12.5, bottom: 6));
        var back = Ui.Text("", 12.5, Ui.Cyan, top: 4);
        foreach (var f in copies.Take(5))
        {
            var file = f;
            var line = Ui.Row(Ui.Text($"{file.LastWriteTime:dd.MM.yyyy HH:mm}  ·  {Ui.Size(file.Length)}", 13, Ui.TextBrush));
            ((TextBlock)line.Children[0]).Width = 220; ((TextBlock)line.Children[0]).VerticalAlignment = VerticalAlignment.Center;
            line.Children.Add(Ui.Button(Ui.T("Вернуть", "Put back"), async () =>
            {
                if (Ui.GameRunning(m)) { back.Text = Ui.T("Сначала закрой игру.", "Close the game first."); return; }
                if (!Ui.Ask(Ui.T($"Вернуть сохранения «{m.Name}» из облака ({file.LastWriteTime:dd.MM.yyyy HH:mm})?", $"Put back the saves of \"{m.Name}\" from the cloud ({file.LastWriteTime:dd.MM.yyyy HH:mm})?"))) return;
                try { await RestoreAsync(ml, file.FullName); back.Text = Ui.T("Сохранения возвращены из облака.", "Saves are back from the cloud."); }
                catch (Exception ex) { back.Text = Ui.T("Не получилось: ", "Failed: ") + ex.Message; }
            }, height: 28));
            root.Children.Add(line);
        }
        root.Children.Add(back);
    }
}
