// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>
/// (a player's 3.6 GB download broke off and started again from zero): one way to download a big file for every
/// place that fetches one itself (.wabbajack, Wabbajack, Mod Organizer 2, GTA files, the launcher update, FunkyPatcher).
/// The file grows in "&lt;target&gt;.part"; after a break it is continued with a Range request from the bytes already there,
/// up to <see cref="Tries"/> times with growing pauses. A connection that sends nothing for <see cref="IdleSeconds"/> counts as
/// a break. The size is checked at the end (the server's size, or the expected one when the caller knows it); a short file
/// is never taken as done. When every try fails the .part stays on disk, so the next "Continue" goes on from there.
/// </summary>
public static class Downloader
{
    public const int Tries = 6;
    public const int IdleSeconds = 60;

    /// <param name="expectedSize">The size the file must have, 0 when unknown (then the server's size is used).</param>
    /// <param name="progress">(bytes so far, whole size or 0)</param>
    /// <param name="shown">The name in the message to the player (default: the file name).</param>
    /// <param name="canContinue">false where there is no "Continue" button (the launcher update, FunkyPatcher): a short message.</param>
    public static async Task GetFileAsync(string url, string target, long expectedSize, Action<long, long>? progress, CancellationToken token,
        string? shown = null, bool canContinue = true)
    {
        SafeFile.CreateDir(Path.GetDirectoryName(Path.GetFullPath(target))!);
        var part = target + ".part";
        var name = Path.GetFileName(target);
        var total = expectedSize;
        long have = 0;
        Exception? last = null;
        using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan }; // time limits are per step below
        http.DefaultRequestHeaders.UserAgent.ParseAdd("FunkyLauncher");

        for (var attempt = 1; attempt <= Tries; attempt++)
        {
            have = File.Exists(part) ? new FileInfo(part).Length : 0;
            if (total > 0 && have > total) { SafeFile.Delete(part); have = 0; } // not the same file any more
            if (total > 0 && have == total) { last = null; break; }       // a .part that is already whole
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                if (have > 0) req.Headers.Range = new RangeHeaderValue(have, null);
                using var headers = CancellationTokenSource.CreateLinkedTokenSource(token);
                headers.CancelAfter(TimeSpan.FromSeconds(IdleSeconds));
                HttpResponseMessage resp;
                try { resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, headers.Token); }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { throw new IOException($"no answer for {IdleSeconds} s"); }
                using (resp)
                {
                    if (have > 0 && resp.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
                    {
                        // the part may already be the whole file; otherwise the file on the server changed: start again
                        if (resp.Content.Headers.ContentRange?.Length is long whole && whole == have) { total = have; last = null; break; }
                        SafeFile.Delete(part);
                        last = new IOException("the file on the server changed");
                        continue;
                    }
                    if ((int)resp.StatusCode is >= 400 and < 500 and not 408 and not 429)
                        throw new HttpRequestException($"{(int)resp.StatusCode} {resp.ReasonPhrase}", null, resp.StatusCode); // no point in trying again
                    resp.EnsureSuccessStatusCode();
                    var range = resp.Content.Headers.ContentRange;
                    var append = have > 0 && resp.StatusCode == HttpStatusCode.PartialContent && range?.From == have;
                    if (!append) have = 0; // the server ignored the Range: the whole file comes again
                    var serverSize = append ? range?.Length ?? 0 : resp.Content.Headers.ContentLength ?? 0;
                    if (total <= 0) total = serverSize;
                    await using var src = await resp.Content.ReadAsStreamAsync(token);
                    await using var dst = SafeFile.Open(part, append ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, FileOptions.Asynchronous);
                    var buf = new byte[1 << 16];
                    while (true)
                    {
                        using var idle = CancellationTokenSource.CreateLinkedTokenSource(token);
                        idle.CancelAfter(TimeSpan.FromSeconds(IdleSeconds));
                        int n;
                        try { n = await src.ReadAsync(buf, idle.Token); }
                        catch (OperationCanceledException) when (!token.IsCancellationRequested) { throw new IOException($"no data for {IdleSeconds} s"); }
                        if (n == 0) break;
                        await dst.WriteAsync(buf.AsMemory(0, n), token);
                        have += n;
                        progress?.Invoke(have, total);
                    }
                }
                if (total <= 0 || have == total) { last = null; total = have; break; }
                last = new IOException($"the connection closed at {have} of {total} bytes");
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (HttpRequestException ex) when (ex.StatusCode is { } c && (int)c is >= 400 and < 500 and not 408 and not 429)
            {
                AppLog.Write($"download {name}: {ex.Message}, not trying again");
                throw;
            }
            catch (Exception ex) when (ex is IOException or HttpRequestException) { last = ex; }

            AppLog.Write($"download {name}: try {attempt} of {Tries} broke off at {have} of {total} bytes: {last?.Message}");
            if (attempt < Tries) await Task.Delay(TimeSpan.FromSeconds(Math.Min(30, 2 << attempt)), token);
        }

        if (last != null || (total > 0 && new FileInfo(part).Length != total))
        {
            AppLog.Write($"download {name}: gave up after {Tries} tries, {have} of {total} bytes kept in {part}");
            throw new PlayerError(Loc.F(canContinue ? "dl.err.broken" : "dl.err.broken.short", shown ?? name, Tries, Size(have), Size(total)), last);
        }
        SafeFile.Move(part, target, true);
        AppLog.Write($"download {name}: done, {total} bytes");
    }

    /// <summary>"3,6 ГБ" / "750 МБ" — for the message shown to the player.</summary>
    private static string Size(long bytes) => bytes <= 0 ? "?" : bytes >= 1L << 30
        ? Loc.F("dl.size.gb", Math.Round(bytes / (double)(1L << 30), 1))
        : Loc.F("dl.size.mb", Math.Max(1, bytes >> 20));
}
