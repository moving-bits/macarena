# Starts the screensaver in a specific mode.
# (Windows always starts .scr files with /S = full screen on double-click/Start-Process.)
#
#   .\run.ps1 test         calibration/test window
#   .\run.ps1 settings     settings dialog
#   .\run.ps1 fullscreen   real screensaver (moving the mouse or pressing a key exits)
param(
    [ValidateSet('test', 'settings', 'fullscreen')]
    [string]$Mode = 'test'
)
$param = @{ test = '/w'; settings = '/c'; fullscreen = '/s' }[$Mode]
$psi = New-Object System.Diagnostics.ProcessStartInfo (Join-Path $PSScriptRoot 'bin\MacaroniMacarena.scr'), $param
$psi.UseShellExecute = $false
[System.Diagnostics.Process]::Start($psi) | Out-Null

