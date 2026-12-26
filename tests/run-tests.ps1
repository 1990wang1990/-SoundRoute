param(
    [switch]$SkipProductBuild
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path -LiteralPath $csc)) {
    throw "csc.exe from .NET Framework 4.x was not found."
}

$buildInfo = Join-Path $root "obj\BuildInfo.g.cs"
if (-not $SkipProductBuild -or -not (Test-Path -LiteralPath $buildInfo)) {
    & (Join-Path $root "build.ps1") -OutputDir (Join-Path $root "bin\test-product")
    if ($LASTEXITCODE -ne 0) { throw "Product build failed before unit tests." }
}

$outDir = Join-Path $root "tests\bin"
if (-not (Test-Path -LiteralPath $outDir)) { New-Item -ItemType Directory -Path $outDir | Out-Null }
$testExe = Join-Path $outDir "SoundRoute.Tests.exe"
$testWork = Join-Path $outDir "test-work"
if (Test-Path -LiteralPath $testWork) { Remove-Item -LiteralPath $testWork -Recurse -Force }

Push-Location $root
try {
    & $csc /nologo /target:exe /platform:anycpu /optimize+ /codepage:65001 /utf8output `
        "/out:$testExe" "/main:SoundRoute.Tests.TestProgram" `
        /reference:System.dll /reference:System.Core.dll /reference:System.Runtime.Serialization.dll `
        "obj\BuildInfo.g.cs" "src\Diagnostics.cs" "src\Updates.cs" "src\UpdateInstaller.cs" "tests\SoundRoute.Tests.cs"
    if ($LASTEXITCODE -ne 0) { throw "Unit test compilation failed with exit code $LASTEXITCODE" }
    & $testExe
    if ($LASTEXITCODE -ne 0) { throw "Unit tests failed with exit code $LASTEXITCODE" }
}
finally {
    Pop-Location
    try { if (Test-Path -LiteralPath $testWork) { Remove-Item -LiteralPath $testWork -Recurse -Force } } catch { }
}

Write-Host "Unit tests and product build succeeded."
