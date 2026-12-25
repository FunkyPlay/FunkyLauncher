// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace FunkyLauncher.Core;

/// <summary>
/// the lists in addons/ carry our working notes (who decided what, chats, paths on our PCs).
/// The launcher never reads them; they must not reach players. <see cref="Scrub"/> takes them out of a list: for the release tree
/// (tests: FL_SCRUB_ADDONS=&lt;folder&gt) and for every copy the launcher downloads. Fields the launcher reads stay: the GTA
/// install step's "note" (shown in the GTA window) and a translation delta's "source" (a SHA-256).
/// </summary>
public static class PublicData
{
    /// <summary>Working notes: removed wherever they are.</summary>
    public static readonly HashSet<string> NoteKeys = new(StringComparer.Ordinal)
    {
        "notes", "changes", "checkNote", "coreNote", "officialNote", "ruPlusNote", "iniNote", "adultNote", "mapNote",
        "legal", "ruSource", "blockedReason", "why", "rules", "nveFiles", "hiddenWhy", "loadNote",
    };

    private static readonly Regex Sha = new("^[0-9a-fA-F]{64}$");
    private static readonly JsonSerializerOptions Out = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The list without our notes; the same text when there was nothing to take out (or it is no JSON).</summary>
    public static string Scrub(string json)
    {
        JsonNode? root;
        try { root = JsonNode.Parse(json); } catch { return json; }
        if (root == null || !Clean(root, null)) return json;
        return root.ToJsonString(Out);
    }

    /// <summary>True if something was taken out.</summary>
    private static bool Clean(JsonNode node, string? parentKey)
    {
        var changed = false;
        if (node is JsonObject o)
        {
            foreach (var (k, v) in o.ToList())
            {
                var drop = NoteKeys.Contains(k)
                    // "note": only the GTA install step's is read (Install.Note, a {ru, en} text)
                    || (k == "note" && !(parentKey == "install" && v is JsonObject))
                    // "hold": the launcher reads only that it is there; why a mod waits is our note
                    || (k == "reason" && parentKey == "hold")
                    // "source": only a translation delta's SHA-256 is read
                    || (k == "source" && !(v is JsonValue sv && sv.TryGetValue<string>(out var s) && Sha.IsMatch(s)));
                if (drop) { o.Remove(k); changed = true; continue; }
                if (v != null && Clean(v, k)) changed = true;
            }
        }
        else if (node is JsonArray a)
            foreach (var x in a)
                if (x != null && Clean(x, parentKey)) changed = true;
        return changed;
    }

}
