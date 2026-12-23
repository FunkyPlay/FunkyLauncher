// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>
/// one "Before installing" window instead of a chain
/// of windows. It holds only what is not done yet, in this order: the 18+ question (where the modlist has 18+ mods), the Nexus login,
/// "show 18+ on Nexus" (only after "install it all"), then the folder path, the game files and the disk space. Once every step is done
/// the install starts by itself. This class is the window's logic, the window draws it.
/// </summary>
public static class BeforeInstall
{
    public const string Age = "age", Login = "login", NexusAdult = "nexus18", PathStep = "path", Files = "files", Disk = "disk";

    /// <summary>The Nexus page where the player turns on adult content.</summary>
    public const string NexusAdultUrl = "https://www.nexusmods.com/settings/content-blocking";

    /// <summary>What the player has now. AdultWanted: at least one 18+ mod is wanted with the answer "install it all".</summary>
    public sealed record State(bool HasAdult, string Answer, bool NexusList, bool LoggedIn, bool NexusAdultShown, bool AdultWantedIfFull,
        bool PathPlain, bool FilesMissing, bool DiskShort);

    /// <summary>The steps that still need the player, in the window's order.</summary>
    public static List<string> Open(State s)
    {
        var steps = new List<string>();
        if (s.HasAdult && s.Answer is not ("full" or "none")) steps.Add(Age);
        if (s.NexusList && !s.LoggedIn) steps.Add(Login);
        if (NeedsNexusAdult(s)) steps.Add(NexusAdult);
        if (!s.PathPlain) steps.Add(PathStep);
        if (s.FilesMissing) steps.Add(Files);
        if (s.DiskShort) steps.Add(Disk);
        return steps;
    }

    /// <summary>"Show 18+ on Nexus": only for "install it all" (or not answered yet: then it shows once the answer is "full"),
    /// only where 18+ mods are really wanted, downloaded from Nexus, and only until the player pressed "Done" once.</summary>
    public static bool NeedsNexusAdult(State s) =>
        s.HasAdult && s.NexusList && s.Answer != "none" && s.AdultWantedIfFull && !s.NexusAdultShown;

    /// <summary>The player's answer to the 18+ question, kept on this PC with the date. "none" also switches the
    /// 18+ pack off; "full" confirms the age for the 18+ pack the same way the old window did.</summary>
    public static void Answer(Settings s, Modlist m, bool full)
    {
        s.AdultAnswer = full ? "full" : "none";
        s.AdultAnsweredAt = DateTime.Now;
        if (Addons.Adult(m.Id) is { } adult)
        {
            var p = AddonService.Prefs(s, adult);
            if (full) p.ConfirmedAt = DateTime.Now;
        }
        ModChoices.SyncPacks(s, m); // "none": the 18+ pack has no wanted mod left, so it is off
        s.Save();
        AppLog.Write($"18+ answer: {(full ? "install it all" : "without 18+")}");
    }

    /// <summary>"Change" in the window or in Settings: the question is asked again.</summary>
    public static void Forget(Settings s)
    {
        s.AdultAnswer = "";
        s.AdultAnsweredAt = null;
        s.Save();
        AppLog.Write("18+ answer: the player wants to change it");
    }
}
