// Funky Launcher - Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Text.Json.Serialization;

namespace FunkyLauncher.Core;

/// <summary>
/// "How to play" of one mod (the "guide" field, agreed with the GTA chat 08.12): its keys, where it is in the menu and
/// how to set it up, RU and EN. Every part may be missing; an empty part is not shown. The texts are our own words
/// (Legal 08.12, item 16): not the author's page retold, keys checked in the game.
/// </summary>
public sealed class ModGuide
{
    [JsonPropertyName("keys")] public List<GuideKey> Keys { get; set; } = new();
    [JsonPropertyName("menu")] public LocText? Menu { get; set; }
    [JsonPropertyName("setup")] public LocText? Setup { get; set; }
    /// <summary>One short line "what this mod is" under its name (Funky 08.12: the Russian name alone says nothing).
    /// Only where the about file has no line or it is too long; otherwise the about file's line is shown.</summary>
    [JsonPropertyName("about")] public LocText? About { get; set; }
    /// <summary>The English name already says what the mod does: no line in English (Funky 08.12), Russian keeps it.</summary>
    [JsonPropertyName("nameSaysItEn")] public bool NameSaysItEn { get; set; }

    [JsonIgnore] public bool IsEmpty => Keys.Count == 0 && string.IsNullOrWhiteSpace(Menu?.ToString()) && string.IsNullOrWhiteSpace(Setup?.ToString());
}

public sealed class GuideKey
{
    /// <summary>The key as the game or the mod writes it: "K", "Ctrl + F", "F ×2", "]".</summary>
    [JsonPropertyName("key")] public string Key { get; set; } = "";
    [JsonPropertyName("ru")] public string Ru { get; set; } = "";
    [JsonPropertyName("en")] public string En { get; set; } = "";
    /// <summary>The mod's own key before we moved it (shown as "was F10").</summary>
    [JsonPropertyName("was")] public string? Was { get; set; }

    [JsonIgnore] public string What => Loc.Lang == "en" && En.Length > 0 ? En : Ru;
}

/// <summary>One mod in the "How to play" window: its name, author, page and guide.</summary>
public sealed record GuideEntry(string Name, string Author, string Page, ModGuide Guide, string AboutRu = "", string AboutEn = "")
{
    /// <summary>The "what this mod is" line in the launcher's language; empty in English when the name says it.</summary>
    public string About => Loc.Lang == "en" ? AboutEn : AboutRu;
}
