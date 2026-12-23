// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
namespace FunkyLauncher.Core;

/// <summary>
/// MO2 separators (the sections of a modlist's mod list) are folders named in Russian ("Игровые Функции_separator").
/// The folders stay as they are (profiles stand on them); only the name shown in the English launcher is translated
/// .
/// First the modlist's own "separatorsEn" in its order file (so new sections need no launcher release), then this map;
/// a name found nowhere is shown as it is.
/// </summary>
public static class SeparatorNames
{
    private static readonly Dictionary<string, string> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        // Neon Nights (Cyberpunk 2077), 0.1.x
        ["AVA Магазины и Одежда"] = "AVA Shops & Clothing",
        ["Апартаменты игрока"] = "Player Apartments",
        ["База"] = "Base",
        ["Игровые Функции"] = "Gameplay Features",
        ["Интерфейис"] = "Interface",
        ["Интерфейс"] = "Interface",
        ["Миссии и квесты"] = "Missions & Quests",
        ["Музыка Радио"] = "Music & Radio",
        ["НПС"] = "NPCs",
        ["Оружие"] = "Weapons",
        ["Патчи и Фиксы"] = "Patches & Fixes",
        ["Прически"] = "Hairstyles",
        ["Причёски"] = "Hairstyles",
        ["Режим фото и прочие анимации"] = "Photo Mode & Other Animations",
        ["Свет и текстуры"] = "Lighting & Textures",
        ["ТЕЛО & ЛИЦО & ВОЛОСЫ"] = "Body & Face & Hair",
        ["ТЕЛО & ЛИЦО"] = "Body & Face",
        ["Тачки и управление"] = "Cars & Driving",
    };

    private const string Suffix = "_separator";

    private static string Bare(string name) =>
        name.EndsWith(Suffix, StringComparison.OrdinalIgnoreCase) ? name[..^Suffix.Length] : name;

    /// <summary>The section's name for the launcher's language. name = the folder name with or without "_separator".</summary>
    public static string Show(string? modlistId, string name, ModOrder? order = null)
    {
        var bare = Bare(name);
        order ??= modlistId == null ? null : Addons.Order(modlistId);
        if (Loc.Lang != "en")
        {
            // a new install names the folder in Latin letters (latinFolders): the Russian launcher shows the Russian name
            if (order?.LatinInForce is { Count: > 0 } lat)
                foreach (var (ru, la) in lat)
                    if (Bare(la).Equals(bare, StringComparison.OrdinalIgnoreCase)) return Bare(ru);
            return bare;
        }
        if (order?.SeparatorsEn is { Count: > 0 } own)
            foreach (var (k, v) in own)
                if (Bare(k).Trim().Equals(bare.Trim(), StringComparison.OrdinalIgnoreCase) && v.Trim().Length > 0) return v.Trim();
        return Known.TryGetValue(bare.Trim(), out var en) ? en : bare;
    }
}
