# Builds Flow.exe with the C# compiler that ships with Windows. No downloads needed.
param([string]$Out, [string]$Extra, [string]$Main)
$ErrorActionPreference = 'Stop'
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$meta = "$env:WINDIR\System32\WinMetadata"
$gac = "$env:WINDIR\Microsoft.NET\assembly\GAC_MSIL"
function Find-Facade($name) { (Get-ChildItem "$gac\$name" -Recurse -Filter "$name.dll" | Select-Object -First 1).FullName }

$refs = @(
    "$fw\WPF\PresentationFramework.dll", "$fw\WPF\PresentationCore.dll", "$fw\WPF\WindowsBase.dll",
    "$fw\System.Xaml.dll", "$fw\System.Windows.Forms.dll", "$fw\System.Drawing.dll",
    "$fw\System.Core.dll", "$fw\System.Data.dll", "$fw\System.Xml.dll", "$fw\System.Management.dll", "$fw\Microsoft.CSharp.dll",
    (Find-Facade 'System.Runtime'), (Find-Facade 'System.Runtime.InteropServices.WindowsRuntime'),
    "$meta\Windows.Foundation.winmd", "$meta\Windows.Media.winmd", "$meta\Windows.Storage.winmd", "$meta\Windows.Devices.winmd"
)
$src = Join-Path $PSScriptRoot 'src'
$exe = if ($Out) { $Out } else { Join-Path $PSScriptRoot 'Flow.exe' }
$more = @()
if ($Extra) { $more = @($Extra, "/main:$Main") }
& "$fw\csc.exe" /nologo /target:winexe /out:"$exe" /win32manifest:"$src\app.manifest" /win32icon:"$src\flow.ico" "/resource:$src\Widgets.xaml,Widgets.xaml" "/resource:$src\Studio.xaml,Studio.xaml" `
    ($refs | ForEach-Object { "/reference:$_" }) "$src\Desk.cs" "$src\Player.cs" "$src\Cards.cs" "$src\Saver.cs" "$src\Studio.cs" "$src\Splash.cs" "$src\System.cs" "$src\Await.cs" $more
if ($LASTEXITCODE -ne 0) { throw "Build failed" }
Write-Host "Built $exe"
if ($Out) { return }
Copy-Item $exe (Join-Path $PSScriptRoot 'Flow.scr') -Force
Write-Host 'Screensaver: Flow.scr'
