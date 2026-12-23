// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Text.RegularExpressions;

namespace FunkyLauncher.Services;

/// <summary>
///
/// a file the player downloads from its author's page. Which file came is decided by its own name, before it is saved:
/// the page's biggest button gives "Starfield.part1.rar.torrent", and the launcher used to save it as "Starfield.part1.rar"
/// and then to call the right name a wrong file.
/// </summary>
public static class SiteFile
{
    public enum Verdict { Take, Torrent, Wrong, Already }

    /// <summary>The name without the browser's " (1)" for a second copy.</summary>
    public static string Clean(string name) => Regex.Replace(Path.GetFileName(name.Trim()), @"\s*\(\d+\)(?=\.[^.]+$)", "");

    /// <param name="total">The size the site gives for the file; 0 or less = not known.</param>
    public static (Verdict What, ManualItem? Item) Match(IReadOnlyList<ManualItem> items, ManualItem current, string suggested, long total)
    {
        var name = Clean(suggested);
        var page = items.Where(i => i.Url == current.Url).ToList();
        var pending = page.Where(i => !i.Done).ToList();
        if (page.FirstOrDefault(i => i.ArchiveName.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } same)
            return same.Done ? (Verdict.Already, same) : (Verdict.Take, same);
        if (name.EndsWith(".torrent", StringComparison.OrdinalIgnoreCase)) return (Verdict.Torrent, null);
        if (page.Any(i => i.SkipFile != null && i.SkipFile.Equals(name, StringComparison.OrdinalIgnoreCase))) return (Verdict.Wrong, null);
        // a file whose name nobody could know before: the browser's name is taken and remembered
        if (pending.FirstOrDefault(i => i.ArchiveName.Length == 0) is { } unnamed) return (Verdict.Take, unnamed);
        // the site renamed it: the exact size tells (two parts of one size: the one the player is asked for)
        if (total > 0)
        {
            if (current.Size == total) return (Verdict.Take, current);
            if (pending.Where(i => i.Size == total).ToList() is { Count: 1 } one) return (Verdict.Take, one[0]);
            return pending.Any(i => i.Size <= 0) ? (Verdict.Take, current) : (Verdict.Wrong, null);
        }
        // no size from the site: the same kind of file is let in, its size is checked when it is saved
        return Path.GetExtension(name).Equals(Path.GetExtension(current.ArchiveName), StringComparison.OrdinalIgnoreCase)
            ? (Verdict.Take, current) : (Verdict.Wrong, null);
    }

    /// <summary>"2 ГБ", "1.88 ГБ": as the page shows it (1 GB = 1024³).</summary>
    public static string Size(long bytes, string lang)
    {
        var (v, ru, en) = bytes >= 1L << 30 ? (bytes / (double)(1L << 30), "ГБ", "GB") : bytes >= 1L << 20 ? (bytes / (double)(1L << 20), "МБ", "MB")
            : (Math.Max(1, bytes / 1024.0), "КБ", "KB");
        return v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " " + (lang == "en" ? en : ru);
    }

    /// <summary>
    /// What to press next on the page, drawn as a yellow outline around the site's own button. Only this window's picture of the
    /// page: nothing is pressed, hidden or sent. the line runs inside the button's own edge (covers nothing of the site's)
    /// and goes once the player has pressed the button; of the page only the file's name and its buttons are read, and only here. Answers "row", "noauth", "wait", "arrow", "file", or "" when the page looks different.
    /// </summary>
    public static string MarkScript(string fileName) => "(function(n){try{" +
        "var f=[].slice.call(document.querySelectorAll('pg-file')).filter(function(e){return (e.getAttribute('data-name')||'').trim()===n;})[0];" +
        "if(!f)return '';" +
        "var seen=function(e){return !!e&&e.getClientRects().length>0&&getComputedStyle(e).visibility!=='hidden';};" +
        "var btn=function(t){return [].slice.call(f.querySelectorAll('button,a')).filter(function(b){return seen(b)&&b.textContent.replace(/\\s+/g,' ').trim().toLowerCase()===t;})[0];};" +
        "var k='',e=btn('скачать файл');" +
        "if(e)k='file';" +
        "else if(seen(e=f.querySelector('.dropdown-toggle')))k='arrow';" +
        "else if(e=btn('скачать без авторизации'))k='noauth';" +
        "else if(seen(e=f.querySelector('.js-download-box')))k='wait';" +
        "else if(seen(e=f.querySelector('.file-download-box-min')))k='row';" +
        "else return '';" +
        "if(window.__flEl!==e||window.__flKind!==k){" +
        "if(window.__flEl){window.__flEl.style.outline='';window.__flEl.style.outlineOffset='';}" +
        "window.__flEl=e;window.__flKind=k;" +
        "if(k!=='wait'){e.style.outline='3px solid #FFC83D';e.style.outlineOffset='-3px';" +
        "e.addEventListener('click',function(){e.style.outline='';e.style.outlineOffset='';},{once:true,capture:true,passive:true});}" +
        "e.scrollIntoView({block:'center'});}" +
        "return k;}catch(x){return '';}})(" + System.Text.Json.JsonSerializer.Serialize(fileName) + ")";
}
