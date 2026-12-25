# Removes the installed NetWorth: its folder, the Start menu shortcut and the entry in Windows'
# installed apps. The data in %LOCALAPPDATA%\NetWorth stays. install.ps1 copies this file next to
# the app, where the Uninstall button runs it.
# Exit code 0: removed. 2: skipped, because NetWorth is open. 1: anything else stopped it.
# Keep this file ASCII: Windows PowerShell 5.1 reads it in the PC's own code page.

$ErrorActionPreference = 'Stop'

$install = Join-Path $env:LOCALAPPDATA 'Programs\NetWorth'
$exe = Join-Path $install 'NetWorth.exe'
$shortcut = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\NetWorth.lnk'
$entry = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\NetWorth'

$code = 1
try {
    # This script deletes a whole folder, so it only ever deletes the one it was installed in.
    if ($PSScriptRoot -ne $install) {
        Write-Host "Nothing was removed: this script only works from $install."
    }
    elseif (Get-Process NetWorth -ErrorAction SilentlyContinue | Where-Object { -not $_.Path -or $_.Path -eq $exe }) {
        Write-Host 'Nothing was removed: NetWorth is open. Close it and uninstall again.'
        $code = 2
    }
    else {
        # Windows keeps the folder a process works in: step out of it first.
        Set-Location $env:SystemRoot
        [Environment]::CurrentDirectory = $env:SystemRoot
        # The app's files first: when one cannot be removed, the Uninstall button still works.
        Get-ChildItem $install -Force | Where-Object Name -ne 'uninstall.ps1' | Remove-Item -Recurse -Force
        if (Test-Path $shortcut) { Remove-Item $shortcut }
        if (Test-Path $entry) { Remove-Item $entry -Recurse }
        # The folder last: Windows keeps it while another program works in it.
        Remove-Item $install -Recurse -Force -ErrorAction SilentlyContinue
        Write-Host 'NetWorth is removed.'
        if (Test-Path $install) { Write-Host "Its folder is still there, because another program uses it: $install. Delete it by hand." }
        Write-Host "Your data is still there, in $(Join-Path $env:LOCALAPPDATA 'NetWorth')."
        $code = 0
    }
}
catch {
    Write-Host "NetWorth was not fully removed: $($_.Exception.Message)"
}

# The Uninstall button opens a window of its own, which would close before this can be read.
Read-Host 'Press Enter to close' | Out-Null
exit $code
