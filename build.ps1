$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path -LiteralPath $csc)) {
    throw "csc.exe from .NET Framework 4.x was not found. Enable .NET Framework 4.x and try again."
}
$dist = Join-Path $root "dist"
if (-not (Test-Path -LiteralPath $dist)) { New-Item -ItemType Directory -Path $dist | Out-Null }
$out = Join-Path $dist "SoundRoute.exe"
$wpf = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\WPF"
$uiaProvider = Join-Path $wpf "UIAutomationProvider.dll"
$uiaTypes = Join-Path $wpf "UIAutomationTypes.dll"
$uiaClient = Join-Path $wpf "UIAutomationClient.dll"
$windowsBase = Join-Path $wpf "WindowsBase.dll"

Push-Location $root
try {
    & $csc /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 /utf8output `
        "/out:$out" `
        "/win32icon:assets\app.ico" `
        "/win32manifest:src\app.manifest" `
        "/resource:assets\app.ico,SoundRoute.app.ico" `
        /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll `
        "/reference:`"$uiaProvider`"" "/reference:`"$uiaTypes`"" "/reference:`"$uiaClient`"" "/reference:`"$windowsBase`"" `
        "src\Audio.cs" "src\AudioRuntime.cs" "src\Theme.cs" "src\Settings.cs" "src\Diagnostics.cs" "src\MainForm.cs" "src\MainForm.Paint.cs" "src\MainForm.Cache.cs" "src\MainForm.Debug.cs" "src\MainForm.Features.cs" "src\MainForm.HotkeyOsd.cs" "src\MainForm.Automation.cs" "src\MainForm.Keyboard.cs" "src\MainForm.Uia.cs" "src\SettingsCenterForm.cs" "src\HotkeyCaptureDialog.cs" "src\VolumeOsd.cs" "src\AutomationServer.cs" "src\Program.cs"
    if ($LASTEXITCODE -ne 0) { throw "Build failed with exit code $LASTEXITCODE" }
    Copy-Item -LiteralPath (Join-Path $root "src\app.config") -Destination ($out + ".config") -Force
    Write-Host "Built: $out"
}
finally {
    Pop-Location
}
