# Builds Halo.exe with the C# compiler that ships inside Windows.
param([string]$Out = "$PSScriptRoot\Halo.exe", [switch]$Snapshot)
$ErrorActionPreference = 'Stop'
$net = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"
if (-not (Test-Path "$net\csc.exe")) { $net = "$env:windir\Microsoft.NET\Framework\v4.0.30319" }
if (-not (Test-Path "$net\csc.exe")) { throw '.NET Framework 4.8 is missing. Install it from Windows Update.' }
$refs = 'WPF\PresentationFramework','WPF\PresentationCore','WPF\WindowsBase','WPF\UIAutomationClient','WPF\UIAutomationTypes',
        'System.Xaml','System.Core','System.IO.Compression','System.IO.Compression.FileSystem' | ForEach-Object { "/r:$net\$_.dll" }
$src = "$PSScriptRoot\src"
$extra = @(); if ($Snapshot) { $extra += '/define:SNAPSHOT' }
$log = & "$net\csc.exe" /nologo /target:winexe /optimize+ /platform:anycpu /utf8output /codepage:65001 `
    "/win32icon:$src\halo.ico" "/win32manifest:$src\app.manifest" /define:TRACE @extra "/out:$Out" @refs "$src\Settings.cs" "$src\Engine.cs" "$src\Ring.cs" "$src\Program.cs"
if ($LASTEXITCODE -ne 0) { throw ($log -join "`n") }
$log | Where-Object { $_ }
