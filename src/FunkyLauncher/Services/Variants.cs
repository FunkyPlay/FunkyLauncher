// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>
/// ("this goes into 0.1.30"): Neon Nights is one tile with two modlists behind it, for game 2.5 and the 2.51
/// beta. Which one the tile stands for: the player's own pick, else the installed one, else the one made for the game
/// version found on this PC, else the tile itself. Each variant keeps its own id, folder, settings and journal.
/// </summary>
public static class Variants
{
    /// <summary>The game version found on this PC per modlist ("" = not found); null = not looked yet. per modlist, not per
    /// tile: with both copies of the game (2.5 and 2.51) each modlist has its own, and Runner Nights lost its "Update" button.</summary>
    private static readonly Dictionary<string, string> Found = new();

    /// <summary>Several modlists in this very tile (the switch on the page, the plates).</summary>
    public static bool Has(Modlist m) => Catalog.VariantsOf(m).Count > 1;

    /// <summary>there is a modlist for another version of the same game, in this tile or in its own one (Runner Nights).</summary>
    public static bool HasFamily(Modlist m) => Catalog.FamilyOf(m).Count > 1;

    /// <summary>The other modlists of the family stand in tiles of their own: they are called by name, not "for game 2.51".</summary>
    public static bool Named(Modlist m) => HasFamily(m) && !Has(m);

    /// <summary>Neon Nights 2.51 became Runner Nights with its own tile. A player who had it open or installed in the old shared
    /// tile finds it open, not Neon Nights; looked at once, after that the player's own pick counts.</summary>
    public static bool AfterSplit(Settings s)
    {
        var moved = false;
        foreach (var m in Catalog.Items.Where(x => x.OwnTile && x.VariantOf.Length > 0 && x.IsReleased).ToList())
        {
            if (!s.TilesSplit.Add(m.Id)) continue;
            moved = true;
            var picked = s.VariantChoice.TryGetValue(m.VariantOf, out var id) ? id : "";
            if (s.SelectedId == m.VariantOf && (picked == m.Id
                || picked.Length == 0 && s.IsInstalled(m) && !(Catalog.Find(m.VariantOf) is { } old && s.IsInstalled(old)))) s.SelectedId = m.Id;
            if (picked == m.Id) s.VariantChoice.Remove(m.VariantOf);
        }
        if (moved) s.Save();
        return moved;
    }

    /// <summary>The game version found for this tile, "" when the game was not found, null while not looked yet.</summary>
    public static string? FoundVersion(Modlist m) => Found.TryGetValue(m.Id, out var own) ? own : Found.TryGetValue(m.FamilyId, out var v) ? v : null;

    /// <summary>The variant of the variants list made for this game version, null when none is.</summary>
    public static Modlist? For(Modlist m, string? gameVersion) =>
        string.IsNullOrWhiteSpace(gameVersion) ? null
        : Catalog.FamilyOf(m).FirstOrDefault(x => x.IsReleased && x.GameVersion.Length > 0 && LaunchWatcher.SameGameVersion(gameVersion, x.GameVersion));

    /// <summary>The modlist the tile of <paramref name="m"/> stands for right now.</summary>
    public static Modlist Resolve(Settings s, Modlist m)
    {
        var list = Catalog.VariantsOf(m).Where(x => x.IsReleased).ToList();
        if (list.Count <= 1) return Catalog.Find(m.TileId) ?? m;
        if (s.VariantChoice.TryGetValue(m.TileId, out var picked) && list.FirstOrDefault(x => x.Id == picked) is { } p) return p;
        var installed = list.Where(s.IsInstalled).ToList();
        var byGame = For(m, FoundVersion(m)) is { } g && list.Contains(g) ? g : null;
        if (installed.Count == 1) return installed[0];
        if (installed.Count > 1) return byGame != null && installed.Contains(byGame) ? byGame : installed[0];
        return byGame ?? list[0];
    }

    /// <summary>The player picks a variant (the switch on the install page, "install the beta"): remembered.</summary>
    public static void Pick(Settings s, Modlist v)
    {
        s.VariantChoice[v.TileId] = v.Id;
        s.SelectedId = v.TileId; // a modlist of its own tile is opened there
        s.Save();
    }

    /// <summary>Looks for the game of every tile with variants (in the background, once per start and after "Check again").
    /// True when something changed.</summary>
    public static async Task<bool> DetectAsync(CancellationToken token)
    {
        var changed = false;
        foreach (var tile in Catalog.Items.Where(x => x.VariantOf.Length == 0 && HasFamily(x)).ToList())
        {
            foreach (var m in Catalog.FamilyOf(tile).Where(x => x.IsReleased || x.Id == tile.Id).ToList())
            {
                string ver;
                try { ver = (await SystemCheck.FindGameAsync(m, token))?.Version ?? ""; }
                catch (OperationCanceledException) { throw; }
                catch { ver = ""; }
                if (!Found.TryGetValue(m.Id, out var was) || was != ver) changed = true;
                Found[m.Id] = ver;
                AppLog.Write($"variants {m.Id}: game {(ver.Length > 0 ? ver : "not found")}");
            }
        }
        return changed;
    }

    /// <summary>Remembers a game version found by a check (the install page runs one anyway).</summary>
    public static void Seen(Modlist m, string? gameVersion)
    {
        if (!HasFamily(m)) return;
        var was = FoundVersion(m);
        // the others that had the same copy of the game follow it; one with a copy of its own version keeps that
        foreach (var x in Catalog.FamilyOf(m))
            if (x.Id != m.Id && Found.TryGetValue(x.Id, out var v) && v == was && !(v.Length > 0 && LaunchWatcher.SameGameVersion(v, x.GameVersion))) Found[x.Id] = gameVersion ?? "";
        Found[m.Id] = gameVersion ?? "";
    }

    /// <summary>The installed variant no longer fits the game (2.5 installed, the game updated to 2.51) and another variant
    /// does: that other variant, else null.</summary>
    public static Modlist? Better(Settings s, Modlist current, string? gameVersion)
    {
        if (!HasFamily(current) || string.IsNullOrWhiteSpace(gameVersion) || LaunchWatcher.SameGameVersion(gameVersion, current.GameVersion)) return null;
        return For(current, gameVersion) is { } other && other.Id != current.Id ? other : null;
    }

    /// <summary>("Да, делаем"): the installed variant does not fit the game found on this PC and another variant
    /// does (2.5 installed, game 2.51 → the beta; the beta installed, game back to 2.5 → the 2.5 one): that variant, else null.
    /// A game newer than every variant, a variant that fits, a tile without variants: null (nothing new is shown).</summary>
    public static Modlist? SwitchTo(Settings s, Modlist m) =>
        HasFamily(m) && m.IsReleased && s.IsInstalled(m) ? Better(s, m, FoundVersion(m)) : null;

    /// <summary>The tile line / button for that switch: the beta and the plain variant have their own words.</summary>
    public static string TileLine(Modlist to) => Named(to) ? Loc.F("variant.tile.own", FoundVersionOf(to), NameOf(to)) : Loc.F(to.Beta ? "variant.tile.beta" : "variant.tile", FoundVersionOf(to));
    public static string GoText(Modlist to) => Loc.F("variant.go", Label(to)); // the variant named word for word
    private static string FoundVersionOf(Modlist to) => FoundVersion(to) is { Length: > 0 } v ? v : to.GameVersion;

    /// <summary>(no "for … for … for", no button name in quotes): a line about the variant <paramref name="to"/>
    /// in two forms, key (the plain one) and key.beta, with {name} = the modlist's own name.</summary>
    public static string Say(string key, Modlist to, params object[] args) =>
        string.Format(System.Globalization.CultureInfo.InvariantCulture, Loc.T(to.Beta ? key + ".beta" : key).Replace("{name}", NameOf(to)), args);

    /// <summary>The modlist's name without the variant ("Neon Nights"): the name of the tile it belongs to.</summary>
    public static string NameOf(Modlist v) => (Catalog.Find(v.TileId) ?? v).Name;

    /// <summary>"for game 2.51 · beta": which variant the tile stands for (the tag line, the switch).</summary>
    public static string Label(Modlist v) => Named(v) ? NameOf(v) : Loc.F(v.Beta ? "variant.label.beta" : "variant.label", v.GameVersion);

    /// <summary>we/ («есть 2,50 и есть 2,51 бета», seen by everyone, always): the released variants of the tile,
    /// the plain one first.</summary>
    public static List<Modlist> All(Modlist m) => Catalog.VariantsOf(m).Where(x => x.IsReleased).OrderBy(x => x.Beta).ThenBy(x => x.GameVersion).ToList();

    /// <summary>The short plate on a tile: "2.5", "2.51 · бета".</summary>
    public static string Short(Modlist v) => v.Beta ? Loc.F("variant.short.beta", v.GameVersion) : v.GameVersion;

    /// <summary>The line under the tile's game name: "Neon Nights · для игры 2.5 и 2.51 (бета)".</summary>
    public static string TileSub(Modlist m)
    {
        if (Named(m)) return Loc.F("variant.tile.own.sub", NameOf(m), m.GameVersion);
        var all = All(m);
        var plain = all.Where(x => !x.Beta).Select(x => x.GameVersion).ToList();
        var beta = all.Where(x => x.Beta).Select(x => x.GameVersion).ToList();
        if (plain.Count == 0 || beta.Count == 0) return NameOf(m);
        return Loc.F("variant.tile.sub", NameOf(m), string.Join(", ", plain), string.Join(", ", beta));
    }

    /// <summary>The variant made for the game found on this PC (the page's «your game version» mark), null when none / not found.</summary>
    public static Modlist? Fits(Modlist m) => For(m, FoundVersion(m));

    /// <summary>The installed variant of the tile: <paramref name="m"/> itself when installed, else another installed one, else null.</summary>
    public static Modlist? InstalledOf(Settings s, Modlist m) =>
        m.IsReleased && s.IsInstalled(m) ? m : All(m).FirstOrDefault(s.IsInstalled);
}
