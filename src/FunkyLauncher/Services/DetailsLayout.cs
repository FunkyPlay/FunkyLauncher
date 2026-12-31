using System.Text;

namespace FunkyLauncher.Services;

/// <summary>the long description of a modlist is plain text; its section headings are shown in bold. A heading is a
/// short line of its own after an empty line (or the first one), no list mark and no full stop at its end.</summary>
public static class DetailsLayout
{
    public static List<(string Text, bool Heading)> Parts(string details)
    {
        var lines = details.Replace("\r\n", "\n").Split('\n');
        var res = new List<(string, bool)>();
        var body = new StringBuilder();
        for (var i = 0; i < lines.Length; i++)
        {
            var end = i + 1 < lines.Length ? "\n" : "";
            if (!IsHeading(lines, i)) { body.Append(lines[i]).Append(end); continue; }
            if (body.Length > 0) { res.Add((body.ToString(), false)); body.Clear(); }
            res.Add((lines[i], true));
            body.Append(end);
        }
        if (body.Length > 0) res.Add((body.ToString(), false));
        return res;
    }

    private static bool IsHeading(string[] lines, int i)
    {
        var l = lines[i].Trim();
        return l.Length is > 0 and <= 60 && i + 1 < lines.Length && (i == 0 || lines[i - 1].Trim().Length == 0)
            && !l.StartsWith('-') && !".!?:;,".Contains(l[^1]);
    }
}
