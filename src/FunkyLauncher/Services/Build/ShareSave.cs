// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services.Build;

/// <summary>
/// №40 a save for a friend in one file (.funkysave = a zip of the save's own files + a small description).
/// Opening one: the friend's current saves are backed up first, then the save goes into the save folder of the same
/// modlist (a folder save gets a free number, so nothing of the friend's own is overwritten). Free since 28.11 (Funky);
/// not in the Nexus version.
/// </summary>
public static partial class ShareSave
{
    private const string Ext = ".funkysave";

    public static void Start()
    {
        if (AppConfig.NexusEdition) return;
        BuildTools.Add("share", "⇪", () => Ui.T("Сохранение другу", "A save for a friend"),
            () => Ui.T("Одно сохранение — одним файлом: отправь другу, он откроет его в своём лаунчере.", "One save in one file: send it to a friend, they open it in their launcher."),
            () => { var r = new StackPanel(); Fill(r); return r; }, "saves");
    }

    public sealed record Info(string Modlist, string Title, string Version, string Game, string Hero, int Level, string Location, DateTime Date);

    /// <summary>Packs one save; returns the file.</summary>
    public static string Export(ModlistInfo m, SaveCard save, string file)
    {
        if (File.Exists(file)) File.Delete(file); // the player chose to replace it in the save dialog
        using var z = ZipFile.Open(file, ZipArchiveMode.Create);
        foreach (var part in save.Parts)
        {
            if (Directory.Exists(part))
                foreach (var f in Directory.EnumerateFiles(part, "*", SearchOption.AllDirectories))
                    Add(z, f, "save/" + Path.GetFileName(part) + "/" + Path.GetRelativePath(part, f).Replace('\\', '/'));
            else if (File.Exists(part)) Add(z, part, "save/" + Path.GetFileName(part));
        }
        var info = new Info(m.Id, m.Title, m.Version ?? "", m.Game, save.Hero, save.Level, save.Location, save.Date);
        using (var w = new StreamWriter(z.CreateEntry("funky-save.json").Open())) w.Write(JsonSerializer.Serialize(info));
        BuildTools.Log($"save shared {m.Id}: {save.Name}");
        return file;
    }

    private static void Add(ZipArchive z, string file, string entry)
    {
        using var src = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var dst = z.CreateEntry(entry, CompressionLevel.Optimal).Open();
        src.CopyTo(dst);
    }

    public static Info Read(string file)
    {
        using var z = ZipFile.OpenRead(file);
        var e = z.GetEntry("funky-save.json") ?? throw new InvalidOperationException(Ui.T("Это не файл сохранения Funky.", "This is not a Funky save file."));
        using var s = e.Open();
        return JsonSerializer.Deserialize<Info>(s) ?? throw new InvalidOperationException("funky-save.json");
    }

    [GeneratedRegex(@"^(.*?)(\d+)$")]
    private static partial Regex Numbered();

    /// <summary>A folder name that is free in the save folder (ManualSave-12 → ManualSave-13…).</summary>
    private static string FreeFolder(string saves, string name)
    {
        if (!Directory.Exists(Path.Combine(saves, name))) return name;
        var mm = Numbered().Match(name);
        if (mm.Success)
        {
            var prefix = mm.Groups[1].Value;
            var max = Directory.GetDirectories(saves).Select(Path.GetFileName).OfType<string>()
                .Select(n => Numbered().Match(n)).Where(x => x.Success && x.Groups[1].Value == prefix)
                .Select(x => long.TryParse(x.Groups[2].Value, out var v) ? v : 0).DefaultIfEmpty(0).Max();
            return prefix + (max + 1);
        }
        for (var i = 2; ; i++) if (!Directory.Exists(Path.Combine(saves, $"{name}-{i}"))) return $"{name}-{i}";
    }

    /// <summary>Puts a shared save into the modlist's save folder; returns what it is called there.</summary>
    public static async Task<string> ImportAsync(ModlistInfo m, string file)
    {
        var saves = m.SaveFolder ?? throw new InvalidOperationException(Ui.T("Папка сохранений не найдена.", "Save folder not found."));
        if (Ui.GameRunning(m)) throw new InvalidOperationException(Ui.T("Сначала закрой игру.", "Close the game first."));
        await Heroes.SafetyBackupAsync(m); // the friend's own saves first
        return await Task.Run(() =>
        {
            Directory.CreateDirectory(saves);
            var root = Path.GetFullPath(saves).TrimEnd('\\') + "\\";
            using var z = ZipFile.OpenRead(file);
            var entries = z.Entries.Where(e => e.FullName.StartsWith("save/", StringComparison.Ordinal) && e.Name.Length > 0).ToList();
            var tops = entries.Select(e => e.FullName[5..].Split('/')[0]).Distinct().ToList();
            var rename = new Dictionary<string, string>();
            foreach (var t in tops)
                rename[t] = entries.Any(e => e.FullName[5..].Contains('/') && e.FullName[5..].Split('/')[0] == t) ? FreeFolder(saves, t) : t;
            foreach (var e in entries)
            {
                var rel = e.FullName[5..].Split('/');
                rel[0] = rename[rel[0]];
                var to = Path.GetFullPath(Path.Combine(saves, Path.Combine(rel)));
                if (!to.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue; // never outside the save folder
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                if (File.Exists(to)) File.SetAttributes(to, FileAttributes.Normal);
                e.ExtractToFile(to, overwrite: true); // files: the same name means the same save; the backup above has the old one
            }
            BuildTools.Log($"save imported {m.Id}: {string.Join(", ", rename.Values)}");
            return string.Join(", ", rename.Values);
        });
    }

    // ---------- panel ----------

    private static void Fill(StackPanel root)
    {
        root.Children.Clear();
        root.Children.Add(Ui.Text(Ui.T("Поделиться прохождением: выбери сохранение — получишь один файл .funkysave. Друг открывает его здесь же, кнопкой «Открыть файл от друга». Сохранение со сборкой модов работает у друга только с той же сборкой.",
            "Share a playthrough: pick a save and get one .funkysave file. Your friend opens it right here with \"Open a file from a friend\". A save from a modlist only works with the same modlist."), bottom: 8));
        var status = Ui.Text("", 12.5, Ui.Cyan, top: 6);
        root.Children.Add(Ui.Row(Ui.Button(Ui.T("Открыть файл от друга…", "Open a file from a friend…"), async () =>
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Filter = Ui.T("Сохранение Funky", "Funky save") + $"|*{Ext}" };
            if (dlg.ShowDialog() != true) return;
            try
            {
                var info = Read(dlg.FileName);
                var list = BuildTools.Modlists();
                var m = list.FirstOrDefault(x => x.Id == info.Modlist) ?? list.FirstOrDefault(x => x.Game == info.Game);
                if (m == null) { status.Text = Ui.T($"Нужна сборка «{info.Title}» — её нет на этом ПК.", $"You need the \"{info.Title}\" modlist — it isn't on this PC."); return; }
                var warn = m.Id != info.Modlist ? Ui.T($"\n\n⚠ Сохранение из сборки «{info.Title}», а у тебя «{m.Title}» — может не загрузиться.", $"\n\n⚠ The save is from \"{info.Title}\", you have \"{m.Title}\" — it may not load.")
                    : (info.Version.Length > 0 && m.Version != null && info.Version != m.Version) ? Ui.T($"\n\n⚠ У друга версия сборки {info.Version}, у тебя {m.Version}.", $"\n\n⚠ Your friend's modlist version is {info.Version}, yours is {m.Version}.") : "";
                var who = info.Hero.Length > 0 ? $"{info.Hero}" + (info.Level > 0 ? Ui.T($", ур. {info.Level}", $", lvl {info.Level}") : "") + " · " : "";
                if (!Ui.Ask(Ui.T($"Добавить сохранение в «{m.Title}»?\n{who}{info.Date:dd.MM.yyyy HH:mm}\n\nТвои сохранения сначала скопируются в бэкап, свои не заменятся.{warn}",
                                 $"Add the save to \"{m.Title}\"?\n{who}{info.Date:dd.MM.yyyy HH:mm}\n\nYour saves are backed up first; none of yours are replaced.{warn}"))) return;
                status.Text = Ui.T("Добавляю…", "Adding…");
                var name = await ImportAsync(m, dlg.FileName);
                status.Text = Ui.T($"Готово: «{name}» — загрузи его в игре.", $"Done: \"{name}\" — load it in the game.");
            }
            catch (Exception ex) { status.Text = ex.Message; }
        }, primary: true, height: 30)));
        root.Children.Add(status);

        var m0 = BuildTools.Selected;
        root.Children.Add(new Border { Height = 12 });
        root.Children.Add(Ui.Title(Ui.T("Отправить своё", "Share yours") + (m0 == null ? "" : " — " + m0.Title)));
        if (m0 == null) { root.Children.Add(Ui.Text(Ui.T("Выбери установленную сборку в Библиотеке.", "Pick an installed modlist in Library."))); return; }
        var cards = SaveReader.List(m0.SaveFolder).Where(c => c.Broken == null).Take(12).ToList();
        if (cards.Count == 0) { root.Children.Add(Ui.Text(Ui.T("Сохранений пока нет.", "No saves yet."))); return; }
        foreach (var c in cards)
        {
            var title = $"{c.Date:dd.MM HH:mm}" + (c.Hero.Length > 0 ? " · " + c.Hero : "") + (c.Level > 0 ? Ui.T($" · ур. {c.Level}", $" · lvl {c.Level}") : "") + (c.Location.Length > 0 ? " · " + c.Location : "");
            var b = Ui.Button("⇪  " + title, () =>
            {
                var name = (c.Hero.Length > 0 ? c.Hero : c.Name) + " — " + m0.Title + $" {c.Date:yyyy-MM-dd}";
                foreach (var ch in Path.GetInvalidFileNameChars()) name = name.Replace(ch, '_');
                var dlg = new Microsoft.Win32.SaveFileDialog { FileName = name + Ext, Filter = Ui.T("Сохранение Funky", "Funky save") + $"|*{Ext}",
                    InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) };
                if (dlg.ShowDialog() != true) return;
                try { Export(m0, c, dlg.FileName); status.Text = Ui.T("Готово: ", "Done: ") + dlg.FileName; System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{dlg.FileName}\""); }
                catch (Exception ex) { status.Text = ex.Message; }
            }, height: 28);
            b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(0, 0, 0, 4); b.FontSize = 12.5;
            root.Children.Add(b);
        }
    }
}
