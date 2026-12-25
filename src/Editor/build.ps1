param (
    [string]$OutputPath = "",

    [ValidateSet('x86', 'x64', 'AnyCPU')]
    [string]$Platform = "x64"
)

$ErrorActionPreference = "Stop"

# Both editors ship together under one version, read from Versions.cs
$versionsSource = Get-Content "$PSScriptRoot\..\Shared\Versions.cs" -Raw
if ($versionsSource -notmatch 'const\s+string\s+EditorVersion\s*=\s*"([^"]*)"') {
    throw "Could not find EditorVersion in Versions.cs"
}
$version = $Matches[1]
if ($version -notmatch '^\d+\.\d+$') {
    throw "EditorVersion '$version' in Versions.cs is not a valid MAJOR.MINOR version"
}
if ($versionsSource -notmatch 'const\s+string\s+ShortGameName\s*=\s*"([^"]*)"') {
    throw "Could not find ShortGameName in Versions.cs"
}
$shortGameName = $Matches[1]

if ($OutputPath -eq "") {
    $OutputPath = [Environment]::GetFolderPath([System.Environment+SpecialFolder]::Desktop)
    if (-Not (Test-Path $OutputPath)) {
        throw "OutputPath parameter not provided, and could not get Desktop path as default. Please provide OutputPath parameter."
    }
}

# A relative path would resolve against wherever the script happened to be launched from
if ($OutputPath -notmatch '^([A-Za-z]:\\|\\\\)') {
    throw "OutputPath must be a full path (i.e. C:\Builds), got: $OutputPath"
}
if (-Not (Test-Path $OutputPath -PathType Container)) {
    throw "OutputPath folder does not exist: $OutputPath"
}

$buildPath = Join-Path $OutputPath "$shortGameName Editors v$version"
if (Test-Path $buildPath) {
    throw "Build output path already exists, remove it first: $buildPath"
}

if (-Not (Get-Command "dotnet" -ErrorAction SilentlyContinue)) {
    throw "The 'dotnet' command-line tool is not installed or not in PATH."
}

$repoRoot = (Resolve-Path "$PSScriptRoot\..\..").Path

# Keeps the local repo path out of the shipped .dll and .pdb files, same as the engine's build.ps1 (see its shippingArgs)
$shippingArgs = "-p:PathMap=$repoRoot\=/_/", "-p:EnableSourceLink=false", "-p:IntermediateOutputPath=obj/ship_editors_$Platform/"

function Build-Editor([string]$name, [string]$projectFile) {
    $editorOutputPath = Join-Path $buildPath $name
    Write-Output "Building $name $version ($Platform)..."
    & dotnet build "$PSScriptRoot\$projectFile" -c Release -p:Platform=$Platform -p:Version=$version --output $editorOutputPath @shippingArgs
    if ($LASTEXITCODE -ne 0) {
        throw "$name build failed"
    }
}

# Only the ones the editors can open, so not music_workspace or skin_workspace
$mapWorkspaceNames = @(Get-ChildItem "$repoRoot\asset_workspaces\map_workspaces" -Directory -Filter "*_workspace" | Select-Object -ExpandProperty Name)
if ($mapWorkspaceNames.Count -eq 0) {
    throw "No map workspaces found in $repoRoot\asset_workspaces\map_workspaces"
}
$workspacePaths = @($mapWorkspaceNames | ForEach-Object { "asset_workspaces/map_workspaces/$_" }) + "asset_workspaces/sprite_workspace"

if (-Not (Get-Command "git" -ErrorAction SilentlyContinue)) {
    throw "The 'git' command-line tool is not installed or not in PATH."
}

New-Item -Path $buildPath -ItemType Directory | Out-Null

Build-Editor "Map Editor" "MapEditor\MapEditor.csproj"
Build-Editor "Sprite Editor" "SpriteEditor\SpriteEditor.csproj"

# The website's editor docs, opened from help.html so players don't have to dig for index.html.
# Destination doesn't exist yet, so this copies the folder's contents as helpfiles
$helpGuidePath = Join-Path $buildPath "Help Guide"
New-Item -Path $helpGuidePath -ItemType Directory | Out-Null
Copy-Item -Path "$repoRoot\docs\editor" -Destination (Join-Path $helpGuidePath "helpfiles") -Recurse -Exclude *.aseprite
$helpRedirect = '<!DOCTYPE html><meta charset="utf-8"><meta http-equiv="refresh" content="0; url=helpfiles/index.html"><title>Help</title><a href="helpfiles/index.html">Open the help</a>'
[System.IO.File]::WriteAllText((Join-Path $helpGuidePath "help.html"), $helpRedirect)

# Copies only git tracked files, since untracked ones like workspace_preferences.json hold the dev's own absolute paths
# The editors open these by default, see GetOfficialWorkspacePath
$officialMapWorkspacesPath = Join-Path $buildPath "Map Editor\Official Map Workspaces"
$officialSpriteWorkspacePath = Join-Path $buildPath "Sprite Editor\Official Sprite Workspace"
foreach ($workspacePath in $workspacePaths) {
    $workspaceName = Split-Path $workspacePath -Leaf
    Write-Output "Copying workspace $workspaceName..."
    $workspaceOutputPath = If ($workspaceName -eq "sprite_workspace") {$officialSpriteWorkspacePath} Else {Join-Path $officialMapWorkspacesPath $workspaceName}
    $trackedFiles = @(& git -C $repoRoot -c core.quotePath=false ls-files -- $workspacePath)
    if ($LASTEXITCODE -ne 0 -or $trackedFiles.Count -eq 0) {
        throw "Could not list the git tracked files of $workspacePath"
    }
    foreach ($relativePath in $trackedFiles) {
        if ((Split-Path $relativePath -Leaf) -eq ".gitignore") { continue }
        $destination = Join-Path $workspaceOutputPath ($relativePath.Substring("$workspacePath/".Length).Replace('/', '\'))
        New-Item -ItemType Directory -Force (Split-Path $destination -Parent) | Out-Null
        Copy-Item -LiteralPath (Join-Path $repoRoot $relativePath) -Destination $destination
    }
}

Write-Output "Build succeeded! Output is located at '$buildPath'."
