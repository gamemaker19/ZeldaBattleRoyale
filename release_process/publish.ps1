# Puts a run folder made by release.ps1 on GitHub, with the GitHub CLI (gh). Without -publish, it tags the release commit, pushes just the
# tags and makes a draft release per series, which only people with write access to the repo can see. Rerunning adds zips that were
# missing, i.e. the signed Mac one. With -publish, it makes complete drafts public, then pushes master, which updates the website.
# It never deletes or overwrites a tag, release or uploaded file. See readme.md
param(
[string]
$runFolder = '',

[switch]
$publish
)

. "$PSScriptRoot\release_common.ps1"

# What the release changes in the repo, which has to be committed before tagging
$releaseRepoFiles = @('src/Shared/Versions.cs', 'docs/index.html', 'docs/internet_server.html', 'docs/modding_and_tools.html', 'docs/release_history.html')

function Invoke-Checked([string]$failMessage, [scriptblock]$command) {
    $output = & $command
    if ($LASTEXITCODE -ne 0) { throw "$failMessage (see the output above)" }
    return $output
}

# Also looks where it installs to, since terminals opened before installing it don't have it on their PATH
function Get-GitHubCli {
    if (Get-Command gh -ErrorAction SilentlyContinue) { return 'gh' }
    $installedPath = "$env:ProgramFiles\GitHub CLI\gh.exe"
    if (Test-Path -LiteralPath $installedPath -PathType Leaf) { return $installedPath }
    throw "The GitHub CLI (gh) isn't installed. See GitHub CLI setup in release_process/readme.md"
}

# The owner/name of the repo, which the website's download links have to agree on
function Get-GitHubRepo {
    $originUrl = Invoke-Checked "Couldn't read git's origin remote" { git -C $repoRoot remote get-url origin }
    if ($originUrl -notmatch 'github\.com[:/]([^/]+/[^/]+?)(\.git)?/?$') { throw "git's origin isn't a GitHub repo: $originUrl" }
    $originRepo = $Matches[1]
    if ((Read-RepoFile 'docs\site.js') -notmatch 'const githubRepo = "https://github\.com/([^/"]+/[^/"]+)"') {
        throw "Could not find githubRepo in docs/site.js"
    }
    if ($Matches[1] -ne $originRepo) {
        throw "The website's download links go to $($Matches[1]) (githubRepo in docs/site.js), but git's origin is $originRepo"
    }
    return $originRepo
}

# The release's bullets in docs/release_history.html, as a Markdown list
function Get-ReleaseNotes([string]$tag) {
    $file = 'docs\release_history.html'
    $entry = [regex]::Match((Read-RepoFile $file), "(?s)<h3 id=""$([regex]::Escape($tag))"">.*?(?=<h3\b|</section>)")
    if (-not $entry.Success) { throw "$file has no $tag entry" }
    $bullets = @([regex]::Matches($entry.Value, '(?s)<li\b[^>]*>(.*?)(?=<li\b|<ul\b|</li>)') | ForEach-Object {
        [System.Net.WebUtility]::HtmlDecode(($_.Groups[1].Value -replace '<[^>]+>', '' -replace '\s+', ' ').Trim())
    })
    if ($bullets.Count -eq 0 -or $bullets -contains '') { throw "The $tag entry in $file has no change notes, or an empty bullet. Write them and commit first" }
    return ($bullets | ForEach-Object { "- $_" }) -join "`n"
}

# The releases in the run folder, in the order to publish them: the game goes last, right before the website that links to it
function Get-RunFolderReleases {
    if ($runFolder -notmatch '^([A-Za-z]:\\|\\\\)' -or -not (Test-Path -LiteralPath $runFolder -PathType Container)) {
        throw "Pass the full path of a run folder made by release.ps1 with -runFolder, got: '$runFolder'"
    }
    $versionConsts = [ordered]@{ master = 'MasterServerVersion'; editors = 'EditorVersion'; game = 'EngineVersion' }
    $releases = @()
    foreach ($name in $versionConsts.Keys) {
        $folder = Join-Path $runFolder $name
        if (-not (Test-Path -LiteralPath $folder -PathType Container)) { continue }
        $release = Get-ReleaseInfo $name (Get-VersionsConst $versionConsts[$name])
        $release.folder = $folder
        $release.notes = Get-ReleaseNotes $release.tag
        $release.foundFiles = @()
        foreach ($fileName in $release.files) {
            $file = Get-Item -LiteralPath (Join-Path $folder $fileName) -ErrorAction SilentlyContinue
            if ($file) {
                if ($file.Length -eq 0) { throw "$($file.FullName) is empty, so this is a dry run's folder" }
                $release.foundFiles += $file
            }
            elseif ($fileName -cne $release.signedMacFile) {
                throw "$fileName isn't in $folder. Is the run folder for a different version than the one in Versions.cs?"
            }
            elseif ($publish) { throw "$fileName isn't in $folder. Sign the Mac build, then rerun without -publish to add it to the draft" }
            else { Write-Warning "$fileName isn't in $folder yet. Sign the Mac build, then rerun this to add it to the draft" }
        }
        $releases += $release
    }
    if ($releases.Count -eq 0) { throw "$runFolder has no master, editors or game folder" }
    return $releases
}

function Assert-RepoReady {
    $branch = Invoke-Checked "Couldn't read the current branch" { git -C $repoRoot rev-parse --abbrev-ref HEAD }
    if ($branch -cne 'master') { throw "Switch to master first, since releases are tagged on it. The current branch is $branch" }
    $uncommitted = Invoke-Checked "Couldn't read git's status" { git -C $repoRoot status --porcelain -- $releaseRepoFiles }
    if ($uncommitted) { throw "Commit the release's changes to these first:`n$($uncommitted -join "`n")" }
    Invoke-Checked "Couldn't fetch master" { git -C $repoRoot fetch --quiet origin master } | Out-Null
    git -C $repoRoot merge-base --is-ancestor origin/master HEAD
    if ($LASTEXITCODE -ne 0) { throw "GitHub's master has commits this one doesn't. Pull them first" }
}

# Whether the tag is already on GitHub. An existing tag has to be the same there and here, and part of master
function Test-TagPushed([string]$tag) {
    $localHash = git -C $repoRoot rev-parse --quiet --verify "refs/tags/$tag"
    $remoteLine = Invoke-Checked "Couldn't read GitHub's tags" { git -C $repoRoot ls-remote --tags origin "refs/tags/$tag" }
    $remoteHash = If ($remoteLine) {($remoteLine -split '\s+')[0]} Else {''}
    if ($remoteHash -and $remoteHash -cne $localHash) { throw "GitHub already has a $tag tag that isn't the same here. Run git fetch --tags, and check which is right" }
    if ($localHash) {
        git -C $repoRoot merge-base --is-ancestor "refs/tags/$tag" HEAD
        if ($LASTEXITCODE -ne 0) { throw "The $tag tag isn't on a commit in master" }
    }
    return [bool]$remoteHash
}

function Push-MissingTags([object[]]$releases) {
    $missing = @($releases | Where-Object { -not $_.isTagPushed } | ForEach-Object { $_.tag })
    if ($missing.Count -eq 0) { return }
    foreach ($tag in $missing) {
        if (-not (git -C $repoRoot rev-parse --quiet --verify "refs/tags/$tag")) {
            Invoke-Checked "Couldn't make the $tag tag" { git -C $repoRoot tag $tag } | Out-Null
        }
    }
    Invoke-Checked "Couldn't push the tags" { git -C $repoRoot push origin ($missing | ForEach-Object { "refs/tags/$_" }) } | Out-Host
}

# Fills in each release's state on GitHub ('none', 'draft' or 'published') and which of its files aren't uploaded yet
function Read-GitHubReleases([object[]]$releases) {
    $json = Invoke-Checked "Couldn't list GitHub's releases" { & $gh release list --repo $repo --limit 1000 --json tagName,isDraft }
    $existing = ($json -join "`n") | ConvertFrom-Json
    foreach ($release in $releases) {
        $release.missingFiles = $release.foundFiles
        $match = @($existing | Where-Object { $_.tagName -ceq $release.tag })
        if ($match.Count -gt 1) { throw "GitHub has $($match.Count) releases or drafts for $($release.tag). Delete the extra ones there first" }
        $release.state = If ($match.Count -eq 0) {'none'} ElseIf ($match[0].isDraft) {'draft'} Else {'published'}
        if ($release.state -cne 'draft') { continue }

        $json = Invoke-Checked "Couldn't read the $($release.tag) draft" { & $gh release view $release.tag --repo $repo --json assets }
        $assets = @((($json -join "`n") | ConvertFrom-Json).assets)
        $release.missingFiles = @()
        foreach ($file in $release.foundFiles) {
            $asset = $assets | Where-Object { $_.name -ceq $file.Name }
            if (-not $asset) { $release.missingFiles += $file }
            elseif ($asset.size -ne $file.Length) {
                throw "The $($release.tag) draft has a different $($file.Name) than the run folder. Delete it from the draft on GitHub, then rerun"
            }
        }
    }
}

function New-Drafts([object[]]$releases) {
    foreach ($release in $releases) {
        if ($release.state -ceq 'published') {
            Write-Host "$($release.tag) is already published, leaving it as is"
            continue
        }
        $paths = @($release.missingFiles | ForEach-Object { $_.FullName })
        if ($release.state -ceq 'none') {
            Write-Host "=== Making the $($release.tag) draft with $($paths.Count) files ==="
            # A file, since Windows PowerShell mangles quotes in arguments
            $notesPath = Join-Path $release.folder 'release_notes.md'
            [System.IO.File]::WriteAllText($notesPath, $release.notes)
            Invoke-Checked "Couldn't make the $($release.tag) draft" {
                & $gh release create $release.tag @paths --repo $repo --draft --verify-tag --title $release.title --notes-file $notesPath
            } | Out-Host
        }
        elseif ($paths.Count -gt 0) {
            Write-Host "=== Adding $($paths.Count) files to the $($release.tag) draft ==="
            Invoke-Checked "Couldn't upload to the $($release.tag) draft" { & $gh release upload $release.tag @paths --repo $repo } | Out-Host
        }
        else { Write-Host "The $($release.tag) draft already has every file" }
    }
}

function Publish-Drafts([object[]]$releases) {
    foreach ($release in $releases) {
        if ($release.state -ceq 'published') { continue }
        Write-Host "=== Publishing $($release.tag) ==="
        $latest = If ($release.latest) {'--latest'} Else {'--latest=false'}
        Invoke-Checked "Couldn't publish $($release.tag). Rerunning continues from it" {
            & $gh release edit $release.tag --repo $repo --verify-tag --draft=false $latest
        } | Out-Host
    }
}

# Everything is checked before anything changes
$gh = Get-GitHubCli
& $gh auth status --hostname github.com | Out-Null
if ($LASTEXITCODE -ne 0) { throw "The GitHub CLI isn't logged in. See GitHub CLI setup in release_process/readme.md" }
$repo = Get-GitHubRepo
$canPush = Invoke-Checked "Couldn't open $repo with the GitHub CLI's account" { & $gh api "repos/$repo" --jq .permissions.push }
if ($canPush -cne 'true') { throw "The GitHub CLI's account can't write to $repo. Switch with gh auth switch or gh auth login" }
Assert-RepoReady
$releases = @(Get-RunFolderReleases)
foreach ($release in $releases) { $release.isTagPushed = Test-TagPushed $release.tag }
Read-GitHubReleases $releases

if (-not $publish) {
    Push-MissingTags $releases
    New-Drafts $releases
    Write-Host ""
    Write-Host "Drafts ready, not public yet: https://github.com/$repo/releases" -ForegroundColor Green
    Write-Host "Look them over, then rerun with -publish to make them public and push master"
    return
}

foreach ($release in $releases) {
    if ($release.state -ceq 'none' -or ($release.state -ceq 'draft' -and $release.missingFiles.Count -gt 0)) {
        throw "The $($release.tag) draft doesn't exist or is missing files. Rerun without -publish first"
    }
}
Publish-Drafts $releases
Write-Host "=== Pushing master, which updates the website ==="
Invoke-Checked "The releases are public, but pushing master failed, so the website isn't updated. Rerun this, or run git push" { git -C $repoRoot push origin master } | Out-Host
Write-Host ""
Write-Host "Published: https://github.com/$repo/releases" -ForegroundColor Green
Write-Host "Once the website has updated, try its download links"
