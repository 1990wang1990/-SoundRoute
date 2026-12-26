param(
    [Parameter(Mandatory = $true)][string]$FilePath,
    [Parameter(Mandatory = $true)][string]$PfxPath,
    [Parameter(Mandatory = $true)][AllowEmptyString()][string]$PfxPassword,
    [string]$TimestampUrl = "http://timestamp.digicert.com",
    [switch]$AllowNoTimestamp
)

$ErrorActionPreference = "Stop"

function Get-DerSha256 {
    param([Parameter(Mandatory = $true)][System.Security.Cryptography.X509Certificates.X509Certificate2]$Certificate)
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try {
        $hash = $sha.ComputeHash($Certificate.RawData)
        return ([System.BitConverter]::ToString($hash)).Replace("-", "").ToLowerInvariant()
    }
    finally { $sha.Dispose() }
}

function Find-SignTool {
    $command = Get-Command signtool.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($command) { return $command.Source }
    $kits = Join-Path ${env:ProgramFiles(x86)} "Windows Kits\10\bin"
    if (Test-Path -LiteralPath $kits) {
        $found = Get-ChildItem -LiteralPath $kits -Filter signtool.exe -Recurse -ErrorAction SilentlyContinue |
            Where-Object { $_.FullName -match '\\x64\\' } |
            Sort-Object FullName -Descending |
            Select-Object -First 1
        if ($found) { return $found.FullName }
    }
    return $null
}

if (-not (Test-Path -LiteralPath $FilePath -PathType Leaf)) { throw "File to sign was not found: $FilePath" }
if (-not (Test-Path -LiteralPath $PfxPath -PathType Leaf)) { throw "PFX file was not found: $PfxPath" }
if ([string]::IsNullOrWhiteSpace($TimestampUrl) -and -not $AllowNoTimestamp) {
    throw "A trusted RFC 3161 timestamp URL is required unless -AllowNoTimestamp is explicitly supplied for a private test."
}

$fullFile = (Resolve-Path -LiteralPath $FilePath).Path
$fullPfx = (Resolve-Path -LiteralPath $PfxPath).Path
$certificate = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2 -ArgumentList $fullPfx, $PfxPassword
if (-not $certificate.HasPrivateKey) { throw "The PFX does not contain a private key." }
$expectedFingerprint = Get-DerSha256 -Certificate $certificate
$signTool = Find-SignTool
$signer = ""

if ($signTool) {
    $arguments = @("sign", "/fd", "SHA256", "/f", $fullPfx, "/p", $PfxPassword, "/d", "SoundRoute")
    if (-not [string]::IsNullOrWhiteSpace($TimestampUrl)) {
        $arguments += @("/tr", $TimestampUrl, "/td", "SHA256")
    }
    $arguments += $fullFile
    & $signTool @arguments
    if ($LASTEXITCODE -ne 0) { throw "signtool.exe failed with exit code $LASTEXITCODE" }
    $signer = "signtool"
}
else {
    # The cmdlet uses the same Windows Authenticode provider. Prefer signtool.exe
    # on release runners; this path also supports isolated developer workstations.
    $flags = [System.Security.Cryptography.X509Certificates.X509KeyStorageFlags]::EphemeralKeySet -bor [System.Security.Cryptography.X509Certificates.X509KeyStorageFlags]::Exportable
    $signingCertificate = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2 -ArgumentList $fullPfx, $PfxPassword, $flags
    try {
        if (-not $signingCertificate.HasPrivateKey) { throw "The imported certificate has no usable private key." }
        $parameters = @{
            FilePath = $fullFile
            Certificate = $signingCertificate
            HashAlgorithm = "SHA256"
        }
        if (-not [string]::IsNullOrWhiteSpace($TimestampUrl)) { $parameters.TimestampServer = $TimestampUrl }
        $result = Set-AuthenticodeSignature @parameters
        if ($result.Status -ne "Valid") {
            throw "Set-AuthenticodeSignature failed: $($result.Status) $($result.StatusMessage)"
        }
    }
    finally { $signingCertificate.Dispose() }
    $signer = "Set-AuthenticodeSignature"
}

$authenticode = Get-AuthenticodeSignature -FilePath $fullFile
if ($authenticode.Status -ne "Valid" -or $null -eq $authenticode.SignerCertificate) {
    throw "Signed file did not verify: $($authenticode.Status) $($authenticode.StatusMessage)"
}
$actualFingerprint = Get-DerSha256 -Certificate $authenticode.SignerCertificate
if ($actualFingerprint -ne $expectedFingerprint) {
    throw "Signed file certificate fingerprint does not match the supplied PFX."
}
if (-not [string]::IsNullOrWhiteSpace($TimestampUrl) -and $null -eq $authenticode.TimeStamperCertificate) {
    throw "The file was signed but no Authenticode timestamp could be confirmed."
}

[pscustomobject]@{
    FilePath = $fullFile
    SignerSha256 = $actualFingerprint
    Signer = $signer
    Timestamped = ($null -ne $authenticode.TimeStamperCertificate)
}
