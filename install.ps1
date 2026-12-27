# Installs Halo for the current user. No administrator rights needed.
#   irm https://raw.githubusercontent.com/x28k/Halo/main/install.ps1 | iex
& {
$ErrorActionPreference = 'Stop'
$zipUrl = 'https://github.com/x28k/Halo/archive/refs/heads/main.zip'
$temp = $null
$dir = Join-Path $env:LOCALAPPDATA 'Programs\Halo'
$exe = Join-Path $dir 'Halo.exe'

Write-Host ''
Write-Host '  Halo' -ForegroundColor Cyan
try {
if ($PSScriptRoot -and (Test-Path -LiteralPath "$PSScriptRoot\src\Ring.cs")) { $source = $PSScriptRoot }
else {
    Write-Host '  Downloading...'
    $temp = Join-Path ([IO.Path]::GetTempPath()) ('Halo-setup-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory $temp | Out-Null
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
    $ProgressPreference = 'SilentlyContinue'
    Invoke-WebRequest $zipUrl -OutFile "$temp\halo.zip" -UseBasicParsing
    Expand-Archive -LiteralPath "$temp\halo.zip" -DestinationPath "$temp\files"
    $source = (Get-ChildItem -LiteralPath "$temp\files" -Directory | Select-Object -First 1).FullName
}
Get-Process Halo -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } | Stop-Process -Force
New-Item -ItemType Directory -Force $dir | Out-Null
Start-Sleep -Milliseconds 200
# A separate PowerShell, because script files are blocked by default on Windows.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "$source\build.ps1" -Out $exe
if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $exe)) { throw 'Halo could not be built on this PC.' }
Copy-Item -LiteralPath "$source\uninstall.ps1" -Destination $dir -Force
Write-Host '  Built and copied'

# .NET registry calls: PowerShell's own would read the * key as a wildcard.
$classes = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey('Software\Classes')
foreach ($type in '*', 'Directory') {
    $k = $classes.CreateSubKey("$type\shell\Halo")
    $k.SetValue('MUIVerb', 'Halo')
    $k.SetValue('Icon', "`"$exe`",0")
    $k.SetValue('MultiSelectModel', 'Player')
    $c = $k.CreateSubKey('command'); $c.SetValue('', "`"$exe`" `"%1`""); $c.Close(); $k.Close()
}
$classes.Close()

$u = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey('Software\Microsoft\Windows\CurrentVersion\Uninstall\Halo')
$u.SetValue('DisplayName', 'Halo'); $u.SetValue('DisplayVersion', '1.0.0'); $u.SetValue('DisplayIcon', $exe)
$u.SetValue('InstallLocation', $dir); $u.SetValue('NoModify', 1); $u.SetValue('NoRepair', 1)
$u.SetValue('UninstallString', "powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$dir\uninstall.ps1`"")
$u.Close()
Write-Host '  Added to the right-click menu'

$ff = (Get-Command ffmpeg -ErrorAction SilentlyContinue) -or
      (Test-Path "$env:LOCALAPPDATA\Microsoft\WinGet\Packages\*FFmpeg*\*\bin\ffmpeg.exe")
if (-not $ff) {
    Write-Host '  Video and audio need FFmpeg (free).' -ForegroundColor Yellow
    if ((Get-Command winget -ErrorAction SilentlyContinue) -and (Read-Host '  Install it now with winget? (y/n)') -eq 'y') {
        winget install --id Gyan.FFmpeg -e --source winget
    }
}
Write-Host '  Done. Right-click a file, choose Show more options, then Halo.' -ForegroundColor Green
Write-Host ''
} finally {
    if ($temp -and (Test-Path -LiteralPath $temp)) { Remove-Item -LiteralPath $temp -Recurse -Force }
}
}
