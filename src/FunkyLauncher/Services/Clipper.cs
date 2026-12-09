// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Diagnostics;
using System.Globalization;

namespace FunkyLauncher.Services;

/// <summary>Cuts a piece out of a video with the downloaded FFmpeg. The source file is only read, never changed.</summary>
public static class Clipper
{
    // 06.12: an English launcher makes "Funky Clips" / "Funky Frames"; a folder already there (Russian or English) stays in use
    public static string ClipsDir => Pick(Environment.SpecialFolder.MyVideos, "Funky Отрывки", "Funky Clips");
    public static string FramesDir => Pick(Environment.SpecialFolder.MyPictures, "Funky Кадры", "Funky Frames");

    private static string Pick(Environment.SpecialFolder root, string ru, string en)
    {
        var dir = Environment.GetFolderPath(root);
        string r = Path.Combine(dir, ru), e = Path.Combine(dir, en);
        if (Directory.Exists(r)) return r;
        if (Directory.Exists(e)) return e;
        return Core.Loc.Lang == "en" ? e : r;
    }

    /// <summary>The folder name shown next to a recording: our own folder in the launcher's language.</summary>
    public static string FolderLabel(DirectoryInfo? d)
    {
        if (d == null) return "";
        if (d.FullName.TrimEnd('\\').Equals(ClipsDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return Core.Loc.Lang == "en" ? "Funky Clips" : "Funky Отрывки";
        return d.Name;
    }

    /// <summary>Folders where games and Windows put recordings (NVIDIA ShadowPlay, Xbox Game Bar), plus our clips.</summary>
    public static IEnumerable<string> RecordingFolders()
    {
        var videos = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
        foreach (var d in new[] { Path.Combine(videos, "NVIDIA"), Path.Combine(videos, "Captures"), Path.Combine(videos, "Radeon ReLive"), ClipsDir })
            if (Directory.Exists(d)) yield return d;
    }

    public static readonly string[] VideoExt = { ".mp4", ".mkv", ".mov", ".avi", ".webm", ".m4v", ".wmv", ".ts", ".flv" };

    public static List<FileInfo> Recordings(int max = 300)
    {
        var list = new List<FileInfo>();
        foreach (var d in RecordingFolders())
        {
            try
            {
                list.AddRange(new DirectoryInfo(d).EnumerateFiles("*", SearchOption.AllDirectories)
                    .Where(f => VideoExt.Contains(f.Extension.ToLowerInvariant()) && f.Length > 0));
            }
            catch { /* a folder we can't read */ }
        }
        return list.OrderByDescending(f => f.LastWriteTime).Take(max).ToList();
    }

    /// <summary>A time typed by hand: "20", "0:20", "1:05.5", "1:02:03" (a comma works as the point). Null = not a time.</summary>
    public static double? ParseStamp(string text)
    {
        var parts = text.Trim().Replace(',', '.').Split(':');
        if (parts.Length > 3) return null;
        double total = 0;
        for (var i = 0; i < parts.Length; i++)
        {
            var last = i == parts.Length - 1;
            if (!double.TryParse(parts[i], System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture, out var n)) return null;
            if (!last && n != Math.Floor(n)) return null;  // only the seconds have a fraction
            if (i > 0 && n >= 60) return null;              // 1:75 is not a time
            total = total * 60 + n;
        }
        return total;
    }

    public static string Stamp(double s) => TimeSpan.FromSeconds(Math.Max(0, s)).ToString(s >= 3600 ? @"h\:mm\:ss\.ff" : @"m\:ss\.ff");

    /// <summary>
    /// fast = stream copy (seconds, 1:1 quality, edges snap to the nearest key frame);
    /// otherwise re-encode with H.264/AAC (frame-accurate).
    /// </summary>
    public static async Task<string> CutAsync(string input, double start, double end, bool fast, bool mute, CancellationToken ct)
    {
        Directory.CreateDirectory(ClipsDir);
        var ext = fast ? Path.GetExtension(input).ToLowerInvariant() : ".mp4";
        var name = $"{Path.GetFileNameWithoutExtension(input)} {Stamp(start).Replace(':', '.')}-{Stamp(end).Replace(':', '.')}{(fast ? "" : Core.Loc.Lang == "en" ? " exact" : " точно")}";
        var output = Path.Combine(ClipsDir, name + ext);
        for (var i = 2; File.Exists(output); i++) output = Path.Combine(ClipsDir, $"{name} ({i}){ext}");

        string F(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        var args = new List<string> { "-hide_banner", "-loglevel", "error", "-y", "-ss", F(start), "-i", input, "-t", F(end - start), "-map", "0:v:0", "-map", "0:a?" };
        if (fast) args.AddRange(new[] { "-c", "copy", "-avoid_negative_ts", "make_zero" });
        else args.AddRange(new[] { "-c:v", "libx264", "-preset", "veryfast", "-crf", "18", "-pix_fmt", "yuv420p", "-c:a", "aac", "-b:a", "192k", "-movflags", "+faststart" });
        if (mute) args.Add("-an");
        args.Add(output);

        await RunAsync(args, output, ct);
        return output;
    }

    /// <summary>
    /// A vertical 1080×1920 Shorts of the piece (Funky 05.12). <paramref name="crop"/> = the 9:16 frame he placed, in the
    /// video's pixels (the sides are cut off); null = the whole picture in the middle over a blurred copy of itself.
    /// </summary>
    /// <summary>Shorts 1080×1920. crop = the frame Funky placed (video pixels). A 9:16 frame fills the screen; a wider one
    /// goes across the whole width unstretched, with a blurred copy of the same piece above and below (Funky 05.12).
    /// No frame = the whole picture that way.</summary>
    public static async Task<string> ShortsAsync(string input, double start, double end, (int X, int Y, int W, int H)? crop, bool mute, CancellationToken ct)
    {
        Directory.CreateDirectory(ClipsDir);
        var name = $"{Path.GetFileNameWithoutExtension(input)} {Stamp(start).Replace(':', '.')}-{Stamp(end).Replace(':', '.')} shorts{(crop == null ? (Core.Loc.Lang == "en" ? " margins" : " поля") : "")}";
        var output = Path.Combine(ClipsDir, name + ".mp4");
        for (var i = 2; File.Exists(output); i++) output = Path.Combine(ClipsDir, $"{name} ({i}).mp4");
        string F(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        const string blur = "split=2[a][b];[a]scale=1080:1920:force_original_aspect_ratio=increase,crop=1080:1920,boxblur=24:2[bg];"
            + "[b]scale=1080:-2:flags=lanczos[fg];[bg][fg]overlay=(W-w)/2:(H-h)/2,setsar=1[v]";
        var filter = crop is not { } c ? "[0:v:0]" + blur
            : c.W * 16 <= c.H * 9 * 1.01 // 9:16 (an even-pixel hair off at most)
                ? $"[0:v:0]crop={c.W}:{c.H}:{c.X}:{c.Y},scale=1080:1920:flags=lanczos,setsar=1[v]"
                : $"[0:v:0]crop={c.W}:{c.H}:{c.X}:{c.Y}," + blur;
        var args = new List<string> { "-hide_banner", "-loglevel", "error", "-y", "-ss", F(start), "-i", input, "-t", F(end - start),
            "-filter_complex", filter, "-map", "[v]", "-map", "0:a?",
            "-c:v", "libx264", "-preset", "veryfast", "-crf", "18", "-pix_fmt", "yuv420p", "-c:a", "aac", "-b:a", "192k", "-movflags", "+faststart" };
        if (mute) args.Add("-an");
        args.Add(output);
        await RunAsync(args, output, ct);
        return output;
    }

    private static async Task RunAsync(List<string> args, string output, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(PlayerEngine.Ffmpeg) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        _ = p.StandardOutput.ReadToEndAsync(ct);
        var err = await p.StandardError.ReadToEndAsync(ct);
        await p.WaitForExitAsync(ct);
        if (p.ExitCode != 0 || !File.Exists(output) || new FileInfo(output).Length == 0)
        {
            try { if (File.Exists(output)) File.Delete(output); } catch { }
            throw new InvalidOperationException(err.Trim().Split('\n').LastOrDefault() ?? "ffmpeg");
        }
    }
}
