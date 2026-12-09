// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Text.Json;
using System.Text.RegularExpressions;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>
/// Legal 01.12 ("Mod authors", condition 6): mods marked 18+ on Nexus, and authors with only such mods, are shown only to a
/// player who confirmed 18+. The marks: addons/authors-adult.json (from the public Nexus API, the same file as the site's
/// page; built in, never replaced by an older downloaded copy), the list's own "adultOnNexus", and words in the name.
/// </summary>
public static class AdultMods
{
    private static readonly Regex Words = new(@"lingerie|nude|naked|nsfw|sex|porn|erotic|topless|strip|adult|обнаж|эрот", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex Page = new(@"nexusmods\.com/([^/]+)/mods/(\d+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The pages checked and not marked 18+; a page not in the file (a new mod) counts as 18+, like on the site (Legal 02.12).</summary>
    private static readonly Lazy<HashSet<string>> Ok = new(() =>
    {
        var res = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/addons/authors-adult.json"))!;
        using var d = JsonDocument.Parse(res.Stream);
        return d.RootElement.GetProperty("ok").EnumerateArray().Select(x => x.GetString()!).ToHashSet(StringComparer.OrdinalIgnoreCase);
    });

    public static bool Is(ModChoices.Item i) =>
        i.AdultOnNexus || Words.IsMatch(i.Folder) || (Page.Match(i.Url) is { Success: true } p && !Ok.Value.Contains(p.Groups[1].Value + "/" + p.Groups[2].Value));

    /// <summary>The player confirmed 18+ and the 18+ pack of some modlist is on now (its tick taken off = not shown again).</summary>
    public static bool Allowed(Settings s) =>
        s.Addons.Any(a => a.Key.EndsWith("-adult", StringComparison.OrdinalIgnoreCase) && a.Value.On && a.Value.ConfirmedAt != null);
}
