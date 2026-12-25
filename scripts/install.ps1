# Installs NetWorth for the current user, or updates it: builds the release version into
# %LOCALAPPDATA%\Programs\NetWorth, makes the Start menu shortcut and lists the app in Windows'
# installed apps. It never touches the data folder, %LOCALAPPDATA%\NetWorth.
# Exit code 0: installed. 2: skipped, because NetWorth is open. 1: anything else stopped it.
# Keep this file ASCII: Windows PowerShell 5.1 reads it in the PC's own code page.

$ErrorActionPreference = 'Stop'

$repo = Split-Path $PSScriptRoot
$programs = Join-Path $env:LOCALAPPDATA 'Programs'
$install = Join-Path $programs 'NetWorth'
$staging = "$install.new"
$previous = "$install.old"
$exe = Join-Path $install 'NetWorth.exe'
$menu = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs'
$entry = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\NetWorth'

# The version and the short commit, such as 1.0.0+1a2b3c4: the SDK writes both into the exe.
function Get-AppVersion($file) {
    if (-not (Test-Path $file)) { return 'none' }
    (Get-Item $file).VersionInfo.ProductVersion -replace '(\+[0-9a-f]{7})[0-9a-f]+$', '$1'
}

# Only the installed copy counts, so a "dotnet run" copy does not. A process whose path cannot be
# read (started as administrator) counts too: better to skip than to replace a running app.
function Stop-IfOpen {
    if (Get-Process NetWorth -ErrorAction SilentlyContinue | Where-Object { -not $_.Path -or $_.Path -eq $exe }) {
        Write-Host "Skipped: NetWorth is open (installed: $(Get-AppVersion $exe)). Close it and run this again."
        exit 2
    }
}

$failure = 'NetWorth was not installed'
Push-Location $repo
try {
    # Merged code only: a newer version can upgrade the database, and an older one then refuses it.
    if (-not (Get-Command git -ErrorAction SilentlyContinue)) { throw 'Git is missing. Install it: winget install --id Git.Git --exact' }
    $changes = git status --porcelain
    if ($LASTEXITCODE -ne 0) { throw "git status failed in $repo." }
    if ($changes) { throw "There are uncommitted changes. Commit and merge them, or put them aside:`n$($changes -join "`n")" }
    git merge-base --is-ancestor HEAD origin/main
    if ($LASTEXITCODE -ne 0) { throw 'This commit is not in origin/main. Only merged code is installed: switch to main and pull.' }

    Stop-IfOpen

    $sdk = (Get-Content global.json -Raw | ConvertFrom-Json).sdk.version
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue) -or -not ((dotnet --list-sdks) -like "$sdk *")) {
        throw "The .NET SDK $sdk is missing. Install exactly that version: https://dotnet.microsoft.com/download/dotnet/10.0"
    }

    # The native build asks vswhere.exe for the linker and expects it on PATH.
    $vsInstaller = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer'
    $vswhere = Join-Path $vsInstaller 'vswhere.exe'
    if (-not (Test-Path $vswhere) -or -not (& $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath)) {
        throw 'The C++ build tools are missing. Install the "Desktop development with C++" workload: https://visualstudio.microsoft.com/visual-cpp-build-tools/'
    }
    $env:Path = "$env:Path;$vsInstaller"

    # Built next to the installed version, so a failed build leaves that one as it was.
    if (Test-Path $staging) { Remove-Item $staging -Recurse -Force }
    dotnet publish src/NetWorth.App -c Release -r win-x64 -o $staging -p:RestoreLockedMode=true -p:CopyOutputSymbolsToPublishDirectory=false
    if ($LASTEXITCODE -ne 0) { throw 'The build failed (see above). The installed version is unchanged.' }
    Remove-Item (Join-Path $staging '*.pdb')
    Copy-Item (Join-Path $PSScriptRoot 'uninstall.ps1') $staging

    Stop-IfOpen

    $before = Get-AppVersion $exe
    # A rename either works or changes nothing; Move-Item can copy a folder halfway. A .old folder
    # without an installed one is what a stopped run left: it goes only once the new one is in place.
    if (Test-Path $install) {
        if (Test-Path $previous) { Remove-Item $previous -Recurse -Force }
        [IO.Directory]::Move($install, $previous)
    }
    try {
        [IO.Directory]::Move($staging, $install)
    }
    catch {
        if (Test-Path $previous) { [IO.Directory]::Move($previous, $install) }
        throw
    }
    $failure = 'The new NetWorth is in place, but the install did not finish (run this again)'
    if (Test-Path $previous) {
        Remove-Item $previous -Recurse -Force -ErrorAction SilentlyContinue
        if (Test-Path $previous) { Write-Host "The old version could not be removed yet: $previous. The next install removes it." }
    }

    New-Item $menu -ItemType Directory -Force | Out-Null
    $shortcut = (New-Object -ComObject WScript.Shell).CreateShortcut((Join-Path $menu 'NetWorth.lnk'))
    $shortcut.TargetPath = $exe
    $shortcut.WorkingDirectory = $install
    $shortcut.IconLocation = "$exe,0"
    $shortcut.Save()

    # Bypass: a PC that only runs signed scripts would refuse the Uninstall button.
    $powershell = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
    $after = Get-AppVersion $exe
    if (-not (Test-Path $entry)) { New-Item $entry -Force | Out-Null }
    $values = @{
        DisplayName     = 'NetWorth'
        DisplayVersion  = $after
        Publisher       = 'Roel Stevens'
        DisplayIcon     = "$exe,0"
        InstallLocation = $install
        UninstallString = "`"$powershell`" -NoProfile -ExecutionPolicy Bypass -File `"$(Join-Path $install 'uninstall.ps1')`""
        NoModify        = 1
        NoRepair        = 1
    }
    foreach ($value in $values.GetEnumerator()) {
        Set-ItemProperty $entry -Name $value.Key -Value $value.Value
    }

    Write-Host "Installed NetWorth: $before -> $after"
}
catch {
    Write-Host "${failure}: $($_.Exception.Message)"
    exit 1
}
finally {
    if (Test-Path $staging) { Remove-Item $staging -Recurse -Force -ErrorAction SilentlyContinue }
    Pop-Location
}
exit 0
