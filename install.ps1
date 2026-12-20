#requires -Version 5.1
<#
    Installs TouchCraft to %LOCALAPPDATA%\Programs\TouchCraft and creates Desktop + Start Menu shortcuts.

    Why not run it from the workspace "dist" folder? Files under this workspace inherit a Low mandatory
    integrity label. Executables started from there run at Low integrity, which makes Windows refuse
    brightness WMI calls, AppData config writes and the system-gesture takeover. A normal folder such
    as %LOCALAPPDATA%\Programs gives the app the usual Medium integrity.
#>
param(
    [string]$Source = (Join-Path $PSScriptRoot 'dist\TouchCraft'),
    [string]$Destination = (Join-Path $env:LOCALAPPDATA 'Programs\TouchCraft')
)

$ErrorActionPreference = 'Stop'
if (-not (Test-Path (Join-Path $Source 'TouchCraft.exe'))) { throw "TouchCraft.exe not found in $Source. Run build.ps1 first." }

# Stop an existing TouchCraft so its files can be replaced. If it was killed while taking over system
# gestures, the next launch sees its leftover backup and restores the original settings first.
Get-Process TouchCraft -ErrorAction SilentlyContinue | ForEach-Object { Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue }
Start-Sleep -Milliseconds 400

New-Item -ItemType Directory -Force -Path $Destination | Out-Null
Copy-Item (Join-Path $Source '*') $Destination -Recurse -Force

# Copying to a normal folder drops the workspace's inherited Low integrity label (the new files
# inherit the destination folder's ACL). Verify that the installed exe is not Low-labelled.
$label = (& icacls.exe (Join-Path $Destination 'TouchCraft.exe') 2>&1 | Out-String)
if ($label -match 'Low Mandatory Level') {
    Write-Warning 'Installed exe still shows a Low integrity label; brightness/takeover may be refused.'
}

$shell = New-Object -ComObject WScript.Shell
$targets = @(
    (Join-Path ([Environment]::GetFolderPath('Desktop')) 'TouchCraft.lnk'),
    (Join-Path ([Environment]::GetFolderPath('Programs')) 'TouchCraft.lnk')
)
foreach ($lnk in $targets) {
    $sc = $shell.CreateShortcut($lnk)
    $sc.TargetPath = Join-Path $Destination 'TouchCraft.exe'
    $sc.WorkingDirectory = $Destination
    $sc.IconLocation = (Join-Path $Destination 'TouchCraft.exe') + ',0'
    $sc.Description = 'TouchCraft - touchpad gestures'
    $sc.Save()
    Write-Host "shortcut -> $lnk"
}
Write-Host "installed -> $(Join-Path $Destination 'TouchCraft.exe')"
