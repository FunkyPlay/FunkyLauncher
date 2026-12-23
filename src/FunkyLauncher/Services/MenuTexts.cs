// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO;
using System.Text;
using System.Text.Json;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>
/// the Russian text of a few mods' settings menus
/// (MCM config.json, keybinds.json). On the player's PC only: the author's file from the mod he installed must be exactly the known
/// one (SHA-256); only the text fields we list are replaced (captions, help, option names), every other byte stays; the result must be
/// exactly the known file too and goes into our own folder, which MO2 puts above the author's mod. We hold only our Russian text.
/// </summary>
public static class MenuTexts
{
    private static readonly HashSet<string> TextFields = new(StringComparer.Ordinal) { "displayName", "pageDisplayName", "text", "help", "desc" };

    /// <summary>A path we may replace: a caption field, or an item of valueOptions/options.</summary>
    internal static bool Allowed(string path)
    {
        var s = path.Split('/');
        if (s.Length == 0) return false;
        if (TextFields.Contains(s[^1])) return true;
        return s.Length >= 2 && s[^1].Length > 0 && s[^1].All(char.IsAsciiDigit) && s[^2] is "options" or "valueOptions";
    }

    /// <summary>Our text as a JSON string: quotes, backslashes and control characters escaped, the rest as UTF-8.</summary>
    internal static string Quote(string text)
    {
        var b = new StringBuilder("\"");
        foreach (var c in text)
            b.Append(c switch
            {
                '"' => "\\\"", '\\' => "\\\\", '\n' => "\\n", '\r' => "\\r", '\t' => "\\t",
                < ' ' => $"\\u{(int)c:x4}", _ => c.ToString(),
            });
        return b.Append('"').ToString();
    }

    /// <summary>The author's file with the string values at <paramref name="texts"/>' paths replaced, nothing else touched.
    /// A path that is not there, not a string or not allowed: an error (the file is not what the table was made for).</summary>
    public static byte[] Replace(byte[] json, IReadOnlyDictionary<string, string> texts)
    {
        if (texts.Keys.FirstOrDefault(p => !Allowed(p)) is { } bad) throw new InvalidDataException("not a text field: " + bad);
        var start = json.Length >= 3 && json[0] == 0xEF && json[1] == 0xBB && json[2] == 0xBF ? 3 : 0;
        var r = new Utf8JsonReader(json.AsSpan(start), new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        var path = new List<string>(); var index = new List<int>(); string? prop = null;
        var found = new List<(int At, int Len, string Text)>();
        string Here(string last) => string.Join("/", path.Append(last).Where(x => x.Length > 0));
        string NextName()
        {
            if (index.Count > 0 && index[^1] >= 0) { var i = index[^1]++; return i.ToString(); }
            return prop ?? "";
        }
        while (r.Read())
        {
            switch (r.TokenType)
            {
                case JsonTokenType.PropertyName: prop = r.GetString(); break;
                case JsonTokenType.StartObject: case JsonTokenType.StartArray:
                    path.Add(path.Count == 0 && index.Count == 0 ? "" : NextName());
                    index.Add(r.TokenType == JsonTokenType.StartArray ? 0 : -1); prop = null; break;
                case JsonTokenType.EndObject: case JsonTokenType.EndArray:
                    path.RemoveAt(path.Count - 1); index.RemoveAt(index.Count - 1); prop = null; break;
                default:
                    var name = Here(NextName());
                    if (r.TokenType == JsonTokenType.String && texts.TryGetValue(name, out var t))
                        found.Add(((int)r.TokenStartIndex + start, r.ValueSpan.Length + 2, t));
                    prop = null; break;
            }
        }
        if (found.Count != texts.Count) throw new InvalidDataException($"{texts.Count - found.Count} of the texts' places are not in the file");
        var o = new MemoryStream(); var at = 0;
        foreach (var (pos, len, text) in found.OrderBy(f => f.At))
        {
            o.Write(json, at, pos - at);
            o.Write(Encoding.UTF8.GetBytes(Quote(text)));
            at = pos + len;
        }
        o.Write(json, at, json.Length - at);
        return o.ToArray();
    }

    /// <summary>Makes the copies wanted now; <paramref name="kept"/> gets their paths in our folder. Returns how many stayed English
    /// though their mod is on (another version of the mod).</summary>
    internal static int Make(string installDir, TranslationDeltas td, HashSet<string> on, ICollection<string> kept, CancellationToken token)
    {
        var failed = 0;
        foreach (var x in td.Menus.Where(x => on.Contains(x.ModFolder)))
        {
            token.ThrowIfCancellationRequested();
            var why = "";
            try
            {
                var dst = Path.Combine(installDir, "mods", td.Folder, x.File.Replace('/', Path.DirectorySeparatorChar));
                var src = Path.Combine(installDir, "mods", x.ModFolder, x.File.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(dst) && RecordDelta.Sha256(File.ReadAllBytes(dst)) == x.Result) { kept.Add(x.File); continue; }
                if (!File.Exists(src)) why = "the mod's file is not there";
                else if (File.ReadAllBytes(src) is var b && RecordDelta.Sha256(b) != x.Source) why = "the mod's file is another version";
                else if (Replace(b, x.Texts.ToDictionary(t => t.Path, t => t.Text, StringComparer.Ordinal)) is var res && RecordDelta.Sha256(res) != x.Result)
                    why = "the result is not the checked file";
                else
                {
                    SafeFile.CreateDir(Path.GetDirectoryName(dst)!);
                    var tmp = dst + ".funkytmp";
                    SafeFile.WriteAllBytes(tmp, res);
                    SafeFile.Move(tmp, dst, true);
                    kept.Add(x.File); continue;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { why = ex.Message; }
            failed++; AppLog.Write($"menu texts {x.ModFolder}/{x.File}: stays English ({why})");
        }
        return failed;
    }
}
