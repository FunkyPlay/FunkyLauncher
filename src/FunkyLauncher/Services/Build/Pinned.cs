// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO;
using System.Windows;
using System.Windows.Controls;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services.Build;

/// <summary>
/// №3 (free since 28.11, Funky) pinned backups with a note like "before the finale" — rotation never removes them;
/// №6 put back ONE save from a backup instead of the whole folder (the current saves are backed up first).
/// Not in the Nexus version.
/// </summary>
public static class Pinned
{
    private static StackPanel? _root;

    public static void Start()
    {
        if (AppConfig.NexusEdition) return;
        BackupService.Keep = IsPinned; // rotation of automatic backups skips the pinned ones
        BackupService.Created += (_, _, _) => Changed();
        BuildTools.Add("backups", "📌", () => Ui.T("Бэкапы", "Backups"),
            () => Ui.T("Закрепи нужный бэкап с заметкой — он не удалится сам. Верни одно сохранение, не трогая остальные.", "Pin a backup with a note — it is never removed by itself. Put back one save and leave the rest."),
            () => { var r = new StackPanel(); _root = r; Fill(r); return r; }, "saves");
    }

    public static List<PinnedBackup> Pins(string modlistId) =>
        BuildData.Current.Pinned.TryGetValue(modlistId, out var l) ? l : BuildData.Current.Pinned[modlistId] = new();

    public static bool IsPinned(string modlistId, string dir) =>
        BuildData.Current.Pinned.TryGetValue(modlistId, out var l) && l.Any(p => p.Name.Equals(Path.GetFileName(dir.TrimEnd('\\')), StringComparison.OrdinalIgnoreCase));

    private static PinnedBackup? Pin(string modlistId, string dir) =>
        BuildData.Current.Pinned.TryGetValue(modlistId, out var l) ? l.FirstOrDefault(p => p.Name.Equals(Path.GetFileName(dir.TrimEnd('\\')), StringComparison.OrdinalIgnoreCase)) : null;

    /// <summary>A backup was made or another modlist picked: the open panel shows it.</summary>
    public static void Changed() => Application.Current?.Dispatcher.BeginInvoke(() => { if (_root != null) Fill(_root); });

    /// <summary>Top-level entries of the backup = separate saves (a folder or a file each, depending on the game).</summary>
    public static List<FileSystemInfo> SavesIn(BackupInfo b)
    {
        var files = new DirectoryInfo(Path.Combine(b.Dir, "files"));
        if (!files.Exists) return new();
        return files.EnumerateFileSystemInfos().OrderByDescending(Date).ToList();
    }

    public static DateTime Date(FileSystemInfo f) =>
        f is DirectoryInfo d ? d.EnumerateFiles("*", SearchOption.AllDirectories).Select(x => x.LastWriteTime).DefaultIfEmpty(d.LastWriteTime).Max() : f.LastWriteTime;

    private static long Bytes(FileSystemInfo f) =>
        f is DirectoryInfo d ? d.EnumerateFiles("*", SearchOption.AllDirectories).Sum(x => x.Length) : ((FileInfo)f).Length;

    /// <summary>Copies one save back into the save folder: first a manual backup of the current saves.</summary>
    public static async Task RestoreOneAsync(ModlistInfo m, FileSystemInfo save)
    {
        var target = m.SaveFolder ?? throw new InvalidOperationException(Ui.T("Папка сохранений не найдена.", "Save folder not found."));
        await Heroes.SafetyBackupAsync(m); // the safety copy (manual backups are never rotated)
        await Task.Run(() => CopyOne(save, target));
    }

    /// <summary>The copy itself: a save folder or file into the save folder, replacing the one with the same name.</summary>
    public static void CopyOne(FileSystemInfo save, string target)
    {
        Directory.CreateDirectory(target);
        var dst = Path.Combine(target, save.Name);
        if (save is DirectoryInfo dir)
        {
            foreach (var f in dir.EnumerateFiles("*", SearchOption.AllDirectories))
            {
                var to = Path.Combine(dst, Path.GetRelativePath(dir.FullName, f.FullName));
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                if (File.Exists(to)) File.SetAttributes(to, FileAttributes.Normal);
                File.Copy(f.FullName, to, overwrite: true); // a copy, never a link: the game can't change the backup
                File.SetAttributes(to, FileAttributes.Normal);
            }
        }
        else
        {
            if (File.Exists(dst)) File.SetAttributes(dst, FileAttributes.Normal);
            File.Copy(save.FullName, dst, overwrite: true);
            File.SetAttributes(dst, FileAttributes.Normal);
        }
    }

    private static void Fill(StackPanel root)
    {
        root.Children.Clear();
        var m = BuildTools.Selected;
        if (m == null || Catalog.Find(m.Id) is not { } ml) { root.Children.Add(Ui.Text(Ui.T("Выбери установленную сборку в Библиотеке.", "Pick an installed modlist in Library."))); return; }
        root.Children.Add(Ui.Title(Ui.T("Бэкапы — ", "Backups — ") + m.Title));
        root.Children.Add(Ui.Text(Ui.T("📌 Закреплённый бэкап никогда не удаляется сам (например, «перед финалом»). «Вернуть одно» — вернуть одно сохранение, остальные не трогаются; текущие сохранения сначала копируются в бэкап.",
            "📌 A pinned backup is never removed automatically (e.g. \"before the finale\"). \"Put back one\" restores a single save and leaves the rest; your current saves are backed up first."), bottom: 8));
        List<BackupInfo> list;
        try { list = BackupService.List(BuildTools.Settings, ml); } catch { list = new(); }
        if (list.Count == 0) { root.Children.Add(Ui.Text(Ui.T("Бэкапов пока нет — они появятся после первого запуска через ИГРАТЬ.", "No backups yet — they appear after the first PLAY."))); return; }
        var shown = list.OrderByDescending(b => IsPinned(m.Id, b.Dir)).ThenByDescending(b => b.Date).Take(30).ToList();
        foreach (var b in shown) root.Children.Add(Row(root, m, b));
        if (list.Count > shown.Count)
            root.Children.Add(Ui.Text(Ui.T($"Показаны последние {shown.Count} из {list.Count}.", $"Showing {shown.Count} of {list.Count}."), 12));
    }

    private static string KindText(BackupKind kind) => kind switch
    {
        BackupKind.Manual => Ui.T("вручную", "manual"),
        BackupKind.BeforeRestore => Ui.T("перед возвратом", "before restore"),
        _ => Ui.T("авто", "auto"),
    };

    private static UIElement Row(StackPanel root, ModlistInfo m, BackupInfo b)
    {
        var box = new StackPanel();
        var pin = Pin(m.Id, b.Dir);
        var head = $"{(pin != null ? "📌 " : "")}{b.Date:dd.MM.yyyy HH:mm} · {KindText(b.Kind)} · " +
                   Ui.T($"сохранений: {b.Saves}", $"saves: {b.Saves}") + " · " + Ui.Size(b.TotalBytes);
        box.Children.Add(new TextBlock { Text = head, FontSize = 13.5, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        if (pin != null)
        {
            var note = new TextBox { Text = pin.Note, Width = 320, FontSize = 12.5, Margin = new Thickness(0, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, ToolTip = Ui.T("Заметка к бэкапу", "Backup note"), MaxLength = 80 };
            note.LostFocus += (_, _) => { pin.Note = note.Text.Trim(); BuildData.Save(); };
            box.Children.Add(note);
        }
        var saves = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 8, 0, 0) };
        box.Children.Add(Ui.Row(
            Ui.Button(pin != null ? Ui.T("Открепить", "Unpin") : Ui.T("📌 Закрепить", "📌 Pin"), () =>
            {
                var l = Pins(m.Id);
                if (pin != null) l.Remove(pin);
                else l.Add(new PinnedBackup { Name = Path.GetFileName(b.Dir.TrimEnd('\\')), Note = Ui.T("закреплён ", "pinned ") + DateTime.Now.ToString("dd.MM.yyyy") });
                BuildData.Save();
                BuildTools.Log($"pin {m.Id} {Path.GetFileName(b.Dir)}: {pin == null}");
                Fill(root);
            }, height: 30),
            Ui.Button(Ui.T("Вернуть одно…", "Put back one…"), () =>
            {
                if (saves.Visibility == Visibility.Visible) { saves.Visibility = Visibility.Collapsed; return; }
                FillSaves(saves, root, m, b);
                saves.Visibility = Visibility.Visible;
            }, height: 30)));
        box.Children.Add(saves);
        return Ui.Card(box);
    }

    private static void FillSaves(StackPanel saves, StackPanel root, ModlistInfo m, BackupInfo b)
    {
        saves.Children.Clear();
        var items = SavesIn(b);
        if (items.Count == 0) { saves.Children.Add(Ui.Text(Ui.T("В бэкапе нет файлов.", "The backup is empty."))); return; }
        foreach (var s in items.Take(40))
        {
            var line = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            var btn = Ui.Button(Ui.T("Вернуть", "Put back"), async () =>
            {
                if (Ui.GameRunning(m)) { Ui.Info(Ui.T("Сначала закрой игру.", "Close the game first.")); return; }
                if (!Ui.Ask(Ui.T($"Вернуть сохранение «{s.Name}» из бэкапа {b.Date:dd.MM.yyyy HH:mm}?\n\nСохранение с таким же именем будет заменено. Текущие сохранения сначала скопируются в бэкап «вручную».",
                                 $"Put back the save \"{s.Name}\" from the backup of {b.Date:dd.MM.yyyy HH:mm}?\n\nA save with the same name is replaced. Your current saves are backed up first (manual backup)."))) return;
                try
                {
                    await RestoreOneAsync(m, s);
                    BuildTools.Log($"put back one {m.Id}: {s.Name}");
                    BuildTools.Notify(Ui.T("Сохранение возвращено", "Save put back"), s.Name);
                    Fill(root);
                }
                catch (Exception ex) { Ui.Info(Ui.T("Не получилось: ", "Failed: ") + ex.Message); }
            }, height: 28);
            DockPanel.SetDock(btn, Dock.Right);
            line.Children.Add(btn);
            line.Children.Add(new TextBlock { Text = $"{s.Name}   ·   {Date(s):dd.MM.yyyy HH:mm}   ·   {Ui.Size(Bytes(s))}", FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            saves.Children.Add(line);
        }
    }
}

public sealed class PinnedBackup
{
    /// <summary>The backup folder name.</summary>
    public string Name { get; set; } = "";
    public string Note { get; set; } = "";
}
