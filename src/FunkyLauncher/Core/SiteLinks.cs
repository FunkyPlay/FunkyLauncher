namespace FunkyLauncher.Core;

/// <summary>Our site and channels, in the launcher's language.</summary>
public static class SiteLinks
{
    private static bool En => Loc.Lang == "en";

    public static string Home => En ? "https://funkylauncher.com/en/" : "https://funkylauncher.com/";

    /// <summary>the "About" page.</summary>
    public static string About => En ? "https://funkylauncher.com/en/about/" : "https://funkylauncher.com/o-proekte/";

    /// <summary>the privacy policy part for "For mod authors".</summary>
    public static string AuthorsPrivacy => En ? "https://funkylauncher.com/legal.html#mod-authors-en" : "https://funkylauncher.com/legal.html#mod-authors";

    public static string Telegram => En ? "https://t.me/FunkyLauncher" : "https://t.me/FunkyPlayTV";

    public static string YouTube => En
        ? "https://www.youtube.com/channel/UCAYFhRSFcRDeRWVbHe5XPEw"
        : "https://www.youtube.com/@FunkyPlayTV";

    /// <summary>The modlist's page on the site, or null when there is none yet.</summary>
    public static string? Modlist(string title)
    {
        var slug = title.Trim().ToLowerInvariant().Replace(' ', '-');
        return slug is "neon-nights" or "atomic-nights" or "nova-nights" ? Home + slug + "/" : null;
    }
}
