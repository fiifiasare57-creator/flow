# Makes website\demo.mp4 and website\poster.png. Run it after changing how the app looks.
# The maker runs from an empty temporary folder, so none of your city, tasks or layout appears.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$work = Join-Path $env:TEMP ('flow-demo-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $work | Out-Null
$maker = Join-Path $work 'DemoMaker.exe'
& (Join-Path $root 'build.ps1') -Out $maker -Extra (Join-Path $PSScriptRoot 'Demo.cs') -Main 'TopBar.DemoMaker'
$run = Start-Process $maker -ArgumentList "`"$work`"", "`"$root\website\demo.mp4`"", "`"$root\website\poster.png`"" -PassThru
if (-not $run.WaitForExit(300000)) { $run.Kill(); throw 'The video took too long' }
if (Test-Path "$work\error.txt") { Get-Content "$work\error.txt" -TotalCount 25; throw 'The video could not be made' }
Get-Content "$work\result.txt"
Write-Host "Pictures kept in $work"
