# Fills assets/ with everything that isn't in git but can be made from the repo: the sprites, spritesheets and maps exported
# from their workspaces, the music exported from asset_workspaces/music_workspace and the skins exported from asset_workspaces/skin_workspace.
# Rerunning it brings them up to date
$ErrorActionPreference = "Stop"

$failed = @()

$global:LASTEXITCODE = 0
try {
    & (Join-Path $PSScriptRoot "src\Editor\export_workspaces.ps1")
    if ($LASTEXITCODE -ne 0) { $failed += "maps and sprites" }
}
catch {
    Write-Host $_ -ForegroundColor Red
    $failed += "maps and sprites"
}

Write-Host ""
Write-Host "Exporting music..."
dotnet run --project (Join-Path $PSScriptRoot "src\AudioFileAdjuster") -c Debug -v q -- --export-music
if ($LASTEXITCODE -ne 0) { $failed += "music" }

# After the sprites, since skins are converted to match the exported char sprites
Write-Host ""
Write-Host "Exporting skins..."
dotnet run --project (Join-Path $PSScriptRoot "src\SkinConversion\SkinExporter") -c Debug -v q
if ($LASTEXITCODE -ne 0) { $failed += "skins" }

Write-Host ""
if ($failed.Count -gt 0) {
    Write-Host "Failed: $($failed -join ', '). See the output above" -ForegroundColor Red
    exit 1
}
Write-Host "Assets are set up"
