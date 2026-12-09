// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace FunkyLauncher.Services.Build;

/// <summary>What one save says about itself (№5) and whether it looks broken (№7). Free since 28.11 (Funky).</summary>
public sealed class SaveCard
{
    /// <summary>The save itself: a folder (one save = folder) or the main file.</summary>
    public string Path { get; init; } = "";
    /// <summary>Files that belong to the save and move with it (the main file + script-extender co-save).</summary>
    public List<string> Parts { get; init; } = new();
    public string Name { get; init; } = "";
    /// <summary>Who: same id = same hero (playthrough / character).</summary>
    public string HeroId { get; init; } = "";
    public string Hero { get; init; } = "";
    public int Level { get; init; }
    public string Location { get; init; } = "";
    public TimeSpan PlayTime { get; init; }
    public DateTime Date { get; init; }
    public string Extra { get; init; } = "";
    /// <summary>null = looks fine; else what is wrong.</summary>
    public string? Broken { get; init; }
    /// <summary>A picture: a png file, or raw pixels inside the save.</summary>
    public string? ShotFile { get; init; }
    public Func<BitmapSource?>? ShotPixels { get; init; }

    public BitmapSource? LoadShot(int width = 200)
    {
        try
        {
            if (ShotFile != null && File.Exists(ShotFile))
            {
                var bi = new BitmapImage();
                bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.DecodePixelWidth = width; bi.UriSource = new Uri(ShotFile); bi.EndInit();
                bi.Freeze();
                return bi;
            }
            return ShotPixels?.Invoke();
        }
        catch { return null; }
    }
}

/// <summary>
/// Reads saves of the three save formats our modlists use. Only reads, never writes.
/// One-folder-per-save (sav.dat + metadata json + screenshot.png), "FO4_SAVEGAME" .fos files with a header,
/// and compressed "BCPS" .sfs files (their file name carries hero, play time, date and level).
/// </summary>
public static class SaveReader
{
    /// <summary>All saves in the save folder, newest first.</summary>
    public static List<SaveCard> List(string? saveFolder)
    {
        var list = new List<SaveCard>();
        if (saveFolder == null || !Directory.Exists(saveFolder)) return list;
        foreach (var dir in Directory.EnumerateDirectories(saveFolder))
            if (File.Exists(System.IO.Path.Combine(dir, "sav.dat")) || Directory.EnumerateFiles(dir, "metadata*.json").Any())
                list.Add(SafeRead(dir, ReadFolderSave));
        foreach (var f in Directory.EnumerateFiles(saveFolder))
        {
            var ext = System.IO.Path.GetExtension(f).ToLowerInvariant();
            if (ext == ".fos") list.Add(SafeRead(f, ReadFos));
            else if (ext == ".sfs") list.Add(SafeRead(f, ReadSfs));
        }
        return list.OrderByDescending(s => s.Date).ToList();
    }

    private static SaveCard SafeRead(string path, Func<string, SaveCard> read)
    {
        try { return read(path); }
        catch (Exception ex)
        {
            return new SaveCard
            {
                Path = path, Parts = PartsOf(path), Name = System.IO.Path.GetFileNameWithoutExtension(path),
                Date = File.GetLastWriteTime(path), Broken = Ui.T("не читается: ", "unreadable: ") + ex.Message,
            };
        }
    }

    private static List<string> PartsOf(string path)
    {
        if (Directory.Exists(path)) return new() { path };
        var parts = new List<string> { path };
        foreach (var co in new[] { ".f4se", ".sfse" })
        {
            var c = System.IO.Path.ChangeExtension(path, co);
            if (File.Exists(c)) parts.Add(c);
        }
        return parts;
    }

    // ---------- one folder per save ----------

    private static SaveCard ReadFolderSave(string dir)
    {
        var sav = System.IO.Path.Combine(dir, "sav.dat");
        string? broken = null;
        var fi = new FileInfo(sav);
        if (!fi.Exists) broken = Ui.T("нет файла sav.dat", "sav.dat is missing");
        else if (fi.Length < 16) broken = Ui.T("пустой файл", "empty file");
        else
        {
            using var s = new FileStream(sav, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var head = new byte[4]; var tail = new byte[4];
            s.ReadExactly(head);
            s.Seek(-4, SeekOrigin.End); s.ReadExactly(tail);
            if (Encoding.ASCII.GetString(head) != "VASC") broken = Ui.T("неверное начало файла", "wrong file start");
            else if (Encoding.ASCII.GetString(tail) != "ENOD") broken = Ui.T("файл оборван (не дописан)", "file cut short (not fully written)");
        }

        var metaFile = Directory.EnumerateFiles(dir, "metadata*.json").FirstOrDefault();
        JsonElement m = default;
        var hasMeta = false;
        if (metaFile == null) broken ??= Ui.T("нет описания сохранения", "save description missing");
        else
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllBytes(metaFile));
                m = doc.RootElement.GetProperty("Data").GetProperty("metadata").Clone();
                hasMeta = true;
            }
            catch { broken ??= Ui.T("описание сохранения повреждено", "save description damaged"); }
        }

        string Str(string k) => hasMeta && m.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
        double Num(string k) => hasMeta && m.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0;

        var life = Str("lifePath") switch
        {
            "StreetKid" => Ui.T("Дитя улиц", "Streetkid"),
            "Nomad" => Ui.T("Кочевник", "Nomad"),
            "Corporate" or "Count" => Ui.T("Корпорат", "Corpo"),
            var x => x,
        };
        var gender = Str("bodyGender") == "Female" ? Ui.T("жен.", "female") : Str("bodyGender") == "Male" ? Ui.T("муж.", "male") : "";
        // the file time is local and survives backups; the text in the description ("0:24:00, 1.11.2026") is the fallback
        var date = fi.Exists ? fi.LastWriteTime
            : DateTime.TryParseExact(Str("timestampString"), "H:mm:ss, d.M.yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d
            : Directory.GetLastWriteTime(dir);
        var cred = (int)Num("streetCred");
        var diff = Str("difficulty");
        return new SaveCard
        {
            Path = dir, Parts = new() { dir }, Name = System.IO.Path.GetFileName(dir),
            HeroId = Str("playthroughID"),
            Hero = string.Join(", ", new[] { life, gender }.Where(x => x.Length > 0)),
            Level = (int)Num("level"),
            PlayTime = TimeSpan.FromSeconds(Num("playthroughTime")),
            Date = date,
            Extra = (cred > 0 ? Ui.T($"репутация {cred}", $"street cred {cred}") : "") + (diff.Length > 0 ? " · " + diff : ""),
            Broken = broken,
            ShotFile = System.IO.Path.Combine(dir, "screenshot.png"),
        };
    }

    // ---------- .fos ----------

    private static string WStr(BinaryReader r) => Encoding.UTF8.GetString(r.ReadBytes(r.ReadUInt16()));

    private static SaveCard ReadFos(string path)
    {
        using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var r = new BinaryReader(s);
        string? broken = null;
        if (s.Length < 64 || Encoding.ASCII.GetString(r.ReadBytes(12)) != "FO4_SAVEGAME")
            return Unknown(path, Ui.T("неверное начало файла", "wrong file start"));
        var headerSize = r.ReadUInt32();
        r.ReadUInt32(); // version
        r.ReadUInt32(); // save number
        var player = WStr(r);
        var level = (int)r.ReadUInt32();
        var location = WStr(r);
        var playtime = WStr(r); // already localized by the game ("0д.1ч.25м")
        WStr(r); // race
        r.ReadUInt16(); // sex
        r.ReadSingle(); r.ReadSingle(); // xp
        var ft = r.ReadInt64();
        var w = (int)r.ReadUInt32();
        var h = (int)r.ReadUInt32();
        var pixelsAt = s.Position;
        if (s.Length < pixelsAt + (long)w * h * 4 + 32) broken = Ui.T("файл оборван (не дописан)", "file cut short (not fully written)");
        var name = System.IO.Path.GetFileNameWithoutExtension(path);
        var id = FileHeroId(name);
        DateTime date;
        try { date = DateTime.FromFileTime(ft); } catch { date = File.GetLastWriteTime(path); }
        return new SaveCard
        {
            Path = path, Parts = PartsOf(path), Name = name, HeroId = id,
            Hero = player.Length > 0 ? player : Ui.T("Герой ", "Hero ") + id, Level = level, Location = location,
            Date = date, PlayTime = FosTime(playtime), Broken = broken,
            ShotPixels = w is > 0 and <= 4096 && h is > 0 and <= 4096 && broken == null ? () => FosShot(path, pixelsAt, w, h) : null,
        };
    }

    /// <summary>Play time text of a .fos ("0д.1ч.25м." / "0d.1h.25m."): days, hours, minutes are the first three numbers.</summary>
    private static TimeSpan FosTime(string s)
    {
        var n = Regex.Matches(s, @"\d+").Select(x => int.Parse(x.Value)).ToList();
        return n.Count >= 3 ? new TimeSpan(n[0], n[1], n[2], 0) : TimeSpan.Zero;
    }

    /// <summary>The picture inside a .fos: w×h RGBA right after the header.</summary>
    private static BitmapSource? FosShot(string path, long at, int w, int h)
    {
        using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        s.Seek(at, SeekOrigin.Begin);
        var px = new byte[w * h * 4];
        s.ReadExactly(px);
        for (var i = 0; i < px.Length; i += 4) { (px[i], px[i + 2]) = (px[i + 2], px[i]); px[i + 3] = 255; } // RGBA → BGRA, opaque
        var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4);
        bmp.Freeze();
        return bmp;
    }

    // ---------- .sfs ----------

    // Save12_4ACCBA55M526579_001558_20260928195404_34_6_4  |  Save1_B47B0A8F_506C61796572_000007_20261113152541_1_0_4
    private static readonly Regex SfsName = new(@"^[A-Za-z]+\d+_(?<id>[0-9A-F]{8})[^_]*(?:_(?<hex>[0-9A-F]+))?_(?<t>\d{6})_(?<d>\d{14})_(?<lvl>\d+)_", RegexOptions.Compiled);

    private static SaveCard ReadSfs(string path)
    {
        var fi = new FileInfo(path);
        string? broken = null;
        using (var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            var head = new byte[4];
            if (s.Length < 0x48) broken = Ui.T("пустой файл", "empty file");
            else { s.ReadExactly(head); if (Encoding.ASCII.GetString(head) != "BCPS") broken = Ui.T("неверное начало файла", "wrong file start"); }
        }
        var name = System.IO.Path.GetFileNameWithoutExtension(path);
        var m = SfsName.Match(name);
        if (!m.Success) return new SaveCard { Path = path, Parts = PartsOf(path), Name = name, Date = fi.LastWriteTime, Broken = broken, HeroId = FileHeroId(name) };
        var hero = m.Groups["hex"].Success ? HexText(m.Groups["hex"].Value) : "";
        var t = m.Groups["t"].Value; // hhhhmm
        var date = DateTime.TryParseExact(m.Groups["d"].Value, "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : fi.LastWriteTime;
        return new SaveCard
        {
            Path = path, Parts = PartsOf(path), Name = name, HeroId = m.Groups["id"].Value,
            Hero = hero.Length > 0 ? hero : Ui.T("Герой ", "Hero ") + m.Groups["id"].Value,
            Level = int.Parse(m.Groups["lvl"].Value),
            PlayTime = TimeSpan.FromHours(int.Parse(t[..4])) + TimeSpan.FromMinutes(int.Parse(t[4..])),
            Date = date, Broken = broken,
        };
    }

    private static string FileHeroId(string name)
    {
        var m = Regex.Match(name, @"^[A-Za-z]+\d+_(?<id>[0-9A-F]{8})");
        return m.Success ? m.Groups["id"].Value : "";
    }

    private static string HexText(string hex)
    {
        try { return hex.Length % 2 == 0 ? Encoding.UTF8.GetString(Convert.FromHexString(hex)) : ""; } catch { return ""; }
    }

    private static SaveCard Unknown(string path, string broken) => new()
    {
        Path = path, Parts = PartsOf(path), Name = System.IO.Path.GetFileNameWithoutExtension(path),
        Date = File.GetLastWriteTime(path), Broken = broken, HeroId = FileHeroId(System.IO.Path.GetFileNameWithoutExtension(path)),
    };
}
