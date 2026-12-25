param(
[Parameter(Mandatory=$true)]
[string]
[ValidateSet('game', 'relay', 'all')]
$target,

[string]
$baseOutputPath = '',

[string]
[ValidateSet('win-x86', 'win-x64', 'linux-x64', 'osx-x64', 'osx-arm64')]
$os = 'win-x64',

[string]
[ValidateSet('false', 'true')]
$sc = 'true',

[string]
[ValidateSet('false', 'true')]
$includeAssets = 'true',

[string]
[ValidateSet('false', 'true')]
$includeHelp = 'true',

# With false, only the folder is built. Mac and Linux keep their folder then, though it's only useful for checking what went in,
# since the executable permissions are only set in the zip
[string]
[ValidateSet('false', 'true')]
$zip = 'true',

# Whether a zipped build keeps its folder next to the zip. By default Windows game builds and relay server builds do, for local testing,
# while Mac and Linux game builds don't, since their folder made on Windows is only useful for checking what went in
[string]
[ValidateSet('', 'false', 'true')]
$folder = '',

# Set by the release scripts in release_process/, so zips never get a dev build number
[string]
[ValidateSet('false', 'true')]
$release = 'false'
)

$ErrorActionPreference = "Stop"

# Paths are relative to this script rather than the working directory, so it can be run from anywhere
$engineRoot = (Resolve-Path "$PSScriptRoot\..").Path
$repoRoot = (Resolve-Path "$PSScriptRoot\..\..\..").Path

# Versions live in Versions.cs. Read them from there and enforce that engine and relay server share everything but PATCH
$versionsSource = Get-Content "$engineRoot\..\Shared\Versions.cs" -Raw
function Get-StringConst([string]$constName) {
    if ($versionsSource -notmatch "const\s+string\s+$constName\s*=\s*""([^""]*)""") {
        throw "Could not find $constName in Versions.cs"
    }
    return $Matches[1]
}

function Get-VersionConst([string]$constName) {
    $value = Get-StringConst $constName
    # BREAK.PATCH, or MAJOR.BREAK.PATCH for a fork that wants a big update number
    if ($value -notmatch '^\d+(\.\d+){1,2}$') {
        throw "$constName '$value' in Versions.cs is not a valid BREAK.PATCH or MAJOR.BREAK.PATCH version"
    }
    return $value
}

$exeName = Get-StringConst 'ExeName'
$isLinuxBuild = $os -eq 'linux-x64'
$engineVersion = Get-VersionConst 'EngineVersion'
$relayServerVersion = Get-VersionConst 'RelayServerVersion'

$engineCompatPrefix = $engineVersion.Substring(0, $engineVersion.LastIndexOf('.'))
$relayServerCompatPrefix = $relayServerVersion.Substring(0, $relayServerVersion.LastIndexOf('.'))
if ($engineCompatPrefix -ne $relayServerCompatPrefix) {
    throw "Engine version ($engineVersion) and relay server version ($relayServerVersion) in Versions.cs must share everything but PATCH"
}

$isMac = $os.StartsWith('osx-')
if ($isMac -and $target -eq 'relay') {
    throw "The relay server isn't built for Mac"
}
$buildGame = ($target -eq 'game') -or ($target -eq 'all')
$buildRelayServer = (($target -eq 'relay') -or ($target -eq 'all')) -and -not $isMac

$keepGameFolder = If ($folder -ne '') {$folder -eq 'true'} Else {-not ($isMac -or $isLinuxBuild)}
$keepRelayServerFolder = $folder -ne 'false'
if ($zip -ne 'true' -and $folder -eq 'false') {
    throw "-zip false with -folder false would keep nothing"
}

$buildDescriptions = @()
if ($buildGame) { $buildDescriptions += "engine $engineVersion" }
if ($buildRelayServer) { $buildDescriptions += "relay server $relayServerVersion" }
Write-Output "Building $($buildDescriptions -join ' and ')"

if ($baseOutputPath -eq "") {
    $baseOutputPath = [Environment]::GetFolderPath([System.Environment+SpecialFolder]::Desktop);
    if (-Not (Test-Path -LiteralPath $baseOutputPath)) {
        Write-Error "baseOutputPath parameter not provided, and could not get Desktop path as default. Please provide OutputPath parameter."
        exit 1
    }
}


$scStr = If ($sc -eq 'true') {"_sc"} Else {""}
$osStr = $os.Replace('-','_')
# Mac has a separate build per CPU, since a universal (both CPUs in one) app can't be made from Windows
# The Apple Silicon zip can't be uploaded as is, since it has to be signed on a Mac first (see sign_mac_app.command), so its name says so
# Zips are tagged with their platform so they can sit side by side for download, but what Mac zips unzip to isn't
$platformName = switch ($os) { 'linux-x64' {"Linux"} 'osx-x64' {"Mac Intel"} 'osx-arm64' {"Mac"} 'win-x86' {"Windows x86"} default {"Windows"} }
function Get-OutputName([string]$baseName, [string]$platform, [string]$version, [bool]$noSpaces) {
    $name = (@($baseName, $platform, "v$version") | Where-Object { $_ }) -join ' '
    if ($noSpaces) { $name = $name.Replace(' ', '_') }
    return $name
}
# An optional, unversioned dev build counter shared by every OS. If the file exists, each zipping build bumps it and tags its zips with it.
# Without the file, zips are named as usual
$devBuildVersionPath = "$PSScriptRoot\dev_build_version.txt"
$devBuildSuffix = ''
if ($zip -eq 'true' -and $release -ne 'true' -and (Test-Path -LiteralPath $devBuildVersionPath -PathType Leaf)) {
    $devBuildText = [System.IO.File]::ReadAllText($devBuildVersionPath).Trim()
    if ($devBuildText -notmatch '^\d+$') {
        throw "$devBuildVersionPath should hold just a whole number, but holds '$devBuildText'"
    }
    $devBuildNumber = [int]$devBuildText + 1
    [System.IO.File]::WriteAllText($devBuildVersionPath, "$devBuildNumber")
    $devBuildSuffix = "_dev$devBuildNumber"
    Write-Output "Dev build $devBuildNumber"
}
# Zips never have spaces, so their download URLs don't need escaping
function Get-ZipName([string]$folderName) {
    return "$($folderName.Replace(' ', '_'))$devBuildSuffix"
}
function Get-ZipPath([string]$folderPath) {
    return "$(Split-Path $folderPath -Parent)\$(Get-ZipName (Split-Path $folderPath -Leaf)).zip"
}
$gameBaseName = If ($isLinuxBuild) {$exeName.Replace(' ', '')} Else {$exeName}
$gameFolderName = Get-OutputName $gameBaseName $(If ($os -eq 'osx-arm64') {"$platformName unsigned"} Else {$platformName}) $engineVersion $isLinuxBuild
$gameOutputPath = "$baseOutputPath\$gameFolderName"
$relayServerBaseName = "$(Get-StringConst 'ShortGameName') Relay Server"
$relayServerOutputPath = "$baseOutputPath\$(Get-OutputName $relayServerBaseName $platformName $relayServerVersion $true)"

$outputPaths = @()
if ($buildGame) { $outputPaths += $gameOutputPath }
if ($buildRelayServer) { $outputPaths += $relayServerOutputPath }

# Required for Remove-BuildFolder's deletion to be safe: every output folder must be new, so it only ever holds what this run put there.
# -LiteralPath since a plain path with [ or ] would be treated as a wildcard pattern and could miss a folder that exists
foreach ($path in $outputPaths) {
    foreach ($existingPath in @($path, (Get-ZipPath $path))) {
        if (Test-Path -LiteralPath $existingPath) {
            throw "Build output path already exists, remove it first: $existingPath"
        }
    }
}

# Sprites, spritesheets and maps are gitignored, so a fresh checkout would otherwise build a game that can't start. Music and skins are exported below
if ($buildGame -and $includeAssets -eq 'true') {
    $missingExports = @()
    foreach ($typeFolderName in @('sprites', 'spritesheets')) {
        $typeFolderPath = "$repoRoot\assets\$typeFolderName"
        # Filtered by extension since a crashed export can leave just its .editor_export sentinel
        $exportedFiles = if (Test-Path -LiteralPath $typeFolderPath) { Get-ChildItem -LiteralPath $typeFolderPath -Recurse -File | Where-Object { $_.Name -match '\.(json|png)(\.bin)?$' } } else { $null }
        if (-not ($exportedFiles | Select-Object -First 1)) {
            $missingExports += $typeFolderName
        }
    }
    $mapsPath = "$repoRoot\assets\maps"
    $exportedMaps = if (Test-Path -LiteralPath $mapsPath) { Get-ChildItem -LiteralPath $mapsPath -Directory | Where-Object { (Test-Path -LiteralPath "$($_.FullName)\map.json.bin") -or (Test-Path -LiteralPath "$($_.FullName)\map.json") } } else { $null }
    if (-not ($exportedMaps | Select-Object -First 1)) {
        $missingExports += 'maps'
    }
    if ($missingExports.Count -gt 0) {
        throw "No exported $($missingExports -join ', ') in $repoRoot\assets. These aren't checked in: export the sprites from the sprite editor (into assets) and each map from the map editor (into assets\maps\<map name>), then build again"
    }
}

if ($buildGame) {
    & "$PSScriptRoot\validate_shaders.ps1"
}

$constant = "WINDOWS"
If ($os -eq 'linux-x64')
{
    $constant = "LINUX"
}
ElseIf ($isMac)
{
    $constant = "MAC"
}

# Replace the local repo path in the debug info, otherwise stack traces in player logs show the build machine's folders (possible privacy issue).
# SourceLink is off since its JSON in the .pdb keeps the unmapped path.
# Toggling these doesn't trigger a recompile, so use a separate intermediate folder to never reuse IDE-compiled output
$shippingArgs = "-p:PathMap=$repoRoot\=/_/", "-p:EnableSourceLink=false", "-p:IntermediateOutputPath=obj/ship_$osStr/"

# Newer SDKs ad-hoc sign the Mac executable even when building on Windows, but that signature doesn't cover the rest of the .app bundle,
# so macOS says the downloaded app "is damaged". Unsigned, it gets the usual unidentified developer prompt instead. Apple Silicon Macs won't run
# unsigned native code at all though, so the Apple Silicon zip comes with mac_files/sign_mac_app.command, to sign it on a Mac before uploading
if ($isMac) {
    $shippingArgs += "-p:_EnableMacOSCodeSign=false"
}

# Trim the unused parts of the bundled .NET runtime. Partial mode only trims framework assemblies, so the game's own code and packages that
# rely on reflection (protobuf-net, System.Text.Json models, Control.All) stay intact. Reflection-based JSON is off by default when trimming.
# The trim analyzer is off since it only repeats the linker's warnings, which are checked against a baseline below
$trimmed = $sc -eq 'true'
if ($trimmed) {
    $shippingArgs += "-p:PublishTrimmed=true", "-p:TrimMode=partial", "-p:JsonSerializerIsReflectionEnabledByDefault=true", "-p:EnableTrimAnalyzer=false"
}

# Keys trim warnings by code and the method they're in (or the package, for a package's summary warning), not line numbers, so code moving
# around doesn't invalidate the baseline
function Get-TrimWarningKey([string]$line) {
    if ($line -notmatch 'warning (IL2\d{3}): (.*)$') { return $null }
    $code = $Matches[1]
    $message = $Matches[2] -replace '\s*\[[^\]]+\]\s*$', ''
    if ($code -eq 'IL2104' -and $message -match "Assembly '([^']+)'") { return "$code $($Matches[1])" }
    if ($line -match 'analysis warning' -and $message -match '^(.+?): ') { return "$code $($Matches[1])" }
    return "$code $message"
}

$trimBaselinePath = "$PSScriptRoot\trim_warnings_baseline.txt"

# A new trim warning means new reflection or serialization that the linker can't follow. With partial trimming it only breaks if it reaches
# framework types, and only in release builds, so it fails the build to get a look before shipping.
# Warnings already in the baseline were reviewed, so they're left out of the output and just counted, leaving new ones easy to spot
function Publish-Project([string]$name, [string]$projectPath, [string]$outputPath, [string[]]$extraArgs) {
    if ($trimmed) {
        $baseline = @(Get-Content $trimBaselinePath | ForEach-Object { $_.Trim() } | Where-Object { $_ -and -not $_.StartsWith('#') })
        $knownWarnings = New-Object 'System.Collections.Generic.HashSet[string]'
        $newWarnings = New-Object 'System.Collections.Generic.HashSet[string]'
        dotnet publish $projectPath -o $outputPath -c Release -r $os --self-contained $sc -p:PublishSingleFile=True @extraArgs @shippingArgs | ForEach-Object {
            $line = "$_"
            $key = Get-TrimWarningKey $line
            if ($key -and $baseline -contains $key) {
                [void]$knownWarnings.Add($key)
                return
            }
            if ($key) { [void]$newWarnings.Add($key) }
            Write-Host $line
        }
    }
    else {
        dotnet publish $projectPath -o $outputPath -c Release -r $os --self-contained $sc -p:PublishSingleFile=True @extraArgs @shippingArgs
    }
    if ($LASTEXITCODE -ne 0) {
        throw "$name build failed"
    }
    if ($trimmed) {
        Write-Output "$name build: hid $($knownWarnings.Count) known trim warnings listed in $trimBaselinePath"
        if ($newWarnings.Count -gt 0) {
            throw "$name build has $($newWarnings.Count) new trim warnings:`n  $(@($newWarnings | Sort-Object) -join "`n  ")`n`nCheck each doesn't reflect over or serialize framework types (see the full warnings above), then add its line to $trimBaselinePath and rebuild"
        }
    }
}

# Zip the contents of the folder, not the folder itself, so unzipping doesn't create a nested folder. Windows and the Linux file managers make
# a folder named after the zip themselves. Only the unzip command doesn't, so the site's Linux instructions pass it a folder.
# Entries are added by hand as Windows PowerShell 5.1's Compress-Archive and ZipFile.CreateFromDirectory both write backslash paths, which break on Linux.
# If $unixExecutableEntries is given, every entry gets Unix permissions and those entries are marked executable, so they run straight after unzipping.
function New-ZipOfContents([string]$folderPath, [string[]]$unixExecutableEntries = @()) {
    Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
    $fullPath = (Resolve-Path -LiteralPath $folderPath).Path
    $zipPath = Get-ZipPath $fullPath
    $zip = [System.IO.Compression.ZipFile]::Open($zipPath, [System.IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($file in Get-ChildItem -LiteralPath $fullPath -Recurse -File) {
            $relativeName = $file.FullName.Substring($fullPath.Length + 1).Replace('\', '/')
            $entry = [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $file.FullName, $relativeName, [System.IO.Compression.CompressionLevel]::Optimal)
            if ($unixExecutableEntries.Count -gt 0) {
                # Regular file mode (0100644, or 0100755 if executable) in the high 16 bits
                $mode = If ($unixExecutableEntries -ccontains $relativeName) {0x81ED} Else {0x81A4}
                $entry.ExternalAttributes = $mode -shl 16
            }
        }
    }
    finally {
        $zip.Dispose()
    }

    if ($unixExecutableEntries.Count -gt 0) {
        Set-ZipMadeByUnix $zipPath
    }
}

# Unzippers (macOS Archive Utility included) only apply the Unix permissions if the entry says it was made on Unix, and .NET Framework
# always writes "made on Windows". So patch the "version made by" host byte of every central directory entry to 3 (Unix)
function Set-ZipMadeByUnix([string]$zipPath) {
    $bytes = [System.IO.File]::ReadAllBytes($zipPath)
    $endOfCentralDir = -1
    for ($i = $bytes.Length - 22; $i -ge 0; $i--) {
        if ([BitConverter]::ToUInt32($bytes, $i) -eq 0x06054b50) { $endOfCentralDir = $i; break }
    }
    if ($endOfCentralDir -lt 0) {
        throw "Could not find the zip central directory of $zipPath"
    }

    $offset = [int][BitConverter]::ToUInt32($bytes, $endOfCentralDir + 16)
    $patchedCount = 0
    while ([BitConverter]::ToUInt32($bytes, $offset) -eq 0x02014b50) {
        $bytes[$offset + 5] = 3
        $patchedCount++
        $nameLength = [BitConverter]::ToUInt16($bytes, $offset + 28)
        $extraLength = [BitConverter]::ToUInt16($bytes, $offset + 30)
        $commentLength = [BitConverter]::ToUInt16($bytes, $offset + 32)
        $offset += 46 + $nameLength + $extraLength + $commentLength
    }
    if ($patchedCount -eq 0) {
        throw "Found no zip central directory entries in $zipPath"
    }
    [System.IO.File]::WriteAllBytes($zipPath, $bytes)
}

# BE VERY CAREFUL CHANGING THIS: it recursively deletes a folder under the user's chosen output path (their Desktop by default).
# It's only safe because the folder is known to be new: the script refuses to start if it already exists, so it only holds what this run
# just built. Never call it on any other path, never loosen or bypass that existence check, and keep the checks below.
# Used for zip only builds (-folder false, the default for Mac and Linux game builds, whose folder made on Windows is no use)
function Remove-BuildFolder([string]$buildOutputPath) {
    $folderPath = (Resolve-Path -LiteralPath $buildOutputPath).Path
    $zipPath = Get-ZipPath $folderPath
    # $outputPaths holds only the folders this run builds, each checked at the start to not exist yet
    $thisRunsFolders = @($outputPaths | Where-Object { Test-Path -LiteralPath $_ } | ForEach-Object { (Resolve-Path -LiteralPath $_).Path })
    if (-not $exeName -or $thisRunsFolders -cnotcontains $folderPath) {
        throw "Refusing to delete $folderPath, which isn't a build folder this run made"
    }
    if ((Get-Item -LiteralPath $folderPath -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
        throw "Refusing to delete $folderPath, which is a link to another folder"
    }
    if (-not (Test-Path -LiteralPath $zipPath -PathType Leaf)) {
        throw "Refusing to delete $folderPath, since its zip wasn't written"
    }
    Remove-Item -LiteralPath $folderPath -Recurse -Force
}

function Build-Game {
    # On Mac the game is an app bundle: the executable and native libraries go in Contents/MacOS and everything else in
    # Contents/Resources, which the game uses as its working directory. Elsewhere it's all in one folder
    $appPath = "$gameOutputPath\$exeName.app"
    $binariesPath = If ($isMac) {"$appPath\Contents\MacOS"} Else {$gameOutputPath}
    $contentPath = If ($isMac) {"$appPath\Contents\Resources"} Else {$gameOutputPath}

    Publish-Project "Engine" "$engineRoot\Royale2D\Royale2D.csproj" $binariesPath @("-p:DefineConstants=TRACE%3B$constant%3BENGINE")
    New-Item -ItemType Directory -Force $contentPath | Out-Null

    If ($includeAssets -eq 'true')
    {
        # Brings assets/music up to date with the music workspace, only encoding changed tracks. See src/AudioFileAdjuster
        dotnet run --project "$repoRoot\src\AudioFileAdjuster" -c Release -v q -- --export-music
        if ($LASTEXITCODE -ne 0) {
            throw "Exporting the music failed, see the errors above"
        }

        # Brings assets/skins up to date with the skin workspace, leaving out rejected skins and converting each skin ahead of time
        # (generated.bin) so players don't wait on hundreds of conversions. See src/SkinConversion/readme.md
        dotnet run --project "$repoRoot\src\SkinConversion\SkinExporter" -c Release -v q
        if ($LASTEXITCODE -ne 0) {
            throw "Exporting the skins failed, see the errors above"
        }

        $assetsOutputPath = "$contentPath\assets"
        # Windows PowerShell can't copy past 260 characters, and the exports above can add longer paths than the release scripts checked up front
        $longestAsset = Get-ChildItem -LiteralPath "$repoRoot\assets" -Recurse -File | Sort-Object { $_.FullName.Length } -Descending | Select-Object -First 1
        $longestOutputPath = "$contentPath\$($longestAsset.FullName.Substring($repoRoot.Length + 1))"
        if ($longestOutputPath.Length -ge 260) {
            throw "Copying the assets would make a $($longestOutputPath.Length) character path, past Windows' 260 limit: $longestOutputPath. Use a shorter output path"
        }
        New-Item -ItemType Directory -Force $assetsOutputPath | Out-Null
        Get-ChildItem "$repoRoot\assets" | Copy-Item -Destination $assetsOutputPath -Force -Recurse
        # Only the music and skin exports read their manifests, to skip unchanged tracks and voices
        $musicManifestPath = "$assetsOutputPath\music\.music_export_manifest"
        if (Test-Path -LiteralPath $musicManifestPath) { Remove-Item -LiteralPath $musicManifestPath -Force }
        Get-ChildItem -LiteralPath "$assetsOutputPath\skins" -Recurse -File -Filter ".voice_export_manifest" | Remove-Item -Force
    }

    # An offline copy of the website, minus the editor docs (which ship with the editors), opened from help.html at the top so players
    # don't have to dig for index.html. On Mac it goes in its own folder next to the app
    $macHelpFolderName = "$(Get-StringConst 'GameName') Help Guide"
    If ($includeHelp -eq 'true')
    {
        $helpRootPath = If ($isMac) {"$gameOutputPath\$macHelpFolderName"} Else {$gameOutputPath}
        $helpFilesPath = "$helpRootPath\helpfiles"
        New-Item -ItemType Directory -Force $helpFilesPath | Out-Null
        Get-ChildItem "$repoRoot\docs" | Where-Object { $_.Name -ne 'editor' } | Copy-Item -Destination $helpFilesPath -Recurse -Exclude *.aseprite
        $helpRedirect = '<!DOCTYPE html><meta charset="utf-8"><meta http-equiv="refresh" content="0; url=helpfiles/index.html"><title>Help</title><a href="helpfiles/index.html">Open the help</a>'
        [System.IO.File]::WriteAllText("$helpRootPath\help.html", $helpRedirect)
    }

    If ($os -eq 'linux-x64')
    {
        # SFML's audio libraries need OpenAL and specific FLAC/Vorbis/Ogg versions that distros don't reliably provide
        Copy-Item -Path "$PSScriptRoot\linux_libs\*" -Destination $gameOutputPath -Force
    }

    If ($isMac)
    {
        $infoPlist = (Get-Content "$PSScriptRoot\mac_files\Info.plist" -Raw).Replace('$(EngineVersion)', $engineVersion).Replace('$(GameName)', (Get-StringConst 'GameName')).Replace('$(ExeName)', $exeName)
        [System.IO.File]::WriteAllText("$appPath\Contents\Info.plist", $infoPlist)
        Copy-Item -Path "$repoRoot\asset_workspaces\icon_workspace\icon.icns" -Destination $contentPath -Force
    }

    $unixExecutableEntries = @()
    If ($isMac) { $unixExecutableEntries += "$exeName.app/Contents/MacOS/$exeName" }
    ElseIf ($isLinuxBuild) { $unixExecutableEntries += (Get-StringConst 'ShortGameName') }

    If ($os -eq 'osx-arm64')
    {
        # Executable so it can be double-clicked in Finder, which runs .command files in Terminal
        $signScriptPath = "$PSScriptRoot\mac_files\sign_mac_app.command"
        if ([System.IO.File]::ReadAllBytes($signScriptPath) -contains 13) {
            throw "$signScriptPath has Windows line endings, which break it on Mac. Convert it to LF (.gitattributes should keep it that way)"
        }
        $signScript = [System.IO.File]::ReadAllText($signScriptPath).Replace('__SIGNED_ZIP_NAME__', (Get-ZipName (Get-OutputName $exeName $platformName $engineVersion $true))).Replace('__HELP_GUIDE_FOLDER_NAME__', $macHelpFolderName)
        [System.IO.File]::WriteAllText("$gameOutputPath\sign_mac_app.command", $signScript, (New-Object System.Text.UTF8Encoding($false)))
        $unixExecutableEntries += 'sign_mac_app.command'
    }

    if ($zip -ne 'true') { return }

    New-ZipOfContents $gameOutputPath $unixExecutableEntries

    if (-not $keepGameFolder) {
        Remove-BuildFolder $gameOutputPath
    }
}

function Build-RelayServer {
    Publish-Project "Relay server" "$engineRoot\RelayServer\RelayServer.csproj" $relayServerOutputPath @()
    if ($zip -ne 'true') { return }
    $unixExecutableEntries = If ($os -eq 'linux-x64') {@('RelayServer')} Else {@()}
    New-ZipOfContents $relayServerOutputPath $unixExecutableEntries

    if (-not $keepRelayServerFolder) {
        Remove-BuildFolder $relayServerOutputPath
    }
}

if ($buildGame) { Build-Game }
if ($buildRelayServer) { Build-RelayServer }
