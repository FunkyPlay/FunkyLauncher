using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>
/// what goes with what. A mod switched on switches on what it needs (dependsOn, the
/// plugins' masters), shown as "needed for X"; a patch for a pair (autoWith) is on exactly when all its mods are on; two
/// mods that do not work together (conflictsWith) are never on at once. Folders only; translations follow their mod already.
/// </summary>
public sealed class ModRules
{
    private readonly Dictionary<string, List<string>> _needs = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<string>> _auto = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, HashSet<string>> _conflicts = new(StringComparer.OrdinalIgnoreCase);

    public static ModRules Of(Modlist m)
    {
        var mods = Addons.All(m.Id).Concat(ModChoices.Kinds(m).Select(k => Addons.OfKind(m.Id, k))).Concat(new[] { Addons.Adult(m.Id) })
            .Where(a => a != null).SelectMany(a => a!.Mods).ToList();
        // (Fallout 4 data): a mod left out of the packs on purpose (rights not confirmed) is not asked for: the presets that
        // use The Eyes Of Beauty still go in, with the game's own eyes, and the player is never told to switch on a mod that is not there
        var known = mods.Select(x => x.ModFolder).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var r = From(mods);
        foreach (var k in r._needs.Keys.ToList()) r._needs[k] = r._needs[k].Where(known.Contains).ToList();
        return r;
    }

    public static ModRules From(IEnumerable<AddonMod> mods)
    {
        var r = new ModRules();
        foreach (var x in mods.Where(x => x.ModFolder.Length > 0))
        {
            if (x.DependsOn.Count > 0) r._needs[x.ModFolder] = x.DependsOn.Where(d => !d.Equals(x.ModFolder, StringComparison.OrdinalIgnoreCase)).ToList();
            if (x.AutoWith.Count > 0) r._auto[x.ModFolder] = x.AutoWith;
            foreach (var c in x.ConflictsWith)
            {
                (r._conflicts.TryGetValue(x.ModFolder, out var a) ? a : r._conflicts[x.ModFolder] = new(StringComparer.OrdinalIgnoreCase)).Add(c);
                (r._conflicts.TryGetValue(c, out var b) ? b : r._conflicts[c] = new(StringComparer.OrdinalIgnoreCase)).Add(x.ModFolder);
            }
        }
        return r;
    }

    /// <summary>one more need of a mod, known from another list (<see cref="PcMatch"/>).</summary>
    public void AddNeed(string mod, string need)
    {
        if (mod.Equals(need, StringComparison.OrdinalIgnoreCase)) return;
        var l = _needs.TryGetValue(mod, out var had) ? had : _needs[mod] = new();
        if (!l.Contains(need, StringComparer.OrdinalIgnoreCase)) l.Add(need);
    }

    /// <summary>The patch switches by itself (no switch of its own for the player).</summary>
    public bool IsAuto(string folder) => _auto.ContainsKey(folder);

    public IReadOnlyList<string> Needs(string folder) => _needs.TryGetValue(folder, out var l) ? l : Array.Empty<string>();

    /// <summary>The player's set made whole: what the mods on need is on (and why), the patches follow their pairs. Repeated
    /// until nothing changes (patches may need patches). Returns the folders switched on for another mod: folder -> that mod.</summary>
    public Dictionary<string, string> Complete(IDictionary<string, bool> on, ISet<string>? known = null)
    {
        var why = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        bool On(string f) => on.TryGetValue(f, out var v) && v;
        for (var round = 0; round < 50; round++)
        {
            var changed = false;
            foreach (var (mod, needs) in _needs)
                if (On(mod))
                    foreach (var d in needs.Where(d => known == null || known.Contains(d)))
                        if (!On(d)) { on[d] = true; why.TryAdd(d, mod); changed = true; }
            foreach (var (patch, with) in _auto)
            {
                var want = with.All(On);
                if (On(patch) != want) { on[patch] = want; changed = true; }
            }
            if (!changed) break;
        }
        return why;
    }

    /// <summary>The mods on that stop working when this one goes off (they need it, directly or through another).</summary>
    public List<string> GoOffWith(string folder, IDictionary<string, bool> on)
    {
        var off = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { folder };
        for (var changed = true; changed;)
        {
            changed = false;
            foreach (var (mod, needs) in _needs)
                if (!off.Contains(mod) && on.TryGetValue(mod, out var v) && v && needs.Any(off.Contains)) { off.Add(mod); changed = true; }
        }
        off.Remove(folder);
        return off.Where(f => !_auto.ContainsKey(f)).OrderBy(f => f).ToList(); // patches follow by themselves
    }

    /// <summary>The mods on that do not work together with this one.</summary>
    public List<string> ConflictsOn(string folder, IDictionary<string, bool> on) =>
        _conflicts.TryGetValue(folder, out var c) ? c.Where(x => on.TryGetValue(x, out var v) && v).OrderBy(x => x).ToList() : new();

    public IEnumerable<(string A, string B)> Conflicts =>
        _conflicts.SelectMany(kv => kv.Value.Where(b => string.CompareOrdinal(kv.Key, b) < 0).Select(b => (kv.Key, b)));

    public IEnumerable<(string Mod, string Need)> AllNeeds => _needs.SelectMany(kv => kv.Value.Select(d => (kv.Key, d)));
    public IEnumerable<(string Patch, List<string> With)> AllAuto => _auto.Select(kv => (kv.Key, kv.Value));
}
