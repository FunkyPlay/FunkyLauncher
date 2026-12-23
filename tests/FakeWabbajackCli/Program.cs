// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
// A fake wabbajack-cli for the launcher's tests. Each call takes the first line of script.txt (next to the exe) and
// answers the way Wabbajack 4.3.2.2 does; every call is written to calls.txt. The error lines are copied from real
// Wabbajack logs ("Http Error <status> - <reason>" is its HttpException).
var dir = AppContext.BaseDirectory;
var script = Path.Combine(dir, "script.txt");
var lines = File.Exists(script) ? File.ReadAllLines(script).ToList() : new List<string>();
var mode = lines.Count > 0 ? lines[0] : "net";
if (lines.Count > 0) File.WriteAllLines(script, lines.Skip(1));
File.AppendAllText(Path.Combine(dir, "calls.txt"), mode + "\n");
var o = Array.IndexOf(args, "-o");
var outFile = o >= 0 ? args[o + 1] : "";
const string Start = "Downloading Nexus File: Cyberpunk2077|1|2";
static int Http(string status, string reason)
{
    Console.WriteLine(Start);
    Console.WriteLine($"[ERROR] (Wabbajack.Downloaders.NexusDownloader) HttpException: Wabbajack.Networking.Http.HttpException: Http Error {status} - {reason}");
    return 1;
}
switch (mode.Split(':')[0])
{
    case "ok": File.WriteAllBytes(outFile, new byte[int.Parse(mode.Split(':')[1])]); Console.WriteLine("Download complete"); return 0;
    case "wrong": File.WriteAllBytes(outFile, new byte[3]); Console.WriteLine("Download complete"); return 0;
    case "premium":
        Console.WriteLine("Unhandled exception: Wabbajack.Downloaders.Interfaces.ManualDownloadRequiredException: x must be downloaded manually from <url> Nexus Premium is required for automatic downloads");
        return 1;
    case "other": Console.WriteLine("Unhandled exception: System.InvalidOperationException: something odd"); return 1;
    case "gone": return Http("NotFound", "Not Found");
    case "expired": return Http("Unauthorized", "Unauthorized");
    case "limit": return Http("TooManyRequests", "Too Many Requests");
    case "server": return Http("InternalServerError", "Internal Server Error");
    case "gone2":
        Console.WriteLine(Start);
        Console.WriteLine("System.Net.Http.HttpRequestException: Response status code does not indicate success: 404 (Not Found).");
        return 1;
    default:
        Console.WriteLine(Start);
        Console.WriteLine("System.Net.Http.HttpRequestException: An error occurred while sending the request. The connection was reset");
        return 1;
}
