// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services.Build;

/// <summary>
/// №9 own modlist profiles without opening Mod Organizer: "Full", "Light for a laptop", "Without 18+" or any.
/// A profile is kept as "the modlist's profile minus these mods" and its MO2 folder is built again from
/// the modlist's own profile every time — so it survives modlist updates and keeps our fixes. PLAY uses the picked one.
/// </summary>
public static class Profiles
{
    public const string Prefix = "Funky - ";

    // the ready sets are named in the language the launcher had when they were made; the folder keeps that name,
    // the screen shows it in the current language
    private static readonly (string Ru, string En)[] ReadyNames = { ("Слабый ПК", "Weak PC"), ("Для стрима", "For streaming"), ("Красота", "Beauty") };

    /// <summary>A profile's name as shown: a ready set's name in the current language, the player's own name as typed.</summary>
    public static string Shown(string name)
    {
        foreach (var (ru, en) in ReadyNames)
            if (name.Equals(ru, StringComparison.OrdinalIgnoreCase) || name.Equals(en, StringComparison.OrdinalIgnoreCase)) return Ui.T(ru, en);
        return name;
    }

    /// <summary>
    /// (Fallout 4 test, checked on a copy of MO2 2.5.2): Mod Organizer crashes at start, before its log, when the
    /// profile in "-p" has Russian letters ("Слабый ПК", "Красота", any name typed in Russian); "+", brackets and " - "
    /// are fine. So the MO2 folder is always Latin: a ready set by its English name, other letters transliterated.
    /// The screen still shows the name as the player typed it.
    /// </summary>
    public static string Folder(string name)
    {
        foreach (var (ru, en) in ReadyNames)
            if (name.Equals(ru, StringComparison.OrdinalIgnoreCase) || name.Equals(en, StringComparison.OrdinalIgnoreCase)) return Prefix + en;
        var sb = new StringBuilder();
        foreach (var c in name)
        {
            if (c < 128) { sb.Append(c); continue; }
            var lower = char.ToLowerInvariant(c);
            var i = Cyr.IndexOf(lower);
            if (i < 0) continue; // other scripts: dropped (a name of only those gets a number below)
            var t = Lat[i];
            if (t.Length > 0 && c != lower) t = char.ToUpperInvariant(t[0]) + t[1..];
            sb.Append(t);
        }
        var s = sb.ToString().Trim();
        if (s.Length == 0)
        {
            uint h = 2166136261; // FNV-1a: the same name always gets the same folder
            foreach (var c in name) { h ^= c; h *= 16777619; }
            s = "Profile " + (h % 1000000).ToString("D6");
        }
        return Prefix + s;
    }

    private const string Cyr = "абвгдеёжзийклмнопрстуфхцчшщъыьэюяіїєґ";
    private static readonly string[] Lat = { "a", "b", "v", "g", "d", "e", "e", "zh", "z", "i", "y", "k", "l", "m", "n", "o", "p", "r", "s", "t", "u", "f", "kh", "ts", "ch", "sh", "shch", "", "y", "", "e", "yu", "ya", "i", "yi", "ye", "g" };

    /// <summary>
    /// profiles made before 0.1.30 have their folder in Russian; it is renamed to the
    /// Latin one with everything inside (settings, mod order, saves). Nothing is deleted: when the Latin folder is
    /// already there, the old one is left as it is.
    /// </summary>
    public static void MoveOld(string installDir, string id)
    {
        if (!BuildData.Current.Profiles.TryGetValue(id, out var own)) return;
        foreach (var p in own)
        {
            var old = Path.Combine(installDir, "profiles", Prefix + p.Name);
            var neu = Path.Combine(installDir, "profiles", Folder(p.Name));
            if (string.Equals(old, neu, StringComparison.OrdinalIgnoreCase) || !Directory.Exists(old)) continue;
            try
            {
                if (Directory.Exists(neu)) { BuildTools.Log($"profile {id}/{p.Name}: both folders exist, the old one kept"); continue; }
                SafeFile.MoveDir(old, neu);
                BuildTools.Log($"profile {id}/{p.Name}: folder renamed to {Path.GetFileName(neu)}");
            }
            catch (Exception ex) { BuildTools.Log($"profile {id}/{p.Name}: rename failed: {ex.Message}"); }
        }
    }

    public static void Start()
    {
        try { foreach (var m in BuildTools.Modlists()) MoveOld(m.InstallDir, m.Id); } catch (Exception ex) { BuildTools.Log("profile folders: " + ex.Message); }
        // the launcher puts its fixes into the modlist's profile right before PLAY: the picked profile gets them too
        BuildTools.GameStarting += m =>
        {
            if (BuildData.Current.ActiveProfile.TryGetValue(m.Id, out var a) && Own(m.Id).FirstOrDefault(p => p.Name == a) is { } p)
                try { Build(m, p); } catch (Exception ex) { BuildTools.Log("profile before play: " + ex.Message); }
        };
        Settings.Installed += (s, ml, _, _) =>
        {
            if (ml.Installer == "gta") return;
            var m = ModlistInfo.Of(s, ml);
            foreach (var p in Own(m.Id)) try { Build(m, p); } catch (Exception ex) { BuildTools.Log("profile rebuild: " + ex.Message); }
        };
        BuildTools.Add("profiles", "☰", () => Ui.T("Мои профили сборки", "My modlist profiles"),
            () => Ui.T("Сохраняй, какие моды у тебя включены, и переключайся между своими профилями.", "Save which mods you have on and switch between your profiles."),
            () => { var r = new StackPanel(); Fill(r); return r; });
    }

    /// <summary>The MO2 profile PLAY starts (null = the modlist's own), only when its folder is there.</summary>
    public static string? PlayProfile(Settings s, Modlist ml)
    {
        if (!BuildData.Current.ActiveProfile.TryGetValue(ml.Id, out var p) || p.Length == 0) return null;
        MoveOld(s.InstallDir(ml), ml.Id);
        return Directory.Exists(Path.Combine(s.InstallDir(ml), "profiles", Folder(p))) ? Folder(p) : null;
    }

    public static List<OwnProfile> Own(string id) =>
        BuildData.Current.Profiles.TryGetValue(id, out var l) ? l : BuildData.Current.Profiles[id] = new();

    // ---------- the modlist's mods, grouped by separators ----------

    /// <summary>Name = the MO2 folder's own name (Russian in Neon); Shown = the name for the launcher's language.</summary>
    public sealed record Group(string Name, List<string> Mods)
    {
        public string Shown { get; init; } = Name;
    }

    private static string BaseDir(ModlistInfo m) => Path.Combine(m.InstallDir, "profiles", m.Mo2Profile);

    /// <summary>modlist.txt is highest priority first; in MO2 a separator stands above its mods, so in the file the
    /// mods of a separator are the lines ABOVE it (up to the previous separator).</summary>
    public static List<Group> Groups(ModlistInfo m)
    {
        var file = Path.Combine(BaseDir(m), "modlist.txt");
        var groups = new List<Group>();
        var pending = new List<string>();
        var order = Loc.Lang == "en" ? Addons.Order(m.Id) : null;
        foreach (var raw in File.ReadAllLines(file))
        {
            if (raw.Length < 2 || raw[0] == '#') continue;
            if (raw[0] != '+') continue; // only mods the modlist itself has on
            var name = raw[1..];
            if (name.EndsWith("_separator")) { groups.Add(new Group(name[..^10], pending) { Shown = SeparatorNames.Show(m.Id, name, order) }); pending = new(); }
            else pending.Add(name);
        }
        if (pending.Count > 0) groups.Add(new Group(Ui.T("Без раздела", "No section"), pending));
        groups.Reverse(); // as MO2 shows them: top section first
        foreach (var g in groups) g.Mods.Reverse();
        return groups.Where(g => g.Mods.Count > 0).ToList();
    }

    /// <summary>Builds "profiles\Funky - name" from the modlist's own profile with the switched-off mods.</summary>
    public static void Build(ModlistInfo m, OwnProfile p)
    {
        var src = BaseDir(m);
        MoveOld(m.InstallDir, m.Id);
        var dst = Path.Combine(m.InstallDir, "profiles", Folder(p.Name));
        SafeFile.CreateDir(dst);
        foreach (var f in Directory.GetFiles(src))
            if (!Path.GetFileName(f).Equals("modlist.txt", StringComparison.OrdinalIgnoreCase))
                SafeFile.Copy(f, Path.Combine(dst, Path.GetFileName(f)));
        var off = new HashSet<string>(p.Off, StringComparer.OrdinalIgnoreCase);
        var lines = File.ReadAllLines(Path.Combine(src, "modlist.txt"))
            .Select(l => l.Length > 1 && l[0] == '+' && off.Contains(l[1..]) ? "-" + l[1..] : l);
        SafeFile.WriteAllLines(Path.Combine(dst, "modlist.txt"), lines, new UTF8Encoding(false));
        BuildTools.Log($"profile {m.Id}/{p.Name}: {off.Count} mods off");
    }

    // ---------- ready-made sets ----------

    private static readonly Regex Heavy = new(@"свет|текстур|графи|погод|light|textur|graphic|weather|enb|reshade|\b4k\b|\bhd\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Light: sections about lighting, textures, graphics, weather are off.</summary>
    public static List<string> LightSet(ModlistInfo m) => Groups(m).Where(g => Heavy.IsMatch(g.Name)).SelectMany(g => g.Mods).ToList();

    /// <summary>The modlist's pack of a kind ("heavy", "hd", "adult") from the launcher; null on a launcher without it.</summary>
    private static AddonFile? Pack(ModlistInfo m, string kind)
    {
        try { return Addons.OfKind(m.Id, kind); } catch { return null; }
    }

    /// <summary>"Weak PC": the mods of the modlist's heavy pack (the same as Lightweight graphics, chosen by the game
    /// chats); a modlist without one — the old guess by section names.</summary>
    public static List<string> WeakPcSet(ModlistInfo m) =>
        Pack(m, "heavy") is { Mods.Count: > 0 } h ? h.Mods.Select(x => x.ModFolder).Where(x => x.Length > 0).ToList() : LightSet(m);

    /// <summary>"For streaming": no 18+ mods (the game chats will add mods with copyrighted music later).</summary>
    public static List<string> StreamSet(ModlistInfo m) => AdultSet(m);

    /// <summary>"Beauty" needs the heavy and HD packs installed and on: which of them are off now (for a hint).</summary>
    private static bool BeautyMissing(ModlistInfo m)
    {
        try
        {
            var s = BuildTools.Settings;
            return new[] { "heavy", "hd" }.Select(k => Pack(m, k)).Any(p => p != null && !AddonService.Prefs(s, p).On);
        }
        catch { return false; }
    }

    /// <summary>Without 18+: the mods of the modlist's 18+ add-on.</summary>
    public static List<string> AdultSet(ModlistInfo m) =>
        Pack(m, "adult") is { } a ? a.Mods.Select(x => x.ModFolder).Where(x => x.Length > 0).ToList() : new();

    // ---------- UI ----------

    /// <summary>The profile choice under PLAY in Library (only when the player has own profiles).</summary>
    public static FrameworkElement LibraryRow()
    {
        var m = BuildTools.Selected;
        if (m == null || Own(m.Id).Count == 0) return new Border();
        var row = Ui.Row(new TextBlock { Text = Ui.T("Профиль:", "Profile:"), VerticalAlignment = VerticalAlignment.Center, Foreground = Ui.Secondary, FontSize = 12, Margin = new Thickness(0, 6, 8, 0) });
        var active = BuildData.Current.ActiveProfile.TryGetValue(m.Id, out var a) ? a : "";
        // iOS style: the profile as a segment, the picked one glass
        row.Children.Add(Ui.Segment(new[] { "" }.Concat(Own(m.Id).Select(p => p.Name)).Select(name =>
            (name.Length == 0 ? Ui.T("Сборка целиком", "Whole modlist") : Shown(name), active == name,
             (Action)(() => { BuildData.Current.ActiveProfile[m.Id] = name; BuildData.Save(); BuildTools.RefreshUi(); })))));
        return row;
    }

    private static void Fill(StackPanel root)
    {
        root.Children.Clear();
        var m = BuildTools.Selected;
        if (m == null) { root.Children.Add(Ui.Text(Ui.T("Выбери установленную сборку в Библиотеке.", "Pick an installed modlist in Library."))); return; }
        if (!File.Exists(Path.Combine(BaseDir(m), "modlist.txt"))) { root.Children.Add(Ui.Text(Ui.T("Профиль сборки не найден.", "The modlist profile isn't found."))); return; }
        MoveOld(m.InstallDir, m.Id);
        var own = Own(m.Id);
        var active = BuildData.Current.ActiveProfile.TryGetValue(m.Id, out var a) ? a : "";
        var status = Ui.Text("", 12.5, Ui.Cyan, top: 4);

        root.Children.Add(Ui.Title(Ui.T("Профили: ", "Profiles: ") + m.Name));
        root.Children.Add(Ui.Text(Ui.T("Кнопка «Играть» запускает отмеченный профиль. Обновление сборки профили не ломает: они сами пересобираются. Выключая моды, проверь игру: некоторые моды нужны другим.",
            "\"Play\" starts the ticked profile. Modlist updates don't break profiles: they rebuild themselves. When switching mods off, check the game: some mods are needed by others."), bottom: 6));
        foreach (var name in new[] { "" }.Concat(own.Select(p => p.Name)))
        {
            var p = own.FirstOrDefault(x => x.Name == name);
            var box = new StackPanel();
            box.Children.Add(new TextBlock { Text = (active == name ? "● " : "○ ") + (name.Length == 0 ? Ui.T("Сборка целиком (как у Funky)", "Whole modlist (as Funky made it)") : Shown(name)), FontSize = 14, FontWeight = FontWeights.SemiBold });
            if (p != null) box.Children.Add(Ui.Text(Ui.T($"выключено модов: {p.Off.Count}", $"mods off: {p.Off.Count}"), 12.5, top: 2));
            var pick = Ui.Button(active == name ? Ui.T("✓ Играть этим", "✓ Playing this") : Ui.T("Играть этим", "Play this"), () =>
            {
                BuildData.Current.ActiveProfile[m.Id] = name; BuildData.Save(); BuildTools.RefreshUi(); Fill(root);
            }, height: 30);
            if (active == name) pick.Background = Views.ThemeColors.Res("ProfilePickedButtonBg"); // grey with a check, not pink (PLAY above is the pink one)
            var row = Ui.Row(pick);
            if (p != null)
            {
                var editor = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 8, 0, 0) };
                row.Children.Add(Ui.Button(Ui.T("Моды…", "Mods…"), () =>
                {
                    if (editor.Visibility == Visibility.Visible) { editor.Visibility = Visibility.Collapsed; return; }
                    Editor(editor, m, p); editor.Visibility = Visibility.Visible;
                }, height: 30));
                row.Children.Add(Ui.Button(Ui.T("Убрать профиль", "Remove profile"), () =>
                {
                    if (!Ui.Ask(Core.Loc.F("profile.remove.ask", Shown(p.Name)), Ui.T("Убрать профиль", "Remove profile"), Ui.T("Убрать", "Remove"), Ui.T("Отмена", "Cancel"), danger: true)) return;
                    var dir = Path.Combine(m.InstallDir, "profiles", Folder(p.Name)); // only our own "Funky - " folder
                    // the profile keeps its own saves; they are set aside first, and a profile whose
                    // saves could not be set aside is not removed
                    try { if (Directory.Exists(dir)) Services.SaveKeeper.SetAsideSaves(m.InstallDir, dir, "profile " + Folder(p.Name)); }
                    catch (Exception ex)
                    {
                        BuildTools.Log($"profile {m.Id}/{p.Name}: saves not set aside, not removed: {ex.Message}");
                        Ui.Info(Core.Loc.F("profile.remove.savesfail", FunkyLauncher.Core.PlayerError.Reason(ex)));
                        return;
                    }
                    own.Remove(p);
                    if (active == p.Name) BuildData.Current.ActiveProfile[m.Id] = "";
                    BuildData.Save();
                    try { if (Directory.Exists(dir)) SafeFile.DeleteDir(dir, true); }
                    catch (Exception ex)
                    {
                        BuildTools.Log($"profile {m.Id}/{p.Name}: folder not removed: {ex.Message}");
                        Ui.Info(Core.Loc.F("profile.remove.dirfail", dir, FunkyLauncher.Core.PlayerError.Reason(ex)));
                    }
                    BuildTools.RefreshUi(); Fill(root);
                }, height: 30));
                box.Children.Add(row);
                box.Children.Add(editor);
            }
            else box.Children.Add(row);
            var card = Ui.Card(box);
            if (active == name) // the picked profile
            {
                // iOS style: the picked one is a brighter glass card, not pink (pink is only PLAY)
                card.Background = Views.ThemeColors.Res("SecondaryBg");
                card.BorderBrush = Views.ThemeColors.Res("GlassBorder");
            }
            root.Children.Add(card);
        }

        root.Children.Add(new Border { Height = 10 });
        root.Children.Add(Ui.Title(Ui.T("Новый профиль", "New profile")));
        var nameBox = new TextBox { Width = 260, FontSize = 13, Margin = new Thickness(0, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center, Height = 30 };
        void Create(string name, List<string> off)
        {
            name = Regex.Replace(name.Trim(), @"[\\/:*?""<>|]", "");
            if (name.Length == 0) { status.Text = Ui.T("Напиши название.", "Type a name."); return; }
            if (own.Any(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase) || Shown(x.Name).Equals(Shown(name), StringComparison.OrdinalIgnoreCase)
                || Folder(x.Name).Equals(Folder(name), StringComparison.OrdinalIgnoreCase))) { status.Text = Ui.T("Такой профиль уже есть.", "That profile exists."); return; }
            var p = new OwnProfile { Name = name, Off = off.Distinct().ToList() };
            try { Build(m, p); } catch (Exception ex) { status.Text = Ui.T("Не получилось: ", "Failed: ") + ex.Message; return; }
            own.Add(p); BuildData.Save(); BuildTools.RefreshUi(); Fill(root);
        }
        // a grey hint in the empty name field
        var nameHint = new TextBlock { Text = Ui.T("Название профиля", "Profile name"), FontSize = 13, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        nameHint.SetResourceReference(TextBlock.ForegroundProperty, "Secondary");
        nameBox.TextChanged += (_, _) => nameHint.Visibility = nameBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var nameHost = new Grid { Margin = nameBox.Margin }; nameBox.Margin = new Thickness(0);
        nameHost.Children.Add(nameBox); nameHost.Children.Add(nameHint);
        root.Children.Add(Ui.Row(nameHost, Ui.Button(Ui.T("Создать (все моды включены)", "Create (all mods on)"), () => Create(nameBox.Text, new()), height: 30)));
        // ready-made sets: "Weak PC", "For streaming", "Beauty"
        var weak = WeakPcSet(m);
        var stream = StreamSet(m);
        var ready = Ui.Row();
        if (weak.Count > 0) ready.Children.Add(Ui.Button(Ui.T($"Слабый ПК (−{weak.Count})", $"Weak PC (−{weak.Count})"), () => Create(Ui.T("Слабый ПК", "Weak PC"), weak), height: 30));
        ready.Children.Add(Ui.Button(Ui.T("Для стрима", "For streaming"), () => Create(Ui.T("Для стрима", "For streaming"), stream), height: 30));
        ready.Children.Add(Ui.Button(Ui.T("Красота", "Beauty"), () =>
        {
            Create(Ui.T("Красота", "Beauty"), new());
            if (BeautyMissing(m)) status.Text = Ui.T("Для «Красоты» включи тяжёлые моды на странице сборки, в «Собери сам»: сейчас часть красивых модов не стоит.",
                "For \"Beauty\" turn the heavy mods on in \"Build it yourself\" on the modlist page: some of the beautiful mods aren't installed now.");
        }, height: 30));
        root.Children.Add(Ui.Text(Ui.T("Или готовый: «Слабый ПК» (без тяжёлых модов), «Для стрима» (без 18+), «Красота» (всё включено).",
            "Or a ready one: \"Weak PC\" (no heavy mods), \"For streaming\" (no 18+), \"Beauty\" (everything on)."), 12.5, top: 8));
        root.Children.Add(ready);
        root.Children.Add(status);
    }

    private static void Editor(StackPanel ed, ModlistInfo m, OwnProfile p)
    {
        ed.Children.Clear();
        var off = new HashSet<string>(p.Off, StringComparer.OrdinalIgnoreCase);
        var search = new TextBox { Width = 300, Height = 28, FontSize = 13, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 6), ToolTip = Ui.T("Поиск мода", "Find a mod") };
        var list = new StackPanel();
        var save = Ui.Button(Ui.T("Сохранить профиль", "Save profile"), () =>
        {
            p.Off = off.ToList(); BuildData.Save();
            try { Build(m, p); BuildTools.Notify("Funky Launcher", Ui.T($"Профиль «{Shown(p.Name)}» сохранён", $"Profile \"{Shown(p.Name)}\" saved")); } catch (Exception ex) { BuildTools.Notify("Funky Launcher", ex.Message); }
            BuildTools.RefreshUi();
        }, primary: true, height: 30);
        ed.Children.Add(Ui.Row(search, save));
        ed.Children.Add(list);
        // mods hidden in the about file are not listed (they stay on in every profile, as in "Mods of the modlist")
        var hiddenMods = Addons.HiddenFolders(m.Id);
        var groups = Groups(m).Select(g => g with { Mods = g.Mods.Where(x => !hiddenMods.Contains(x)).ToList() }).Where(g => g.Mods.Count > 0).ToList();
        void Draw()
        {
            list.Children.Clear();
            var q = search.Text.Trim();
            foreach (var g in groups)
            {
                var mods = q.Length == 0 ? g.Mods : g.Mods.Where(x => x.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
                if (mods.Count == 0) continue;
                var all = new CheckBox { Content = new TextBlock { Text = $"{g.Shown}  ({g.Mods.Count(x => !off.Contains(x))}/{g.Mods.Count})", FontWeight = FontWeights.SemiBold, FontSize = 13.5 }, Margin = new Thickness(0, 10, 0, 2), IsChecked = g.Mods.All(x => !off.Contains(x)) ? true : g.Mods.All(off.Contains) ? false : null };
                all.Click += (_, _) => { var on = all.IsChecked == true; foreach (var x in g.Mods) { if (on) off.Remove(x); else off.Add(x); } Draw(); };
                list.Children.Add(all);
                var inner = new StackPanel { Margin = new Thickness(24, 0, 0, 0) };
                foreach (var mod in mods.Take(q.Length == 0 ? 400 : 100))
                {
                    var cb = new CheckBox { Content = OwnMods.Shown(mod), IsChecked = !off.Contains(mod), FontSize = 12.5, Margin = new Thickness(0, 1, 0, 1) };
                    cb.Click += (_, _) => { if (cb.IsChecked == true) off.Remove(mod); else off.Add(mod); };
                    inner.Children.Add(cb);
                }
                list.Children.Add(inner);
            }
        }
        search.TextChanged += (_, _) => Draw();
        Draw();
    }
}

public sealed class OwnProfile
{
    public string Name { get; set; } = "";
    /// <summary>Mod folder names switched off in this profile.</summary>
    public List<string> Off { get; set; } = new();
}
