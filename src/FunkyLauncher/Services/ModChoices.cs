// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Text.RegularExpressions;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>
/// 0.1.22 (Funky 24.11): the player switches single mods of the base on or off in the launcher, without MO2.
/// Only the base pack's mods are listed (the add-on packs have their own switches). The choice is kept in the
/// settings and applied every time the profile is written, so an update keeps it.
/// </summary>
public static class ModChoices
{
    public sealed record Item(string Folder, string Name, bool DefaultOn, bool On, bool Core, bool HasPlugin)
    {
        /// <summary>Our one-line description (RU or EN by the launcher language), empty if none yet.</summary>
        public string About { get; init; } = "";
        /// <summary>The mod's page on Nexus, empty if unknown.</summary>
        public string Url { get; init; } = "";
        /// <summary>0.1.24: the mod's author on Nexus, empty if unknown.</summary>
        public string Author { get; init; } = "";
        public bool AdultOnNexus { get; init; }
    }

    /// <summary>Frameworks the other mods stand on, when the order file has no "core" list (game chats can override).</summary>
    private static readonly Regex KnownCore = new(
        @"^(Cyber Engine Tweaks|RED4ext|redscript |ArchiveXL|TweakXL|Codeware|Input Loader|Mod Settings|Native Settings UI \d|Redscript Config Framework|" +
        @"F4SE Scripts|Address Library|Mod Configuration Menu$|Starfield Script Extender|Plugins\.txt Enabler|Starfield Engine Fixes)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // 11.12 (Funky): one rule for every place a mod name is shown — a Nexus file name's tail " <mod id, 3–7 digits> <version> <year 20xx>"
    // at the very end; all three parts must be there (else the name stays as it is: "Cyberpunk 2077", "Fallout 4", "… RU 16336 0.4.7").
    // The version starts with a digit ("2", "2.0.1", "1.3.1aio", "0.4.7-hotfix", "3.0.0-Beta-3"). Only the shown text: the data keep the full name.
    // Advisor 13.12: the same tail with the day the mod was added instead of the year ("Dance Off 10615 1.1.0 (11.12)",
    // "Adaptive Sliders 5075 (10.12)"): about 70 names in Neon showed it
    private static readonly Regex NexusTail = new(@"(\s+[0-9]{3,7}\s+[vV]?[0-9][0-9A-Za-z.\-_]*\s+20[0-9]{2}|\s+[0-9]{3,7}(\s+[vV]?[0-9][0-9A-Za-z.\-_]*)?\s+\([0-9]{1,2}\.[0-9]{1,2}\))$", RegexOptions.CultureInvariant);

    /// <summary>"Alex Romanced 30777 2.0.1 2026" → "Alex Romanced" (Mods tab, Mods window, "How to play", Mod authors, add-on packs).
    /// A file name with underscores and no spaces ("ND_Accessories_store", Advisor 13.12) reads with spaces.</summary>
    public static string CleanName(string name)
    {
        var c = NexusTail.Replace(name, "").Trim();
        if (c.Length == 0) c = name;
        if (c.Contains('_') && !c.Contains(' ')) c = string.Join(' ', c.Split('_', StringSplitOptions.RemoveEmptyEntries));
        return c;
    }

    public static bool IsCore(ModOrder order, string folder) =>
        (order.Core.Count > 0 ? order.Core.Contains(folder, StringComparer.OrdinalIgnoreCase) : KnownCore.IsMatch(folder))
        || Addons.Required(order.ModlistId).Contains(folder);

    public static IReadOnlyDictionary<string, bool> Of(Settings s, Modlist m) =>
        s.ModChoices.TryGetValue(m.Id, out var c) ? c : new Dictionary<string, bool>();

    public static List<Item> Items(Settings s, Modlist m)
    {
        var list = new List<Item>();
        if (Addons.Base(m.Id) is not { } main || Addons.Order(m.Id) is not { } order) return list;
        var choices = Of(s, m);
        var off = new HashSet<string>(order.ModlistOff, StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var about = Addons.About(m.Id, out var nexusIds, out _, out var authors);
        var titles = Addons.Titles(m.Id);
        foreach (var x in main.Mods)
        {
            if (x.ModFolder.Length == 0 || !seen.Add(x.ModFolder)) continue;
            if (about.TryGetValue(x.ModFolder, out var ab) && ab == Addons.HiddenMark) continue;
            var def = !off.Contains(x.ModFolder);
            var core = IsCore(order, x.ModFolder);
            var on = core ? true : choices.TryGetValue(x.ModFolder, out var c) ? c : def;
            // "Alex Romanced 30777 2.0.1 2026" → "Alex Romanced": the Nexus id, version and year are noise for the player
            var name = titles.TryGetValue(x.ModFolder, out var title) ? title : CleanName(Addons.ShownName(m.Id, x));
            list.Add(new Item(x.ModFolder, name.Length > 0 ? name : x.ModFolder, def, on, core, x.Plugins.Count > 0)
            {
                About = about.TryGetValue(x.ModFolder, out var a) ? a : "",
                AdultOnNexus = x.AdultOnNexus == true,
                Author = authors.TryGetValue(x.ModFolder, out var who) ? who : "",
                Url = x.Nexus is { ModId: > 0, Game.Length: > 0 } n
                    ? $"https://www.nexusmods.com/{n.Game}/mods/{(nexusIds.TryGetValue(x.ModFolder, out var fixedId) ? fixedId : n.ModId)}" : "",
            });
        }
        return list.OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>Keeps only what differs from the modlist's defaults, then rewrites the MO2 profile.</summary>
    public static void Save(Settings s, Modlist m, IEnumerable<(string Folder, bool On)> wanted)
    {
        var items = Items(s, m).ToDictionary(i => i.Folder, StringComparer.OrdinalIgnoreCase);
        var map = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var (folder, on) in wanted)
            if (items.TryGetValue(folder, out var i) && !i.Core && on != i.DefaultOn) map[folder] = on;
        var before = s.ModChoices.TryGetValue(m.Id, out var b) ? b : new();
        if (map.Count == 0) s.ModChoices.Remove(m.Id); else s.ModChoices[m.Id] = map;
        s.Save();
        if (s.IsInstalled(m) && Addons.Order(m.Id) is { } order)
        {
            if (AddonService.Mo2Running(s, m)) throw new InvalidOperationException(Loc.T("addon.err.mo2"));
            Mo2Profile.Write(s, m, order, changed: map.Keys.Concat(before.Keys)
                .Where(f => !(map.TryGetValue(f, out var x) && before.TryGetValue(f, out var y) && x == y)));
        }
    }
}
