// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
#if !SHOTS
namespace FunkyLauncher;

/// <summary>the player's build. The shots mode (MainWindow.Shots.cs, MainWindow.ShotsShow.cs) is not built in:
/// it is only in our working build (dotnet build -p:FunkyShots=true). Here the main window sees it as always off.</summary>
public partial class MainWindow
{
    private bool _shotsMode => false;
    private double _shotBaseHeight => 800;
    public bool ShotsMode => false;
    private void SetupShots(string[] args) { }
}
#endif
