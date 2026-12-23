# Funky Launcher: the clean copy for a release.
# Makes a copy of the committed tree without history, takes our working notes out of the lists and the comments, proves the
# code did not change, runs the release check and, only when all is clean, builds the exe from that same copy. The exe, the
# built-in data, the published sources and the data branch all come from this one copy. Nothing is pushed or published here.
# powershell -File tools\release-copy.ps1 -Out C:\path\to\empty-folder [-Ref HEAD] [-Public origin/main]
# -Public: the open branch; the frozen root (catalog.json, catalog2.json, addons\ read by launchers 0.1.24.2 and older) must
# be byte for byte as there.
param(
    [Parameter(Mandatory = $true)][string]$Out,
    [string]$Ref = "HEAD",
    [string]$Public = "origin/main"
)
$ErrorActionPreference = "Stop"
$root = (git rev-parse --show-toplevel).Trim()
if ((Test-Path $Out) -and (Get-ChildItem $Out -Force | Select-Object -First 1)) { throw "The folder must be empty: $Out" }
New-Item -ItemType Directory -Force $Out | Out-Null
$Out = (Resolve-Path $Out).Path
$work = Join-Path ([IO.Path]::GetTempPath()) ("fl-release-" + [guid]::NewGuid())
New-Item -ItemType Directory -Force $work | Out-Null
function Clear-Build { Get-ChildItem $Out -Recurse -Directory -Include bin, obj | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue }

# 1. the committed tree only (no .git, no history, no files that are not committed); src\tools (one-off scripts) stays out
$tar = Join-Path $work "tree.tar"
git -C $root archive --format=tar -o $tar $Ref
# Windows' own tar: the one of Git for Windows takes "C:" in a path for a remote host
& (Join-Path $env:SystemRoot "System32\tar.exe") -xf $tar -C $Out
if ($LASTEXITCODE -ne 0 -or -not (Test-Path (Join-Path $Out "src"))) { throw "the tree was not unpacked into $Out" }
Remove-Item $tar
if (Test-Path (Join-Path $Out "src\tools")) { Remove-Item (Join-Path $Out "src\tools") -Recurse -Force }

# 2. the frozen root is exactly the open branch's (old launchers read it)
$frozen = @("catalog.json", "catalog2.json", "addons")
$diff = git -C $root diff --name-only $Public $Ref -- @frozen
if ($LASTEXITCODE -ne 0) { throw "git diff against $Public failed" }
if ($diff) { throw "The frozen root differs from ${Public}: $($diff -join ', '). Nothing was built." }

# 3. the tools (scrub, check) are built from this copy into a folder outside it
$tool = Join-Path $work "tool"
dotnet build (Join-Path $Out "tests\FunkyLauncher.Tests") -c Release -o $tool | Out-Null
if ($LASTEXITCODE -ne 0) { throw "the tests program did not build" }
function Invoke-Tool($name, $value) {
    Set-Item "Env:$name" $value
    try { dotnet (Join-Path $tool "FunkyLauncher.Tests.dll") | Out-Host; $code = $LASTEXITCODE } finally { Remove-Item "Env:$name" }
    return $code
}

# 4. our notes out of the working data (data\: lists, archive, files)
if ((Invoke-Tool "FL_SCRUB_ADDONS" (Join-Path $Out "data\addons")) -ne 0) { throw "the lists scrub failed" }

# 5. our marks out of the comments; the launcher built before and after must be the same byte for byte
$proj = Join-Path $Out "src\FunkyLauncher"
function Build-Dll($to) {
    Clear-Build
    dotnet build $proj -c Release -p:DebugType=none -p:Deterministic=true | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "the launcher did not build" }
    Copy-Item (Join-Path $proj "bin\Release\net10.0-windows\FunkyLauncher.dll") $to
}
Build-Dll (Join-Path $work "before.dll")
if ((Invoke-Tool "FL_SCRUB_SOURCES" $Out) -ne 0) { throw "the comment scrub failed" }
Build-Dll (Join-Path $work "after.dll")
$a = Get-FileHash (Join-Path $work "before.dll"); $b = Get-FileHash (Join-Path $work "after.dll")
if ($a.Hash -ne $b.Hash) { throw "The launcher built after the comment scrub is not the same as before: the scrub touched code. Nothing was built." }
Write-Host "comment scrub: the launcher is the same byte for byte ($($a.Hash.Substring(0, 16)))"
dotnet build (Join-Path $Out "tests\FunkyLauncher.Tests") -c Release | Out-Null
if ($LASTEXITCODE -ne 0) { throw "the tests do not build after the comment scrub" }
Clear-Build

# 6. the release check over everything that goes out (the frozen root is checked above, not here)
$check = Invoke-Tool "FL_RELEASE_CHECK" $Out
if ($check -ne 0) { throw "The release check stopped the release (see the lines above). Nothing was built." }

# 7. the exe from this copy
$exe = Join-Path (Split-Path $Out) ((Split-Path $Out -Leaf) + "-exe")
dotnet publish $proj -c Release -o $exe
if ($LASTEXITCODE -ne 0) { throw "the exe did not build" }
# the shots mode (our pictures, with its made-up game folders) must not be in the player's launcher
& (Join-Path $Out "tools\check-no-shots.ps1") -Dll (Join-Path $exe "FunkyLauncher.dll")
if ($LASTEXITCODE -ne 0) { Remove-Item $exe -Recurse -Force -ErrorAction SilentlyContinue; throw "The shots mode is inside the built launcher (see the line above). Nothing was built." }
Clear-Build
Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
Write-Host "Clean copy: $Out (publish this tree as one new commit on top of the public branch); exe: $exe"
