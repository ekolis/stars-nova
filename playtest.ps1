# playtest.ps1 — Build Stars! Nova, copy its data/assets, and launch it.
#
# Usage (from the repo root):
#   .\playtest.ps1               # build, then open the launcher (default)
#   .\playtest.ps1 new           # build, then go straight to the New Game wizard
#   .\playtest.ps1 race          # build, then open the Race Designer
#   .\playtest.ps1 console       # build, then open the host console
#   .\playtest.ps1 components    # build, then open the Component Editor
#   .\playtest.ps1 -BuildOnly    # just build + copy assets, don't launch

param(
    [Parameter(Position = 0)]
    [ValidateSet("launch", "new", "race", "console", "components")]
    [string]$Mode = "launch",

    [switch]$BuildOnly
)

$ErrorActionPreference = "Stop"

$repoRoot = $PSScriptRoot
$config   = "Debug"
$output   = Join-Path $repoRoot "Build\$config"

# ---------------------------------------------------------------------------
# 1. Locate MSBuild
# ---------------------------------------------------------------------------
$msbuild = $null

# Ask the Visual Studio installer first: it knows whichever edition is installed
# (Community, Professional, Enterprise or Build Tools), wherever it lives.
$vswhere = "C:\Program Files (x86)\Microsoft Visual Studio\Installer\vswhere.exe"
if (Test-Path $vswhere) {
    $found = & $vswhere -latest -products * -requires Microsoft.Component.MSBuild -find "MSBuild\**\Bin\MSBuild.exe" 2>$null |
        Select-Object -First 1
    if ($found -and (Test-Path $found)) { $msbuild = $found }
}

# Then the usual install folders, in case vswhere is missing.
if (-not $msbuild) {
    foreach ($root in "C:\Program Files", "C:\Program Files (x86)") {
        foreach ($ver in "18", "2022") {
            foreach ($edition in "Community", "Professional", "Enterprise", "BuildTools") {
                $p = "$root\Microsoft Visual Studio\$ver\$edition\MSBuild\Current\Bin\MSBuild.exe"
                if (-not $msbuild -and (Test-Path $p)) { $msbuild = $p }
            }
        }
    }
}

# Deliberately NOT falling back to Windows' own C:\Windows\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe:
# it is too old for these projects (ToolsVersion 12.0) and it breaks on the "-=" in "-=Programming=-".
if (-not $msbuild) {
    Write-Error "Visual Studio's MSBuild not found. Install Visual Studio (Community is fine) or its Build Tools with the .NET desktop workload, plus the .NET Framework 4.8.1 Developer Pack."
}
Write-Host "Using MSBuild: $msbuild" -ForegroundColor DarkGray

# ---------------------------------------------------------------------------
# 2. Build
# ---------------------------------------------------------------------------
Write-Host "Building Nova.sln ($config)..." -ForegroundColor Cyan
& $msbuild (Join-Path $repoRoot "Nova.sln") /p:Configuration=$config /p:Platform="Any CPU" /nologo /verbosity:minimal /maxcpucount
if ($LASTEXITCODE -ne 0) {
    Write-Error "Build failed (MSBuild exit code $LASTEXITCODE)."
}

# ---------------------------------------------------------------------------
# 3. Copy data + assets (not part of Nova.sln, so MSBuild skips them)
# ---------------------------------------------------------------------------
Write-Host "Copying Graphics and DefaultRaces into $output..." -ForegroundColor Cyan
Copy-Item -Recurse -Force (Join-Path $repoRoot "Graphics")     $output
Copy-Item -Recurse -Force (Join-Path $repoRoot "DefaultRaces") $output

# ---------------------------------------------------------------------------
# 4. Launch
# ---------------------------------------------------------------------------
$exe = Join-Path $output "Nova.exe"
if (-not (Test-Path $exe)) {
    Write-Error "Nova.exe not found at $exe."
}

$arg = switch ($Mode) {
    "launch"     { "--launch" }
    "new"        { "--new" }
    "race"       { "--race" }
    "console"    { "--console" }
    "components" { "--components" }
}

if ($BuildOnly) {
    Write-Host "Build complete. Nova.exe is at $exe" -ForegroundColor Green
}
else {
    Write-Host "Launching Nova.exe $arg ..." -ForegroundColor Green
    & $exe $arg
}
