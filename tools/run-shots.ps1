# the only way to take launcher shots. An old build has no write guard and wrote into a real modlist folder.
# powershell -NoProfile -ExecutionPolicy Bypass -File tools/run-shots.ps1 -Exe <FunkyLauncher.exe> -Out <folder> -Data <test data folder>
param([Parameter(Mandatory)][string]$Exe, [Parameter(Mandatory)][string]$Out, [Parameter(Mandatory)][string]$Data)
$ErrorActionPreference = 'Stop'
$dll = [IO.Path]::ChangeExtension((Resolve-Path $Exe).Path, '.dll')
$text = [Text.Encoding]::Unicode.GetString([IO.File]::ReadAllBytes($dll))
$odd = [Text.Encoding]::Unicode.GetString([IO.File]::ReadAllBytes($dll), 1, ([IO.FileInfo]$dll).Length - 1)
function Has([string]$s) { $text.Contains($s) -or $odd.Contains($s) }
if (-not (Has 'FUNKYLAUNCHER_SANDBOX') -or -not (Has 'test run: no writing outside the test folder')) {
    Write-Output "REFUSED: this build has no write guard (before f2fae4e), it could write into the real modlist folders: $dll"; exit 3
}
$real = Join-Path $env:LOCALAPPDATA 'FunkyLauncher'
if ([IO.Path]::GetFullPath($Data).TrimEnd('\') -ieq $real) { Write-Output 'REFUSED: these are the real settings'; exit 3 }
$env:FUNKYLAUNCHER_DATA = [IO.Path]::GetFullPath($Data)
$env:FUNKYLAUNCHER_SANDBOX = '1'
$p = Start-Process -FilePath $Exe -ArgumentList '--shots', ('"' + [IO.Path]::GetFullPath($Out) + '"') -PassThru
$p.WaitForExit(); exit $p.ExitCode
