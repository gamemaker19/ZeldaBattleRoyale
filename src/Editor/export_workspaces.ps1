# Exports the repo's workspaces one at a time by launching the editors with export=, without any dialogs.
# Map workspaces export to assets/maps/X, a map's own sprite workspace to the same folder, and asset_workspaces/sprite_workspace to assets.
# Usage: .\export_workspaces.ps1 [-Only oot,lightworld,sprites] [-Kind All|Map|Sprite] [-NoBuild]
param (
    # Map names (the X in X_workspace), and/or "sprites" for asset_workspaces/sprite_workspace. Empty exports everything
    [string[]]$Only = @(),

    [ValidateSet('All', 'Map', 'Sprite')]
    [string]$Kind = "All",

    [switch]$NoBuild,

    # Seconds before an editor that hasn't exited (i.e. stuck on a dialog) is killed
    [int]$TimeoutSeconds = 300
)

$ErrorActionPreference = "Stop"

$repoPath = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot "..\.."))
$workspacesPath = Join-Path $repoPath "asset_workspaces"
$mapWorkspacesPath = Join-Path $workspacesPath "map_workspaces"
$assetsPath = Join-Path $repoPath "assets"
$mapEditorExe = Join-Path $PSScriptRoot "MapEditor\bin\Debug\net10.0-windows\MapEditor.exe"
$spriteEditorExe = Join-Path $PSScriptRoot "SpriteEditor\bin\Debug\net10.0-windows\SpriteEditor.exe"

$mapNames = Get-ChildItem $mapWorkspacesPath -Directory -Filter "*_workspace" | ForEach-Object { $_.Name -replace '_workspace$', '' }
foreach ($name in $Only) {
    if ($name -ne 'sprites' -and $mapNames -notcontains $name) { Write-Warning "No asset_workspaces\map_workspaces\$($name)_workspace, skipping $name" }
}

$jobs = @()
if ($Kind -ne 'Map' -and ($Only.Count -eq 0 -or $Only -contains 'sprites')) {
    $jobs += [pscustomobject]@{ Name = "sprites"; Kind = "Sprite"; Exe = $spriteEditorExe; Workspace = Join-Path $workspacesPath "sprite_workspace"; Export = $assetsPath }
}
foreach ($folder in Get-ChildItem $mapWorkspacesPath -Directory -Filter "*_workspace") {
    $mapName = $folder.Name -replace '_workspace$', ''
    if ($Only.Count -gt 0 -and $Only -notcontains $mapName) { continue }

    $exportPath = Join-Path $assetsPath "maps\$mapName"
    if ($Kind -ne 'Sprite') {
        $jobs += [pscustomobject]@{ Name = $mapName; Kind = "Map"; Exe = $mapEditorExe; Workspace = $folder.FullName; Export = $exportPath }
    }
    $mapSpriteWorkspace = Join-Path $folder.FullName "sprite_workspace"
    if ($Kind -ne 'Map' -and (Test-Path $mapSpriteWorkspace -PathType Container)) {
        $jobs += [pscustomobject]@{ Name = $mapName; Kind = "Sprite"; Exe = $spriteEditorExe; Workspace = $mapSpriteWorkspace; Export = $exportPath }
    }
}

if ($jobs.Count -eq 0) {
    throw "Nothing to export for -Only $($Only -join ',') -Kind $Kind"
}

if (-Not $NoBuild) {
    # Fails if an editor is open, since its exe is locked
    dotnet build (Join-Path $PSScriptRoot "Editor.sln") -c Debug -v q -nologo
    if ($LASTEXITCODE -ne 0) { throw "Editor build failed" }
}

# The editors only create an export path's last folder, so a fresh assets folder needs maps made first
$mapsPath = Join-Path $assetsPath "maps"
if (($jobs | Where-Object { $_.Export -ne $assetsPath }) -and -not (Test-Path $mapsPath -PathType Container)) {
    New-Item -ItemType Directory -Path $mapsPath | Out-Null
}

$logFolder = Join-Path $env:TEMP ("Royale2D_export_logs\" + (Get-Date -Format "yyyy-MM-dd_HH-mm-ss"))
New-Item -ItemType Directory -Path $logFolder | Out-Null

$results = @()
foreach ($job in $jobs) {
    $logPath = Join-Path $logFolder "$($job.Kind.ToLower())_$($job.Name).log"
    Write-Host "Exporting $($job.Kind.ToLower()) $($job.Name)..."

    # Paths have spaces, and the args are passed as one string in Windows PowerShell
    $argString = "`"workspace=$($job.Workspace)`" `"export=$($job.Export)`" `"exportlog=$logPath`""
    $process = Start-Process -FilePath $job.Exe -ArgumentList $argString -PassThru
    $null = $process.Handle # Without this, ExitCode can come back empty

    if ($process.WaitForExit($TimeoutSeconds * 1000)) {
        $result = if ($process.ExitCode -eq 0) { "OK" } else { "FAILED" }
    }
    else {
        $process.Kill()
        $result = "TIMED OUT"
    }

    $log = if (Test-Path $logPath) { (Get-Content $logPath -Raw).Trim() } else { "(no log written)" }
    $results += [pscustomobject]@{ Name = $job.Name; Kind = $job.Kind; Result = $result; Log = $log }
}

foreach ($r in $results) {
    Write-Host ""
    Write-Host "=== $($r.Kind) $($r.Name): $($r.Result) ==="
    Write-Host $r.Log
}

Write-Host ""
$results | Format-Table Name, Kind, Result -AutoSize | Out-String | Write-Host
Write-Host "Logs: $logFolder"

if ($results | Where-Object { $_.Result -ne "OK" }) { exit 1 }
