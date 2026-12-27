# Removes everything install.ps1 added. Your own files are not touched.
& {
$ErrorActionPreference = 'Stop'
$dir = Join-Path $env:LOCALAPPDATA 'Programs\Halo'
Get-Process Halo -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq "$dir\Halo.exe" } | Stop-Process -Force
Start-Sleep -Milliseconds 300
$user = [Microsoft.Win32.Registry]::CurrentUser
foreach ($key in 'Software\Classes\*\shell\Halo', 'Software\Classes\Directory\shell\Halo',
                 'Software\Microsoft\Windows\CurrentVersion\Uninstall\Halo') { $user.DeleteSubKeyTree($key, $false) }
Set-Location $env:USERPROFILE
foreach ($file in 'Halo.exe', 'startup.cache', 'settings.ini', 'uninstall.ps1') {
    if (Test-Path -LiteralPath "$dir\$file") { Remove-Item -LiteralPath "$dir\$file" -Force }
}
if ((Test-Path -LiteralPath $dir) -and -not (Get-ChildItem -LiteralPath $dir -Force)) { Remove-Item -LiteralPath $dir -Force }
Write-Host 'Halo was removed.' -ForegroundColor Green
}
