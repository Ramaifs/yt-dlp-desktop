[CmdletBinding()]
param([switch]$CheckOnly)

$ErrorActionPreference = 'Stop'
$projectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..')).TrimEnd('\')
$repository = 'Ramaifs/yt-dlp-desktop'
$repositoryUrl = 'https://github.com/Ramaifs/yt-dlp-desktop.git'
$version = '2.106.0'
$checksum = 'd406f442ca0baa3d3e9c695e9cded1aa48e67dad3294b8947e5ab84f980b4844'
$zipPath = Join-Path $projectRoot "builds\tooling\gh_${version}_windows_amd64.zip"
$cliRoot = Join-Path $projectRoot "builds\tooling\gh-$version"
$ghPath = Join-Path $cliRoot 'bin\gh.exe'
$git = (Get-Command git.exe -ErrorAction Stop).Source

function Invoke-Git {
    & $git @args
    if ($LASTEXITCODE -ne 0) { throw "Git failed with exit code $LASTEXITCODE." }
}

function Invoke-Gh {
    & $ghPath @args
    if ($LASTEXITCODE -ne 0) { throw "GitHub CLI failed with exit code $LASTEXITCODE." }
}

function Get-PreparedRelease([bool]$RequireFiles) {
    [xml]$project = Get-Content -LiteralPath (Join-Path $projectRoot 'src\YtDlpDesktop.csproj') -Raw
    $appVersion = [string]$project.Project.PropertyGroup.Version
    if ($appVersion -notmatch '^\d+\.\d+\.\d+$') { throw 'Invalid application version.' }
    $notes = Join-Path $projectRoot "docs\releases\v$appVersion.md"
    $body = Get-Content -LiteralPath $notes -Raw -Encoding UTF8
    if ([regex]::Matches($body, '(?m)^## \*\*[^\r\n]+:\*\*\s*$').Count -ne 4) { throw 'Release notes must contain the four approved sections.' }
    $validationPath = Join-Path $projectRoot "builds\verification-$appVersion\release-validation.json"
    $validation = Get-Content -LiteralPath $validationPath -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($validation.version -ne $appVersion) { throw 'Release validation version does not match the project.' }
    $assets = @(foreach ($name in @('yt-dlp-desktop-Setup-x64.exe','yt-dlp-desktop-win-x64.zip','yt-dlp-desktop-source.zip')) {
        $path = Join-Path $projectRoot ('builds\' + $name)
        $exists = Test-Path -LiteralPath $path
        if ($RequireFiles -and -not $exists) { throw "Build artifact is missing: $path" }
        $hash = if ($exists) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() } else { '' }
        if ($RequireFiles) {
            $record = $validation.artifacts.PSObject.Properties[$name]
            if ($null -eq $record -or $record.Value.sha256 -ne $hash) { throw "Unverified or modified release artifact: $name" }
        }
        [pscustomobject]@{ Name=$name; Path=$path; Exists=$exists; Sha256=$hash; Bytes=$(if ($exists) { (Get-Item -LiteralPath $path).Length } else { 0 }) }
    })
    [pscustomobject]@{ Tag="v$appVersion"; Version=$appVersion; Notes=$notes; Body=$body; Assets=$assets; Checksums=(Join-Path $projectRoot 'builds\SHA256SUMS.txt') }
}

function Get-RemoteRelease([string]$Tag) {
    $query = '.[] | select(.tag_name == "' + $Tag + '") | .id'
    $ids = @(Invoke-Gh api --paginate "repos/$repository/releases?per_page=100" --jq $query)
    if ($ids.Count -gt 1) { throw 'Multiple releases refer to this tag.' }
    if ($ids.Count -eq 0) { return $null }
    (Invoke-Gh api "repos/$repository/releases/$($ids[0])" | Out-String) | ConvertFrom-Json
}

function Publish-PreparedRelease($Plan, [string]$SourceSha) {
    [IO.File]::WriteAllLines($Plan.Checksums, [string[]]@($Plan.Assets | ForEach-Object { $_.Sha256 + '  ' + $_.Name }), [Text.Encoding]::ASCII)
    $checksumAsset = [pscustomobject]@{ Name='SHA256SUMS.txt'; Path=$Plan.Checksums; Sha256=(Get-FileHash -LiteralPath $Plan.Checksums -Algorithm SHA256).Hash.ToLowerInvariant(); Bytes=(Get-Item -LiteralPath $Plan.Checksums).Length }
    $assets = @($Plan.Assets) + @($checksumAsset)
    $release = Get-RemoteRelease $Plan.Tag
    if ($null -eq $release) {
        Invoke-Gh release create $Plan.Tag --repo $repository --draft --target $SourceSha --title "yt-dlp Desktop $($Plan.Version)" --notes-file $Plan.Notes
        $release = Get-RemoteRelease $Plan.Tag
        if ($null -eq $release) { throw 'Draft release could not be verified.' }
    }
    if ($release.draft) {
        if ($release.target_commitish -ne $SourceSha) { throw 'Existing draft targets a different commit.' }
    } else {
        $tagSha = (Invoke-Gh api "repos/$repository/commits/$($Plan.Tag)" --jq '.sha').Trim()
        if ($tagSha -ne $SourceSha) { throw 'Existing published tag refers to a different commit.' }
    }
    if (([string]$release.body).Trim().Replace("`r`n","`n") -ne $Plan.Body.Trim().Replace("`r`n","`n")) { throw 'Existing release notes differ. Review them before publishing.' }
    foreach ($asset in $assets) {
        $existing = @($release.assets | Where-Object { $_.name -ceq $asset.Name })
        if ($existing.Count -gt 0) {
            if ($existing.Count -ne 1 -or $existing[0].size -ne $asset.Bytes -or $existing[0].digest -ne ('sha256:' + $asset.Sha256)) { throw "Existing release asset differs: $($asset.Name). It was not overwritten." }
        } else { Invoke-Gh release upload $Plan.Tag $asset.Path --repo $repository }
    }
    $release = Get-RemoteRelease $Plan.Tag
    foreach ($asset in $assets) {
        $remote = @($release.assets | Where-Object { $_.name -ceq $asset.Name })
        if ($remote.Count -ne 1 -or $remote[0].state -ne 'uploaded' -or $remote[0].size -ne $asset.Bytes -or $remote[0].digest -ne ('sha256:' + $asset.Sha256)) { throw "Release asset verification failed: $($asset.Name). A new draft was not published." }
    }
    if ($release.draft) { Invoke-Gh release edit $Plan.Tag --repo $repository --draft=false --latest }
    $release = Get-RemoteRelease $Plan.Tag
    if ($release.draft -or $release.prerelease) { throw 'Release is not a stable published release.' }
    $tagSha = (Invoke-Gh api "repos/$repository/commits/$($Plan.Tag)" --jq '.sha').Trim()
    $latest = ((Invoke-Gh api "repos/$repository/releases/latest" | Out-String) | ConvertFrom-Json)
    if ($tagSha -ne $SourceSha -or $latest.tag_name -cne $Plan.Tag) { throw 'Release tag or Latest verification failed.' }
    Write-Host "Published release $($release.html_url)"
}

if (-not (Test-Path -LiteralPath (Join-Path $projectRoot 'src\YtDlpDesktop.csproj'))) {
    throw 'yt-dlp Desktop source project was not found.'
}
if ($CheckOnly) {
    $plan = Get-PreparedRelease $false
    [pscustomobject]@{ Repository = $repository; Root = $projectRoot; Git = $git; GhInstalled = (Test-Path -LiteralPath $ghPath); GhVersion = $version; DownloadSha256 = $checksum; Release=$plan.Tag; Assets=@($plan.Assets.Name) + @('SHA256SUMS.txt'); MissingAssets=@($plan.Assets | Where-Object { -not $_.Exists } | Select-Object -ExpandProperty Name) }
    return
}

Push-Location $projectRoot
try {
    $plan = Get-PreparedRelease $true
    New-Item -ItemType Directory -Path (Split-Path $zipPath -Parent) -Force | Out-Null
    if ((Test-Path -LiteralPath $zipPath) -and (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash.ToLowerInvariant() -ne $checksum) {
        $archive = [IO.Path]::GetFullPath((Join-Path $projectRoot ('Deletion\gh-download-' + (Get-Date -Format 'yyyyMMdd-HHmmssfff'))))
        if (-not $archive.StartsWith($projectRoot + '\Deletion\', [StringComparison]::OrdinalIgnoreCase) -or -not $zipPath.StartsWith($projectRoot + '\builds\tooling\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Unexpected archive path.' }
        New-Item -ItemType Directory -Path $archive | Out-Null
        Move-Item -LiteralPath $zipPath -Destination $archive
    }
    if (-not (Test-Path -LiteralPath $zipPath)) {
        $url = "https://github.com/cli/cli/releases/download/v$version/gh_${version}_windows_amd64.zip"
        if (Get-Command curl.exe -ErrorAction SilentlyContinue) {
            & curl.exe --fail --location --silent --show-error --max-time 180 --output $zipPath $url
            if ($LASTEXITCODE -ne 0) { throw 'GitHub CLI download failed. Check connectivity in this PowerShell session.' }
        } else {
            [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
            Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $zipPath -TimeoutSec 180
        }
    }
    if ((Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash.ToLowerInvariant() -ne $checksum) { throw 'GitHub CLI SHA-256 mismatch.' }
    Expand-Archive -LiteralPath $zipPath -DestinationPath $cliRoot -Force
    if (-not (Test-Path -LiteralPath $ghPath)) { throw 'Verified archive did not contain bin/gh.exe.' }
    Invoke-Gh --version

    # Keep CLI configuration inside the ignored tooling directory.
    # GitHub CLI uses the Windows credential store when available.
    $env:GH_CONFIG_DIR = Join-Path $projectRoot 'builds\tooling\gh-config'
    & $ghPath auth status --hostname github.com
    if ($LASTEXITCODE -ne 0) { Invoke-Gh auth login --hostname github.com --git-protocol https --web }
    $login = (Invoke-Gh api user --jq '.login').Trim()
    if ($login -ne 'Ramaifs') { throw "Authenticated as $login. Switch GitHub CLI to Ramaifs before publishing." }

    if (-not (Test-Path -LiteralPath '.git')) { Invoke-Git init -b main }
    $actualRoot = (Invoke-Git rev-parse --show-toplevel).Trim().Replace('/', '\').TrimEnd('\')
    if (-not $actualRoot.Equals($projectRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Git repository root does not match the project.' }
    $remotes = @(Invoke-Git remote)
    if ($remotes -contains 'origin') {
        $origin = (Invoke-Git remote get-url origin).Trim()
        if ($origin -notin @($repositoryUrl, 'https://github.com/Ramaifs/yt-dlp-desktop', 'git@github.com:Ramaifs/yt-dlp-desktop.git')) { throw "Unexpected origin: $origin" }
    } else { Invoke-Git remote add origin $repositoryUrl }

    # Preserve the GitHub initial commit and keep all working files intact.
    Invoke-Git fetch origin main
    & $git rev-parse --verify --quiet HEAD | Out-Null
    if ($LASTEXITCODE -ne 0) { Invoke-Git reset --mixed origin/main }
    else {
        & $git merge-base --is-ancestor origin/main HEAD
        if ($LASTEXITCODE -ne 0) { throw 'Remote main has changes not included locally. Resolve them before publishing; no force push was attempted.' }
    }
    $author = & $git config user.name
    if (-not $author) { Invoke-Git config --local user.name 'Ramaifs' }
    $email = & $git config user.email
    if (-not $email) { Invoke-Git config --local user.email '105732705+Ramaifs@users.noreply.github.com' }
    Invoke-Git add -- .gitignore .graphifyignore .github README.md compilators components.lock.json docs graphify-out installer licenses src tests
    $staged = @(Invoke-Git diff --cached --name-only)
    $allowed = '^(\.github/|compilators/|docs/|graphify-out/|installer/|licenses/|src/|tests/|\.gitignore$|\.graphifyignore$|README\.md$|components\.lock\.json$)'
    $localOnly = '^(Deletion|deletion|builds)/|(^|/)(bin|obj|__pycache__)/|(^|/)settings\.json$|^graphify-out/(cache/|\.graphify_|manifest\.json$)'
    if ($staged | Where-Object { $_ -notmatch $allowed -or $_ -match $localOnly }) { throw 'Staged files include unrelated or local-only data. Review the index before publishing.' }
    if ($staged.Count -gt 0) { Invoke-Git commit -m "Release yt-dlp Desktop $($plan.Version)" }
    Invoke-Git push -u origin HEAD:main
    $localSha = (Invoke-Git rev-parse HEAD).Trim()
    $remoteSha = (Invoke-Gh api "repos/$repository/git/ref/heads/main" --jq '.object.sha').Trim()
    if ($localSha -ne $remoteSha) { throw 'Remote branch verification failed.' }
    Write-Host "Published source commit $remoteSha to https://github.com/$repository"
    Publish-PreparedRelease $plan $localSha
} finally {
    Pop-Location
}
