// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.Net;
using System.Net.Http;

namespace FunkyLauncher.Core;

/// <summary>
/// Developer tests only (02.12, the Atomic update test): FUNKYLAUNCHER_ADDONS_LOCAL=&lt;a repository folder&gt; makes the
/// launcher read the catalog, the packs and the addons files (dictionaries, own.zip) from that local folder instead of
/// GitHub — a test branch then needs no push. Off in the Nexus version and when the variable is empty or the folder missing.
/// </summary>
public static class DevLocal
{
    private const string RawPrefix = "https://raw.githubusercontent.com/FunkyPlay/FunkyLauncher/";

    public static string? Root =>
        !AppConfig.NexusEdition && Environment.GetEnvironmentVariable("FUNKYLAUNCHER_ADDONS_LOCAL") is { Length: > 0 } d && Directory.Exists(d) ? d : null;

    /// <summary>An HttpClient handler that answers our raw GitHub addresses from the local folder (others go to the network).</summary>
    public static HttpMessageHandler Handler() => Root is { } r ? new LocalHandler(r) : new HttpClientHandler();

    /// <summary>The local copy of addons/&lt;path&gt; (own.zip …), or null.</summary>
    public static Stream? OpenAddon(string path)
    {
        if (Root is not { } r) return null;
        var f = Path.Combine(r, "addons", path.Replace('/', Path.DirectorySeparatorChar));
        return File.Exists(f) ? File.OpenRead(f) : null;
    }

    private sealed class LocalHandler(string root) : HttpClientHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var url = request.RequestUri?.ToString() ?? "";
            if (!url.StartsWith(RawPrefix, StringComparison.OrdinalIgnoreCase)) return await base.SendAsync(request, token);
            var rest = url[RawPrefix.Length..];
            var slash = rest.IndexOf('/'); // skip the branch or commit
            var rel = Uri.UnescapeDataString(slash >= 0 ? rest[(slash + 1)..] : rest).Replace('/', Path.DirectorySeparatorChar);
            var file = Path.GetFullPath(Path.Combine(root, rel));
            if (!file.StartsWith(Path.GetFullPath(root), StringComparison.OrdinalIgnoreCase) || !File.Exists(file))
                return new HttpResponseMessage(HttpStatusCode.NotFound) { RequestMessage = request };
            return new HttpResponseMessage(HttpStatusCode.OK) { RequestMessage = request, Content = new ByteArrayContent(await File.ReadAllBytesAsync(file, token)) };
        }
    }
}
