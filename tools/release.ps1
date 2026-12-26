param(
    [Parameter(Mandatory = $true)][string]$Tag,
    [Parameter(Mandatory = $true)][string]$Repository,
    [Parameter(Mandatory = $true)][string]$PfxPath,
    [Parameter(Mandatory = $true)][AllowEmptyString()][string]$PfxPassword,
    [string]$TimestampUrl = "http://timestamp.digicert.com",
    [string]$OutputDir = "",
    [switch]$AllowNoTimestamp,
    [switch]$SkipTests
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$utf8 = New-Object System.Text.UTF8Encoding($false)

function Write-Utf8([string]$Path, [string]$Text) {
    [System.IO.File]::WriteAllText($Path, $Text, $utf8)
}

function Get-FileSha256([string]$Path) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try {
        $stream = [System.IO.File]::OpenRead($Path)
        try { return ([System.BitConverter]::ToString($sha.ComputeHash($stream))).Replace("-", "").ToLowerInvariant() }
        finally { $stream.Dispose() }
    }
    finally { $sha.Dispose() }
}

if ($Tag -notmatch '^v(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})$') {
    throw "Tag must be a canonical semantic version prefixed with v, for example v1.4.0."
}
$version = $Tag.Substring(1)
$declared = ([System.IO.File]::ReadAllText((Join-Path $root "VERSION"))).Trim()
if ($declared -ne $version) { throw "Tag $Tag does not match VERSION ($declared)." }
if ($Repository -notmatch '^[A-Za-z0-9](?:[A-Za-z0-9_.-]*[A-Za-z0-9])?/[A-Za-z0-9_.-]+$') {
    throw "Repository must use the GitHub owner/repository form."
}
if (-not (Test-Path -LiteralPath $PfxPath -PathType Leaf)) { throw "Signing PFX was not found: $PfxPath" }
if ([string]::IsNullOrWhiteSpace($TimestampUrl) -and -not $AllowNoTimestamp) {
    throw "A trusted RFC 3161 timestamp URL is required for a release."
}

$pfx = (Resolve-Path -LiteralPath $PfxPath).Path
$certificate = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2 -ArgumentList $pfx, $PfxPassword
if (-not $certificate.HasPrivateKey) { throw "The signing certificate has no private key." }
$sha = [System.Security.Cryptography.SHA256]::Create()
try { $fingerprint = ([System.BitConverter]::ToString($sha.ComputeHash($certificate.RawData))).Replace("-", "").ToLowerInvariant() }
finally { $sha.Dispose() }

if ([string]::IsNullOrWhiteSpace($OutputDir)) { $OutputDir = Join-Path $root "bin\release" }
elseif (-not [System.IO.Path]::IsPathRooted($OutputDir)) { $OutputDir = Join-Path $root $OutputDir }
$OutputDir = [System.IO.Path]::GetFullPath($OutputDir)
if (Test-Path -LiteralPath $OutputDir) {
    Get-ChildItem -LiteralPath $OutputDir -Force | Remove-Item -Recurse -Force
}
else { New-Item -ItemType Directory -Path $OutputDir | Out-Null }

$feed = "https://github.com/$Repository/releases/latest/download/update.json"
$releasesPage = "https://github.com/$Repository/releases"

Push-Location $root
try {
    if (-not $SkipTests) {
        & (Join-Path $root "tests\run-tests.ps1")
        if (-not $?) { throw "Test run failed." }
    }
    & (Join-Path $root "build.ps1") -Version $version -FeedUrl $feed -SignerSha256 $fingerprint -ReleasesPageUrl $releasesPage -OutputDir $OutputDir
    if (-not (Test-Path -LiteralPath (Join-Path $OutputDir "SoundRoute.exe"))) { throw "The configured product build did not produce SoundRoute.exe." }
}
finally { Pop-Location }

$exe = Join-Path $OutputDir "SoundRoute.exe"
$signArguments = @{
    FilePath = $exe
    PfxPath = $pfx
    PfxPassword = $PfxPassword
    TimestampUrl = $TimestampUrl
}
if ($AllowNoTimestamp) { $signArguments.AllowNoTimestamp = $true }
$signature = & (Join-Path $root "tools\sign-windows.ps1") @signArguments
if ($signature.SignerSha256 -ne $fingerprint) { throw "Signer fingerprint changed during signing." }

$changelog = [System.IO.File]::ReadAllText((Join-Path $root "CHANGELOG.md"))
$escaped = [regex]::Escape($version)
$section = [regex]::Match($changelog, "(?ms)^## \[$escaped\][^\r\n]*\r?\n(.*?)(?=^## \[|\z)")
if (-not $section.Success) { throw "CHANGELOG.md has no section for $version." }
$notes = $section.Groups[1].Value.Trim()
if ($notes.Length -eq 0 -or $notes.Length -gt 12000) { throw "Release notes must contain 1..12000 characters." }

$digest = Get-FileSha256 $exe
$size = (Get-Item -LiteralPath $exe).Length
$now = [DateTime]::UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", [System.Globalization.CultureInfo]::InvariantCulture)
$downloadUrl = "https://github.com/$Repository/releases/download/$Tag/SoundRoute.exe"
$manifest = [ordered]@{
    schema = 1
    version = $version
    tag = $Tag
    assetName = "SoundRoute.exe"
    downloadUrl = $downloadUrl
    size = [long]$size
    sha256 = $digest
    publishedAt = $now
    notes = $notes
}
$manifestJson = ($manifest | ConvertTo-Json -Depth 4) + "`n"
$manifestPath = Join-Path $OutputDir "update.json"
Write-Utf8 -Path $manifestPath -Text $manifestJson
Write-Utf8 -Path (Join-Path $OutputDir "SHA256SUMS.txt") -Text ("$digest  SoundRoute.exe`n" + (Get-FileSha256 $manifestPath) + "  update.json`n")
Write-Utf8 -Path (Join-Path $OutputDir "release-notes.md") -Text ("# SoundRoute $Tag`n`n$notes`n")
$provenance = [ordered]@{
    schema = 1
    version = $version
    tag = $Tag
    repository = $Repository
    feedUrl = $feed
    releasesPageUrl = $releasesPage
    signerSha256 = $fingerprint
    sha256 = $digest
    size = [long]$size
    builtAtUtc = $now
    timestamped = [bool]$signature.Timestamped
    signer = $signature.Signer
}
Write-Utf8 -Path (Join-Path $OutputDir "release-info.json") -Text (($provenance | ConvertTo-Json -Depth 4) + "`n")

Write-Host ""
Write-Host "Release artifacts are ready in $OutputDir"
Write-Host "  version:  $version"
Write-Host "  signer:   $fingerprint ($($signature.Signer), timestamped=$($signature.Timestamped))"
Write-Host "  sha256:   $digest"
Write-Host "  size:     $size bytes"
Write-Host "  feed:     $feed"
