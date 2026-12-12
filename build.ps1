# Builds the screensaver and the calibration tool with the C# compiler that ships
# with Windows (.NET Framework 4.x).
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (-not (Test-Path $csc)) { throw 'csc.exe (.NET Framework 4.x) was not found.' }

$src = Join-Path $PSScriptRoot 'src'
$out = Join-Path $PSScriptRoot 'bin'
New-Item -ItemType Directory -Force $out | Out-Null

& $csc /nologo /target:winexe /optimize+ /codepage:65001 `
    /out:"$out\MacaroniMacarena.scr" `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll `
    "$src\MacaroniMacarena.cs" "$src\AudioAnalysis.cs"
if ($LASTEXITCODE -ne 0) { throw "Compiling the screensaver failed ($LASTEXITCODE)" }

& $csc /nologo /target:exe /optimize+ /codepage:65001 `
    /out:"$out\MacaroniCalibrate.exe" `
    "$src\CalibrateTool.cs" "$src\AudioAnalysis.cs"
if ($LASTEXITCODE -ne 0) { throw "Compiling the calibration tool failed ($LASTEXITCODE)" }

Write-Host "Done: $out\MacaroniMacarena.scr, $out\MacaroniCalibrate.exe"
