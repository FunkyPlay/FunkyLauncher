# Release check: the shots mode (--shots, pictures for the design team, with its made-up game folders) must
# never be in a launcher that goes to players. It is built only with -p:FunkyShots=true. This looks into the built
# FunkyLauncher.dll for the mode's own marks and stops (exit 1) if any is there or the file is missing.
# powershell -File tools\check-no-shots.ps1 -Dll path\to\FunkyLauncher.dll [-Dll another.dll]
param([Parameter(Mandatory = $true)][string[]]$Dll)
$ErrorActionPreference = "Stop"
$bad = 0
foreach ($d in $Dll) {
    if (-not (Test-Path $d)) { Write-Host "NO SHOTS CHECK: file not found: $d"; $bad++; continue }
    $bytes = [IO.File]::ReadAllBytes($d)
    # a UTF-16 string may start at an even or an odd byte: read the file both ways
    $text16 = [Text.Encoding]::Unicode.GetString($bytes) + "`n" + [Text.Encoding]::Unicode.GetString($bytes, 1, $bytes.Length - 1)
    $text8 = [Text.Encoding]::GetEncoding(28591).GetString($bytes)
    $found = @()
    # strings of the code (UTF-16 in the file)
    foreach ($m in @("--shots", "FUNKYLAUNCHER_SHOTS_")) { if ($text16.Contains($m)) { $found += $m } }
    # names of the shots code (UTF-8 in the file)
    foreach ($m in @("ShotGtaBuildsAsync", "ShotShowAsync", "WriteLinkReportAsync")) { if ($text8.Contains($m)) { $found += $m } }
    if ($found) { Write-Host "NO SHOTS CHECK: the shots mode is inside $d ($($found -join ', ')). Build without -p:FunkyShots=true."; $bad++ }
    else { Write-Host "no shots check: clean $d" }
}
if ($bad) { exit 1 }
exit 0
