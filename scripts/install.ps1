<#
.SYNOPSIS
Installs SnapDeck for the current user, or updates it if it is already installed.

.DESCRIPTION
Builds a release version, copies it to %LOCALAPPDATA%\Programs\SnapDeck, adds a Start menu
shortcut and starts it. Doesn't need administrator rights.

.PARAMETER Uninstall
Removes the installed copy, its shortcut and its Start with Windows entry. Saved layouts and
workspaces are kept.
#>
param([switch]$Uninstall)

$ErrorActionPreference = 'Stop'

$project = Join-Path $PSScriptRoot '..\src\SnapDeck\SnapDeck.csproj'
$installFolder = Join-Path $env:LOCALAPPDATA 'Programs\SnapDeck'
$newFolder = "$installFolder.new"
$oldFolder = "$installFolder.old"
$program = Join-Path $installFolder 'SnapDeck.exe'
$shortcutPath = Join-Path ([Environment]::GetFolderPath('Programs')) 'SnapDeck.lnk'
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'

function Stop-InstalledCopy {
    $running = @(Get-Process SnapDeck -ErrorAction Ignore | Where-Object { $_.Path -eq $program })
    if ($running.Count -eq 0) { return }

    # Ask first, so it can remove its tray icon. Versions before this signal existed have to be stopped.
    $exitSignal = $null
    if ([Threading.EventWaitHandle]::TryOpenExisting('Local\SnapDeck.Exit', [ref]$exitSignal)) {
        [void]$exitSignal.Set()
        $exitSignal.Dispose()
        $running | Wait-Process -Timeout 10 -ErrorAction Ignore
    }

    $running = @($running | Where-Object { -not $_.HasExited })
    if ($running.Count -gt 0) {
        $running | Stop-Process -Force
        $running | Wait-Process -Timeout 10 -ErrorAction Ignore
    }
}

# Windows can keep a program's files locked for a moment after it stops.
function Invoke-WithRetry([scriptblock]$action) {
    for ($attempt = 1; ; $attempt++) {
        try {
            & $action
            return
        } catch {
            if ($attempt -ge 20) { throw }
            Start-Sleep -Milliseconds 500
        }
    }
}

function Remove-FolderIfPresent($path) {
    Invoke-WithRetry {
        if (Test-Path -LiteralPath $path) {
            Remove-Item -LiteralPath $path -Recurse -Force
        }
    }
}

if ($Uninstall) {
    Stop-InstalledCopy
    Remove-FolderIfPresent $installFolder
    if (Test-Path -LiteralPath $shortcutPath) {
        Remove-Item -LiteralPath $shortcutPath
    }

    # Leave the entry alone if it starts a different copy, such as a development build.
    $startup = (Get-ItemProperty $runKey).SnapDeck
    if ($startup -and $startup.StartsWith("`"$program`"", [StringComparison]::OrdinalIgnoreCase)) {
        Remove-ItemProperty $runKey -Name SnapDeck
    }
    Write-Host 'SnapDeck was uninstalled. Your saved layouts and workspaces were kept.'
    return
}

# Build beside the installed copy, so a failed build leaves that one working.
Remove-FolderIfPresent $newFolder
dotnet publish $project --configuration Release --output $newFolder --nologo --verbosity quiet
if ($LASTEXITCODE -ne 0) {
    Remove-FolderIfPresent $newFolder
    throw 'The build failed, so nothing was installed or changed.'
}

# Swap whole folders by renaming, so there is never a half-updated copy.
Stop-InstalledCopy
Remove-FolderIfPresent $oldFolder
if (Test-Path -LiteralPath $installFolder) {
    Invoke-WithRetry { [IO.Directory]::Move($installFolder, $oldFolder) }
}
try {
    Invoke-WithRetry { [IO.Directory]::Move($newFolder, $installFolder) }
} catch {
    if (Test-Path -LiteralPath $oldFolder) {
        [IO.Directory]::Move($oldFolder, $installFolder)
    }
    throw
}
Remove-FolderIfPresent $oldFolder

$shortcut = (New-Object -ComObject WScript.Shell).CreateShortcut($shortcutPath)
$shortcut.TargetPath = $program
$shortcut.WorkingDirectory = $installFolder
$shortcut.Description = 'Window manager'
$shortcut.Save()

Write-Host "SnapDeck is installed in $installFolder and is in your Start menu."

# Only one copy can run at a time, so starting it now would just open the other one.
if (Get-Process SnapDeck -ErrorAction Ignore) {
    Write-Host 'Another copy of SnapDeck is running. Exit it from its tray icon, then start SnapDeck from the Start menu.'
} else {
    Start-Process $program
}
