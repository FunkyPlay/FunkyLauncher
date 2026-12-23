// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
namespace FunkyLauncher.Core;

/// <summary>the shots mode (--shots, pictures for the design team) is built only into our working build:
/// dotnet build -p:FunkyShots=true. The player's build has none of its code, and --shots does nothing there.</summary>
internal static class DevShots
{
#if SHOTS
    public static bool On => Environment.GetCommandLineArgs().Any(a => a.Equals("--shots", StringComparison.OrdinalIgnoreCase));
#else
    public static bool On => false;
#endif
}
