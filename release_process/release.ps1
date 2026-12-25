# Builds GitHub releases of any of the game, relay server and editors into one new folder on the desktop (or -outputPath), with a
# README.txt on finishing each. The game and relay server can each bump the last number on their own, but bumping the first number
# needs both, with the same version. It first checks the tips and sounds (game only) and runs the unit tests of what it releases, and
# stops if any fail. The builds are scanned with Microsoft Defender at the end. -dryRun does everything but build, writing empty
# placeholders for the zips, for quick checks of the process. See readme.md
param(
[string]
$game = '',

[string]
$relay = '',

[string]
$editors = '',

[string]
$outputPath = '',

[switch]
$dryRun
)

. "$PSScriptRoot\release_common.ps1"

Invoke-Release "Release" $(If ($dryRun) {"Dry run done."} Else {"Release built."}) {
    if (-not ($game -or $relay -or $editors)) {
        throw "Pass at least one of -game, -relay and -editors with its version, i.e. -game 0.2"
    }
    Assert-GameAndRelayVersions $game $relay
    if ($editors) { Assert-EditorRelease $editors }
    $runFolder = Get-RunFolderPath (Get-ReleaseBasePath $outputPath) $dryRun

    $components = New-Object System.Collections.Generic.List[hashtable]
    if ($relay) { $components.Add(@{ name = 'relay'; version = $relay }) }
    if ($game) { $components.Add(@{ name = 'game'; version = $game }) }
    if ($editors) { $components.Add(@{ name = 'editors'; version = $editors }) }
    foreach ($component in $components) { $component.folder = Join-Path $runFolder $component.name }
    if ($game) { Assert-GamePathLengths (Join-Path $runFolder 'game') $game }

    if ($game) {
        Assert-TipsFit
        Assert-SoundsAreMono
    }
    # Skipped by dry runs, which are for quick checks of the process
    if (-not $dryRun) {
        $testProjects = @()
        if ($game -or $relay) { $testProjects += 'src\Engine\Tests\Tests.csproj' }
        if ($editors) { $testProjects += @('src\Editor\MapEditorTests\MapEditorTests.csproj', 'src\Editor\SpriteEditorTests\SpriteEditorTests.csproj') }
        Invoke-ReleaseTests $testProjects
    }
    if ($relay) { Update-RelayRepoFiles $relay }
    if ($game) { Update-GameRepoFiles $game }
    if ($editors) { Update-EditorRepoFiles $editors }
    if ($game -and -not $dryRun) { Export-MapsAndSprites }
    New-RunFolder $runFolder $components.ToArray()

    foreach ($component in $components) {
        switch ($component.name) {
            'relay' {
                if ($dryRun) { New-PlaceholderFiles $component.folder @((Get-RelayZipNames $relay).Values) }
                else { Build-RelayRelease $component.folder $relay }
            }
            'game' {
                if ($dryRun) { New-PlaceholderFiles $component.folder @((Get-GameBuildZipNames $game)) }
                else { Build-GameRelease $component.folder $game }
            }
            'editors' {
                if ($dryRun) { New-PlaceholderFiles $component.folder @(Get-EditorZipName $editors) }
                else { Build-EditorRelease $component.folder $editors }
            }
        }
        Write-GitHubFormReadme $component.folder (Get-ReleaseInfo $component.name $component.version)
    }
    if (-not $dryRun) { Copy-FilesToVirusScan $runFolder $components.ToArray() }
    Write-RunReadme $runFolder $components.ToArray() $dryRun
    if (-not $dryRun) { Invoke-DefenderScan $runFolder }
}
