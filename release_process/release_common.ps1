# Shared by the release scripts, which dot-source it. See readme.md
$ErrorActionPreference = "Stop"

$repoRoot = (Resolve-Path "$PSScriptRoot\..").Path
$versionsPath = "$repoRoot\src\Shared\Versions.cs"
$engineBuildScript = "$repoRoot\src\Engine\build\build.ps1"
$editorBuildScript = "$repoRoot\src\Editor\build.ps1"

# For the summary, and for saying what's left to clean up when a release fails partway
$changedRepoFiles = New-Object System.Collections.Generic.List[string]
$releaseFolders = New-Object System.Collections.Generic.List[string]
$isBuildComplete = $false

# Keyed by the release's folder name in a run folder. Each has its own section in docs/release_history.html and its own tag prefix
$releaseHistorySections = @{
    'game' = @{ id = 'game'; heading = 'Game Releases'; tagPrefix = 'v' }
    'relay' = @{ id = 'relay-server'; heading = 'Relay Server Releases'; tagPrefix = 'relay-v' }
    'editors' = @{ id = 'editors'; heading = 'Editor Releases'; tagPrefix = 'editors-v' }
}

function Get-VersionsConst([string]$name) {
    $source = [System.IO.File]::ReadAllText($versionsPath)
    if ($source -notmatch "const\s+string\s+$name\s*=\s*""([^""]*)""") {
        throw "Could not find $name in $versionsPath"
    }
    return $Matches[1]
}

function Read-RepoFile([string]$relativePath) {
    return [System.IO.File]::ReadAllText("$repoRoot\$relativePath")
}

function Write-RepoFile([string]$relativePath, [string]$original, [string]$updated) {
    if ($updated -ceq $original) { return }
    [System.IO.File]::WriteAllText("$repoRoot\$relativePath", $updated, (New-Object System.Text.UTF8Encoding($false)))
    if (-not $changedRepoFiles.Contains($relativePath)) { $changedRepoFiles.Add($relativePath) }
}

function Set-VersionsConst([string]$name, [string]$version) {
    $file = 'src\Shared\Versions.cs'
    $original = Read-RepoFile $file
    $updated = [regex]::Replace($original, "(const\s+string\s+$name\s*=\s*"")[^""]*("")", "`${1}$version`${2}")
    Write-RepoFile $file $original $updated
}

function ConvertTo-VersionParts([string]$version) {
    return ,[int[]]($version.Split('.'))
}

# -1, 0 or 1. Compares number by number, so 0.10 is newer than 0.9
function Compare-Versions([string]$a, [string]$b) {
    $aParts = ConvertTo-VersionParts $a
    $bParts = ConvertTo-VersionParts $b
    for ($i = 0; $i -lt [Math]::Min($aParts.Length, $bParts.Length); $i++) {
        if ($aParts[$i] -lt $bParts[$i]) { return -1 }
        if ($aParts[$i] -gt $bParts[$i]) { return 1 }
    }
    return $aParts.Length.CompareTo($bParts.Length)
}

# Everything but PATCH, which decides netcode and replay compatibility
function Get-CompatPrefix([string]$version) {
    return $version.Substring(0, $version.LastIndexOf('.'))
}

function Assert-EngineVersionShape([string]$version) {
    if ($version -notmatch '^\d+(\.\d+){1,2}$') {
        throw "'$version' isn't a BREAK.PATCH (or MAJOR.BREAK.PATCH) version, i.e. 0.2"
    }
}

# The game and relay server can each bump PATCH on their own, but a BREAK bump breaks compatibility, so it needs both released
# together with the same version. Either version can be empty, for not releasing it
function Assert-GameAndRelayVersions([string]$gameVersion, [string]$relayVersion) {
    $engineCurrent = Get-VersionsConst 'EngineVersion'
    $relayCurrent = Get-VersionsConst 'RelayServerVersion'
    if ($gameVersion) { Assert-EngineVersionShape $gameVersion }
    if ($relayVersion) { Assert-EngineVersionShape $relayVersion }
    $gameBumpsBreak = $gameVersion -and ((Get-CompatPrefix $gameVersion) -cne (Get-CompatPrefix $engineCurrent))
    $relayBumpsBreak = $relayVersion -and ((Get-CompatPrefix $relayVersion) -cne (Get-CompatPrefix $relayCurrent))
    if (-not ($gameBumpsBreak -or $relayBumpsBreak)) {
        if ($gameVersion -and (Compare-Versions $gameVersion $engineCurrent) -lt 0) {
            throw "Game v$gameVersion is older than the current v$engineCurrent"
        }
        if ($relayVersion -and (Compare-Versions $relayVersion $relayCurrent) -lt 0) {
            throw "Relay server v$relayVersion is older than the current v$relayCurrent"
        }
        return
    }
    if ($gameVersion -cne $relayVersion) {
        throw "Changing the first number breaks compatibility, so the game and relay server are released together: pass -game and -relay with the same version"
    }
    if ((ConvertTo-VersionParts $gameVersion)[-1] -ne 0) {
        throw "v$gameVersion should end in .0, since bumping the first number starts the last one over"
    }
    foreach ($current in @($engineCurrent, $relayCurrent)) {
        if ((Compare-Versions (Get-CompatPrefix $gameVersion) (Get-CompatPrefix $current)) -lt 0) {
            throw "v$gameVersion lowers the first number of the current v$current"
        }
    }
}

function Assert-EditorRelease([string]$version) {
    if ($version -notmatch '^\d+\.\d+$') {
        throw "'$version' isn't a MAJOR.MINOR version, i.e. 1.1"
    }
    $current = Get-VersionsConst 'EditorVersion'
    if ((Compare-Versions $version $current) -lt 0) {
        throw "Editors v$version is older than the current v$current"
    }
}

# Runs before anything changes, so a failing test stops the release with nothing to undo
function Invoke-ReleaseTests([string[]]$projects) {
    foreach ($project in $projects) {
        Write-Host "=== Testing $project ==="
        & dotnet test (Join-Path $repoRoot $project)
        if ($LASTEXITCODE -ne 0) {
            throw "Tests failed in $project, so nothing was changed or built. Fix them, then rerun"
        }
    }
}

# Every tip has to fit on one dialog page
function Assert-TipsFit {
    if (-not (Get-Command node -ErrorAction SilentlyContinue)) {
        throw "Checking the tips needs Node.js (node), which isn't installed or on the PATH"
    }
    & node "$repoRoot\src\Engine\build\check_tips.js"
    if ($LASTEXITCODE -ne 0) {
        throw "Checking Tips.cs failed, see the output above. Nothing was changed or built"
    }
}

# Reads the channel count from a WAV or Ogg Vorbis file's header
function Get-AudioChannelCount([string]$path) {
    $bytes = [System.IO.File]::ReadAllBytes($path)
    # Maps each byte to one character, so header text can be searched for
    $header = [System.Text.Encoding]::GetEncoding(28591).GetString($bytes, 0, [Math]::Min($bytes.Length, 65536))
    if ($header.StartsWith('RIFF', [StringComparison]::Ordinal)) {
        $index = $header.IndexOf('fmt ', [StringComparison]::Ordinal)
        if ($index -ge 0) { return [BitConverter]::ToUInt16($bytes, $index + 10) }
    }
    elseif ($header.StartsWith('OggS', [StringComparison]::Ordinal)) {
        $index = $header.IndexOf("$([char]1)vorbis", [StringComparison]::Ordinal)
        if ($index -ge 0) { return [int]$bytes[$index + 11] }
    }
    throw "$path isn't a WAV or Ogg Vorbis file, whatever its extension says"
}

# Not played from a spot in the world, so they don't need to pan
$stereoAllowedSounds = @('map.wav')

# OpenAL only pans mono sounds, so a stereo one plays centered wherever it comes from
function Assert-SoundsAreMono {
    $files = @(Get-ChildItem -LiteralPath "$repoRoot\assets\sounds", "$repoRoot\assets\voices", "$repoRoot\asset_workspaces\skin_workspace\skin_voices" -Recurse -File | Where-Object { @('.wav', '.ogg') -contains $_.Extension })
    $stereo = @($files | Where-Object { $stereoAllowedSounds -notcontains $_.Name -and (Get-AudioChannelCount $_.FullName) -ne 1 })
    if ($stereo.Count -gt 0) {
        $list = ($stereo | ForEach-Object { "  $($_.FullName.Substring($repoRoot.Length + 1))" }) -join "`n"
        throw "These sounds aren't mono, so they won't pan left and right:`n$list`nConvert them to mono, or add ones that don't need to pan to `$stereoAllowedSounds in release_common.ps1. Nothing was changed or built"
    }
    Write-Host "Checked $($files.Count) sounds are mono"
}

$virusScanFolderName = 'virus_scan'

# Windows (MZ), Linux (ELF) and Mac (Mach-O, single and multi CPU) programs and libraries. Checked by content since Linux and Mac
# executables have no extension
function Test-ExecutableEntry([System.IO.Compression.ZipArchiveEntry]$entry) {
    if ($entry.Length -lt 4) { return $false }
    $start = New-Object byte[] 4
    $stream = $entry.Open()
    try {
        for ($read = 0; $read -lt 4; $read += $count) {
            $count = $stream.Read($start, $read, 4 - $read)
            if ($count -eq 0) { return $false }
        }
    }
    finally { $stream.Dispose() }
    $hex = [BitConverter]::ToString($start)
    return $hex.StartsWith('4D-5A') -or (@('7F-45-4C-46', 'CF-FA-ED-FE', 'CA-FE-BA-BE') -contains $hex)
}

# File names without extensions of the programs and libraries built from this repo. The rest in the zips are third party
function Get-OurExecutableNames {
    return @((Get-VersionsConst 'ExeName'), (Get-VersionsConst 'ShortGameName'), 'RelayServer', 'MapEditor', 'SpriteEditor', 'Shared')
}

# The built zips in the order to scan them: Windows ones before Mac and Linux, and the game, relay server then editors within each
function Get-ZipsByScanPriority([object[]]$components) {
    $zips = foreach ($component in $components) {
        foreach ($file in Get-ChildItem -LiteralPath $component.folder -File -Filter *.zip) {
            [pscustomobject]@{
                file = $file
                isOtherOs = $file.Name -match '_(Mac|Linux)_'
                componentOrder = [Array]::IndexOf(@('game', 'relay', 'editors'), $component.name)
                name = $file.Name
            }
        }
    }
    return @($zips | Sort-Object isOtherOs, componentOrder, name | ForEach-Object { $_.file })
}

# Copies every executable and library out of the built zips, to upload to VirusTotal by hand. Each zip gets a folder, numbered by
# priority (Pri0_ first), with third party files in a libs subfolder. Files that are the same in several builds are only copied once,
# into the first one's folder
function Copy-FilesToVirusScan([string]$runFolder, [object[]]$components) {
    Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
    $scanFolder = Join-Path $runFolder $virusScanFolderName
    New-Item -ItemType Directory $scanFolder | Out-Null
    $hashes = New-Object 'System.Collections.Generic.HashSet[string]'
    $sha = [System.Security.Cryptography.SHA256]::Create()
    $ourNames = Get-OurExecutableNames
    $priority = 0
    foreach ($zipFile in Get-ZipsByScanPriority $components) {
        $zipFolder = Join-Path $scanFolder "Pri${priority}_$($zipFile.BaseName)"
        $priority++
        $zip = [System.IO.Compression.ZipFile]::OpenRead($zipFile.FullName)
        try {
            foreach ($entry in $zip.Entries) {
                if (-not (Test-ExecutableEntry $entry)) { continue }
                $stream = $entry.Open()
                try { $hash = [BitConverter]::ToString($sha.ComputeHash($stream)) }
                finally { $stream.Dispose() }
                if (-not $hashes.Add($hash)) { continue }

                $baseName = [System.IO.Path]::GetFileNameWithoutExtension($entry.Name)
                $extension = [System.IO.Path]::GetExtension($entry.Name)
                $folder = If ($ourNames -ccontains $baseName) {$zipFolder} Else {Join-Path $zipFolder 'libs'}
                [void][System.IO.Directory]::CreateDirectory($folder)
                $path = Join-Path $folder "$baseName$extension"
                for ($i = 2; Test-Path -LiteralPath $path; $i++) { $path = Join-Path $folder "$baseName ($i)$extension" }
                [System.IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $path)
            }
        }
        finally { $zip.Dispose() }
    }
    $sha.Dispose()
    if ($hashes.Count -eq 0) { throw "Found no executables in the built zips to copy to $scanFolder" }
    Write-Host "Copied $($hashes.Count) files to scan to $scanFolder"
}

# Defender comes with Windows, but turns itself off when another antivirus is installed
function Test-DefenderAvailable {
    if (-not (Test-Path -LiteralPath "$env:ProgramFiles\Windows Defender\MpCmdRun.exe" -PathType Leaf)) { return $false }
    try { return [bool](Get-MpComputerStatus -ErrorAction Stop).AntivirusEnabled }
    catch { return $false }
}

# Scans inside the zips too. Remediation is off so Defender only reports, instead of quarantining the build
function Invoke-DefenderScan([string]$folder) {
    if (-not (Test-DefenderAvailable)) {
        Write-Warning "Skipped the virus scan, since Microsoft Defender is off or missing. Scan $folder with your antivirus before uploading"
        return
    }
    $script:isBuildComplete = $true
    Write-Host "=== Scanning the release with Microsoft Defender ==="
    & "$env:ProgramFiles\Windows Defender\MpCmdRun.exe" -Scan -ScanType 3 -File $folder -DisableRemediation | Out-Host
    if ($LASTEXITCODE -ne 0) {
        throw "Microsoft Defender found a threat or couldn't finish the scan, see its output above. The build itself is complete, but don't upload it until this is resolved (it could be a false positive)"
    }
}

function Get-ReleaseBasePath([string]$outputPath) {
    if ($outputPath -eq '') {
        $outputPath = [Environment]::GetFolderPath([Environment+SpecialFolder]::Desktop)
    }
    elseif ($outputPath -notmatch '^([A-Za-z]:\\|\\\\)') {
        throw "-outputPath must be a full path (i.e. C:\Builds), got: $outputPath"
    }
    if (-not (Test-Path -LiteralPath $outputPath -PathType Container)) {
        throw "Output folder doesn't exist: $outputPath"
    }
    return $outputPath
}

# Every run gets its own new folder, so nothing is ever overwritten, and nothing is deleted: old runs are left for the dev to delete
function Get-RunFolderPath([string]$basePath, [bool]$dryRun) {
    $name = "$(Get-VersionsConst 'ShortGameName') Release $(Get-Date -Format 'yyyy-MM-dd HHmm')"
    if ($dryRun) { $name += ' dry run' }
    $path = Join-Path $basePath $name
    for ($i = 2; Test-Path -LiteralPath $path; $i++) {
        $path = Join-Path $basePath "$name ($i)"
    }
    return $path
}

function New-RunFolder([string]$runFolder, [object[]]$components) {
    New-Item -ItemType Directory $runFolder | Out-Null
    $releaseFolders.Add($runFolder)
    foreach ($component in $components) {
        New-Item -ItemType Directory $component.folder | Out-Null
    }
}

# The top level README, the checklist for the whole release. Each component is @{ name; version; folder }
function Write-RunReadme([string]$runFolder, [object[]]$components, [bool]$dryRun) {
    $lines = @((Split-Path $runFolder -Leaf), "")
    if ($dryRun) {
        $lines += @("Dry run: nothing was built, and the zips are empty placeholders. The repo changes are real.", "")
    }
    else {
        $lines += @("Before publishing anything, scan the files in $virusScanFolderName on https://www.virustotal.com. They're copies from the zips, only for scanning. Each build has a folder, numbered by priority (Pri0 first). Its libs subfolder has the third party files, which matter less.", "")
    }
    $lines += "1. Write the change notes in docs/release_history.html in the repo, in these entries:"
    foreach ($component in $components) {
        $lines += "     $($releaseHistorySections[$component.name].heading): v$($component.version)"
    }
    $step = 2
    $game = $components | Where-Object { $_.name -ceq 'game' }
    if ($game) {
        $lines += @(
            "   The offline help bundled in the game builds has the page as it was when this ran, so notes written now are only online.",
            "2. Sign the Mac build: on a Mac, extract game\$(Get-UnsignedMacZipName $game.version) and double-click sign_mac_app.command in it. Put the zip it writes, $((Get-GameZipNames $game.version)['game-mac']), in the game folder."
        )
        $step = 3
    }
    $publishCommand = ".\release_process\publish.ps1 -runFolder '$($runFolder.Replace("'", "''"))'"
    $tags = @($components | ForEach-Object { "$($releaseHistorySections[$_.name].tagPrefix)$($_.version)" })
    $lines += @(
        "$step. Commit the repo changes, but don't push master yet, since that updates the website before its download links work.",
        "$($step + 1). Make draft releases, from the repo root (needs the GitHub CLI, see GitHub CLI setup in release_process/readme.md). This tags the commit and pushes only the tags. Rerun it to add files that were missing, i.e. the signed Mac zip:",
        "     $publishCommand",
        "$($step + 2). Look over the drafts on GitHub, then make them public. This also pushes master, which updates the website:",
        "     $publishCommand -publish",
        "",
        "Without the GitHub CLI, do the last two steps by hand:",
        "- Tag the commit and push only the tags: $(($tags | ForEach-Object { "git tag $_" }) -join '; '); git push origin $($tags -join ' ')",
        "- Make a GitHub release for each folder here ($(($components | ForEach-Object { $_.name }) -join ', ')), filled in from the README.txt in it.",
        "- Push master (git push). The website updates, with download links that now work.",
        "",
        "The release scripts never delete anything, so delete this folder yourself once it's uploaded."
    )
    Write-ReleaseReadme $runFolder $lines
}

# A dry run's stand-ins for the zips a build would write, so the run folder has its real layout without building
function New-PlaceholderFiles([string]$folder, [string[]]$fileNames) {
    foreach ($fileName in $fileNames) {
        [System.IO.File]::WriteAllBytes((Join-Path $folder $fileName), [byte[]]@())
    }
}

function Assert-ReleaseFilesExist([string]$folder, [string[]]$fileNames) {
    foreach ($fileName in $fileNames) {
        if (-not (Test-Path -LiteralPath (Join-Path $folder $fileName) -PathType Leaf)) {
            throw "The build didn't write $fileName to $folder. Its zip naming may have changed, so update the release scripts to match"
        }
    }
}

function Set-VersionSpans([string]$text, [string]$file, [string]$className, [string]$version) {
    $pattern = "(class=""[^""]*\b$className\b[^""]*"">)v[^<]*(<)"
    if ($text -notmatch $pattern) {
        throw "No .$className span found in $file to write the version in"
    }
    return [regex]::Replace($text, $pattern, "`${1}v$version`${2}")
}

# Sets the link's path in the GitHub repo, which site.js turns into the full link
function Set-DownloadLink([string]$text, [string]$file, [string]$key, [string]$githubPath) {
    $pattern = "(<a\b[^>]*\bdata-download=""$key""[^>]*\bdata-github="")[^""]*("")"
    $count = [regex]::Matches($text, $pattern).Count
    if ($count -ne 1) {
        throw "Expected one <a data-download=""$key"" data-github=""...""> in $file (with data-download first), found $count"
    }
    return [regex]::Replace($text, $pattern, "`${1}$githubPath`${2}")
}

function Write-ReleaseReadme([string]$folder, [string[]]$lines) {
    [System.IO.File]::WriteAllText((Join-Path $folder 'README.txt'), (($lines -join "`r`n") + "`r`n"))
}

# What a component's GitHub release is made of. Only game releases are marked latest, and only they have a file that's signed by hand
function Get-ReleaseInfo([string]$component, [string]$version) {
    $shortName = Get-VersionsConst 'ShortGameName'
    $release = @{ tag = "$($releaseHistorySections[$component].tagPrefix)$version"; latest = $component -ceq 'game'; signedMacFile = '' }
    switch ($component) {
        'game' {
            $release.title = "$(Get-VersionsConst 'GameName') v$version"
            $release.files = @((Get-GameZipNames $version).Values)
            $release.signedMacFile = (Get-GameZipNames $version)['game-mac']
        }
        'relay' {
            $release.title = "$shortName Relay Server v$version"
            $release.files = @((Get-RelayZipNames $version).Values)
        }
        'editors' {
            $release.title = "$shortName Editors v$version"
            $release.files = @(Get-EditorZipName $version)
        }
    }
    return $release
}

# A release folder's README: what goes in GitHub's new release form
function Write-GitHubFormReadme([string]$folder, [hashtable]$release) {
    $title = $release.title
    $tag = $release.tag
    $lines = @(
        "$title release",
        "",
        "publish.ps1 does this for you (see the README one folder up). To do it by hand instead, on GitHub, open Releases > Draft a new release, and fill in:",
        "- Choose a tag: pick $tag (pushed by the checklist in the README one folder up)",
        "- Release title: $title",
        "- Description: the $tag change notes from docs/release_history.html",
        "- Attach these files (only the zips, not the folders):"
    )
    $lines += @($release.files | ForEach-Object { "    $_" })
    $lines += If ($release.latest) {"- Check ""Set as the latest release"""} Else {"- Uncheck ""Set as the latest release"" (only game releases are the latest)"}
    $lines += "- Publish release"
    Write-ReleaseReadme $folder $lines
}

# Turns an exception into guidance on what the failed run left behind
function Invoke-Release([string]$name, [string]$doneMessage, [scriptblock]$body) {
    try {
        & $body
    }
    catch {
        Write-Host ""
        Write-Host "$name failed: $($_.Exception.Message)" -ForegroundColor Red
        if ($changedRepoFiles.Count -gt 0) {
            Write-Host "These repo files were already changed for the release:" -ForegroundColor Yellow
            $changedRepoFiles | ForEach-Object { Write-Host "  $_" -ForegroundColor Yellow }
            Write-Host "Rerunning with the same version keeps them as is. Otherwise revert them with git." -ForegroundColor Yellow
        }
        if ($releaseFolders.Count -gt 0) {
            $folderMessage = If ($isBuildComplete) {"The complete build is in this folder:"} Else {"The partial build is left in this folder, which a rerun doesn't need. Delete it whenever:"}
            Write-Host $folderMessage -ForegroundColor Yellow
            $releaseFolders | ForEach-Object { Write-Host "  $_" -ForegroundColor Yellow }
        }
        throw
    }
    Write-Host ""
    Write-Host $doneMessage -ForegroundColor Green
    if ($changedRepoFiles.Count -gt 0) {
        Write-Host "Changed in the repo (not committed):"
        $changedRepoFiles | ForEach-Object { Write-Host "  $_" }
    }
    Write-Host "Next, follow the README.txt in:"
    $releaseFolders | ForEach-Object { Write-Host "  $_" }
}

function Get-ZipBaseName([string]$name) {
    return $name.Replace(' ', '_')
}

# ---------------------------------------------------------------- Game

# Matches build.ps1's zip names, keyed by the website's data-download keys. The Mac one is what sign_mac_app.command writes
function Get-GameZipNames([string]$version) {
    $exeName = Get-VersionsConst 'ExeName'
    $baseName = Get-ZipBaseName $exeName
    return [ordered]@{
        'game-windows' = "${baseName}_Windows_v$version.zip"
        'game-windows-x86' = "${baseName}_Windows_x86_v$version.zip"
        'game-mac' = "${baseName}_Mac_v$version.zip"
        'game-mac-intel' = "${baseName}_Mac_Intel_v$version.zip"
        'game-linux' = "$($exeName.Replace(' ', ''))_Linux_v$version.zip"
    }
}

function Get-UnsignedMacZipName([string]$version) {
    return "$(Get-ZipBaseName (Get-VersionsConst 'ExeName'))_Mac_unsigned_v$version.zip"
}

# The Mac build nests assets deepest, in the app's Contents/Resources, and Windows PowerShell can't copy past 260 characters
function Assert-GamePathLengths([string]$folder, [string]$version) {
    $exeName = Get-VersionsConst 'ExeName'
    $resourcesPath = Join-Path $folder "$exeName Mac unsigned v$version\$exeName.app\Contents\Resources"
    # Missing assets are left to build.ps1, which says how to export them
    if (-not (Test-Path -LiteralPath "$repoRoot\assets" -PathType Container)) { return }
    $longest = Get-ChildItem -LiteralPath "$repoRoot\assets" -Recurse -File | Sort-Object { $_.FullName.Length } -Descending | Select-Object -First 1
    if (-not $longest) { return }
    $relativePath = $longest.FullName.Substring($repoRoot.Length + 1)
    $length = $resourcesPath.Length + 1 + $relativePath.Length
    if ($length -ge 260) {
        throw "The Mac build would copy $relativePath to a $length character path, past Windows' 260 limit. Use a shorter -outputPath"
    }
}

# Adds an entry (heading, download link, an empty bullet for the notes) at the top of the component's section, whose id is the release's tag
function Add-ReleaseHistoryEntry([string]$component, [string]$version) {
    $file = 'docs\release_history.html'
    $section = $releaseHistorySections[$component]
    $tag = "$($section.tagPrefix)$version"
    $original = Read-RepoFile $file
    if ($original.Contains("<h3 id=""$tag"">")) {
        Write-Output "$file already has a $tag entry, keeping it"
        return
    }
    $sectionStart = [regex]::Match($original, "<section\b[^>]*\bid=""$($section.id)""")
    if (-not $sectionStart.Success) {
        throw "No <section id=""$($section.id)""> found in $file to add the $tag entry to"
    }
    $sectionEnd = $original.IndexOf('</section>', $sectionStart.Index)
    $firstEntry = [regex]::new('(?m)^[ \t]*<h3 id="').Match($original, $sectionStart.Index)
    $insertAt = If ($firstEntry.Success -and $firstEntry.Index -lt $sectionEnd) {$firstEntry.Index} Else {$original.LastIndexOf("`n", $sectionEnd) + 1}
    $newline = If ($original.Contains("`r`n")) {"`r`n"} Else {"`n"}
    $indent = '    '
    $entry = @(
        "$indent<h3 id=""$tag"">v$version</h3>",
        "$indent<p class=""web-only""><a data-github=""releases/tag/$tag"">Download v$version</a></p>",
        "$indent<ul>",
        "$indent  <li></li>",
        "$indent</ul>"
    ) -join $newline
    Write-RepoFile $file $original $original.Insert($insertAt, "$entry$newline")
    if ($component -ceq 'game') {
        Write-Warning "Added an empty $tag entry to $file. The offline help in the game builds shows it empty, so for the notes to be in the download too, write them before running the release"
    }
}

function Update-GameRepoFiles([string]$version) {
    Set-VersionsConst 'EngineVersion' $version
    $file = 'docs\index.html'
    $original = Read-RepoFile $file
    $updated = Set-VersionSpans $original $file 'game-version' $version
    $zipNames = Get-GameZipNames $version
    foreach ($key in $zipNames.Keys) {
        $updated = Set-DownloadLink $updated $file $key "releases/download/v$version/$($zipNames[$key])"
    }
    Write-RepoFile $file $original $updated
    Add-ReleaseHistoryEntry 'game' $version
}

# build.ps1 exports the music and skins itself, but only checks that maps and sprites were exported at some point.
# Runs after the version changes, since map exports are stamped with the editor version
function Export-MapsAndSprites {
    Write-Host "=== Exporting maps and sprites ==="
    & "$repoRoot\src\Editor\export_workspaces.ps1"
    if ($LASTEXITCODE -ne 0) {
        throw "Exporting the maps and sprites failed, see the output above"
    }
}

function Build-GameRelease([string]$folder, [string]$version) {
    foreach ($os in @('win-x64', 'win-x86', 'osx-arm64', 'osx-x64', 'linux-x64')) {
        Write-Output "=== Building the game for $os ==="
        & $engineBuildScript -target game -os $os -baseOutputPath $folder -release true -folder false
    }
    Assert-ReleaseFilesExist $folder (Get-GameBuildZipNames $version)
}

# What the builds write, with the Mac zip still unsigned
function Get-GameBuildZipNames([string]$version) {
    $zipNames = Get-GameZipNames $version
    return @($zipNames.Keys | Where-Object { $_ -cne 'game-mac' } | ForEach-Object { $zipNames[$_] }) + (Get-UnsignedMacZipName $version)
}

# ---------------------------------------------------------------- Relay server

function Get-RelayZipNames([string]$version) {
    $baseName = Get-ZipBaseName "$(Get-VersionsConst 'ShortGameName') Relay Server"
    return [ordered]@{
        'relay-windows' = "${baseName}_Windows_v$version.zip"
        'relay-linux' = "${baseName}_Linux_v$version.zip"
    }
}

function Update-RelayRepoFiles([string]$version) {
    Set-VersionsConst 'RelayServerVersion' $version
    $file = 'docs\netplay.html'
    $original = Read-RepoFile $file
    $updated = Set-VersionSpans $original $file 'relay-version' $version
    $zipNames = Get-RelayZipNames $version
    foreach ($key in $zipNames.Keys) {
        $updated = Set-DownloadLink $updated $file $key "releases/download/relay-v$version/$($zipNames[$key])"
    }
    Write-RepoFile $file $original $updated
    Add-ReleaseHistoryEntry 'relay' $version
}

function Build-RelayRelease([string]$folder, [string]$version) {
    foreach ($os in @('win-x64', 'linux-x64')) {
        Write-Output "=== Building the relay server for $os ==="
        & $engineBuildScript -target relay -os $os -baseOutputPath $folder -release true -folder false
    }
    Assert-ReleaseFilesExist $folder @((Get-RelayZipNames $version).Values)
}

# ---------------------------------------------------------------- Editors

function Get-EditorZipName([string]$version) {
    return "$(Get-ZipBaseName "$(Get-VersionsConst 'ShortGameName') Editors")_v$version.zip"
}

function Update-EditorRepoFiles([string]$version) {
    Set-VersionsConst 'EditorVersion' $version
    $file = 'docs\modding_and_tools.html'
    $original = Read-RepoFile $file
    $updated = Set-VersionSpans $original $file 'editor-version' $version
    $updated = Set-DownloadLink $updated $file 'editors' "releases/download/editors-v$version/$(Get-EditorZipName $version)"
    Write-RepoFile $file $original $updated
    Add-ReleaseHistoryEntry 'editors' $version
}

# Forward slash entry names, since Windows PowerShell 5.1's Compress-Archive writes backslashes. Zips the contents, not the folder,
# since Windows' Extract All already makes a folder named after the zip
function New-ZipOfFolderContents([string]$folderPath, [string]$zipPath) {
    Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
    $fullPath = (Resolve-Path -LiteralPath $folderPath).Path
    $zip = [System.IO.Compression.ZipFile]::Open($zipPath, [System.IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($file in Get-ChildItem -LiteralPath $fullPath -Recurse -File) {
            $relativeName = $file.FullName.Substring($fullPath.Length + 1).Replace('\', '/')
            [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $file.FullName, $relativeName, [System.IO.Compression.CompressionLevel]::Optimal)
        }
    }
    finally {
        $zip.Dispose()
    }
}

function Build-EditorRelease([string]$folder, [string]$version) {
    Write-Output "=== Building the editors ==="
    & $editorBuildScript -OutputPath $folder -Platform x64
    $buildPath = Join-Path $folder "$(Get-VersionsConst 'ShortGameName') Editors v$version"
    if (-not (Test-Path -LiteralPath $buildPath -PathType Container)) {
        throw "The editor build didn't write $buildPath. Its folder naming may have changed, so update the release scripts to match"
    }
    New-ZipOfFolderContents $buildPath (Join-Path $folder (Get-EditorZipName $version))
}
