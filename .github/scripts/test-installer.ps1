[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$InstallerPath
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$appId = '{C3F901E4-53D4-44AD-9054-87D3CFC1ACCB}'
$uninstallKeyName = '{0}_is1' -f $appId
$uninstallRoot = 'Software\Microsoft\Windows\CurrentVersion\Uninstall'
$dataPath = Join-Path $env:LOCALAPPDATA 'FindItData'
$programsPath = [Environment]::GetFolderPath('Programs')
$desktopPath = [Environment]::GetFolderPath('Desktop')
$startMenuGroup = Join-Path $programsPath 'FindIt'
$startMenuShortcut = Join-Path $startMenuGroup 'FindIt.lnk'
$uninstallShortcut = Join-Path $startMenuGroup 'Uninstall FindIt.lnk'
$desktopShortcut = Join-Path $desktopPath 'FindIt.lnk'

function Get-FindItUninstallEntries {
    $entries = [System.Collections.Generic.List[object]]::new()
    $hives = @(
        [Microsoft.Win32.RegistryHive]::CurrentUser,
        [Microsoft.Win32.RegistryHive]::LocalMachine
    )
    $views = @(
        [Microsoft.Win32.RegistryView]::Registry64,
        [Microsoft.Win32.RegistryView]::Registry32
    )

    foreach ($hive in $hives) {
        foreach ($view in $views) {
            $baseKey = [Microsoft.Win32.RegistryKey]::OpenBaseKey($hive, $view)
            try {
                $uninstallKey = $baseKey.OpenSubKey($uninstallRoot)
                if ($null -eq $uninstallKey) {
                    continue
                }

                try {
                    foreach ($keyName in $uninstallKey.GetSubKeyNames()) {
                        $entryKey = $uninstallKey.OpenSubKey($keyName)
                        if ($null -eq $entryKey) {
                            continue
                        }

                        try {
                            $displayName = [string]$entryKey.GetValue('DisplayName')
                            if ($keyName -ieq $uninstallKeyName -or $displayName -ceq 'FindIt') {
                                $entries.Add([pscustomobject]@{
                                    Hive           = $hive
                                    View           = $view
                                    KeyName        = $keyName
                                    DisplayName    = $displayName
                                    InstallLocation = [string]$entryKey.GetValue('InstallLocation')
                                })
                            }
                        }
                        finally {
                            $entryKey.Dispose()
                        }
                    }
                }
                finally {
                    $uninstallKey.Dispose()
                }
            }
            finally {
                $baseKey.Dispose()
            }
        }
    }

    return $entries.ToArray()
}

function Get-ShortcutTarget([string]$Path) {
    $shell = New-Object -ComObject WScript.Shell
    try {
        return $shell.CreateShortcut($Path).TargetPath
    }
    finally {
        [void][Runtime.InteropServices.Marshal]::ReleaseComObject($shell)
    }
}

function Remove-TestShortcut([string]$Path, [string]$ExpectedTarget) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
        return
    }

    try {
        $target = Get-ShortcutTarget -Path $Path
        if ([string]::Equals(
                [IO.Path]::GetFullPath($target),
                [IO.Path]::GetFullPath($ExpectedTarget),
                [StringComparison]::OrdinalIgnoreCase)) {
            Remove-Item -LiteralPath $Path -Force
        }
    }
    catch {
        Write-Warning "Could not verify test shortcut '$Path'; leaving it untouched. $_"
    }
}

function Remove-TestUninstallRegistration([string]$InstallPath) {
    foreach ($entry in @(Get-FindItUninstallEntries)) {
        if ($entry.KeyName -ine $uninstallKeyName -or
            -not [string]::Equals(
                $entry.InstallLocation.TrimEnd('\'),
                $InstallPath.TrimEnd('\'),
                [StringComparison]::OrdinalIgnoreCase)) {
            continue
        }

        $baseKey = [Microsoft.Win32.RegistryKey]::OpenBaseKey($entry.Hive, $entry.View)
        try {
            $uninstallKey = $baseKey.OpenSubKey($uninstallRoot, $true)
            if ($null -ne $uninstallKey) {
                try {
                    $currentEntry = $uninstallKey.OpenSubKey($entry.KeyName)
                    if ($null -ne $currentEntry) {
                        try {
                            $currentLocation = [string]$currentEntry.GetValue('InstallLocation')
                        }
                        finally {
                            $currentEntry.Dispose()
                        }

                        if ([string]::Equals(
                                $currentLocation.TrimEnd('\'),
                                $InstallPath.TrimEnd('\'),
                                [StringComparison]::OrdinalIgnoreCase)) {
                            $uninstallKey.DeleteSubKeyTree($entry.KeyName, $false)
                        }
                    }
                }
                finally {
                    $uninstallKey.Dispose()
                }
            }
        }
        finally {
            $baseKey.Dispose()
        }
    }
}

$guardReasons = [System.Collections.Generic.List[string]]::new()
$existingRegistrations = @(Get-FindItUninstallEntries)
if ($existingRegistrations.Count -gt 0) {
    $guardReasons.Add('A FindIt Installed Apps registration already exists.')
}

if (Test-Path -LiteralPath $dataPath) {
    $dataItem = Get-Item -LiteralPath $dataPath -Force
    if (-not $dataItem.PSIsContainer) {
        $guardReasons.Add("The FindIt data path is already occupied: '$dataPath'.")
    }
    elseif (@(Get-ChildItem -LiteralPath $dataPath -Force).Count -gt 0) {
        $guardReasons.Add("The FindIt data directory is not empty: '$dataPath'.")
    }
}

$knownInstallPaths = @(
    (Join-Path $env:LOCALAPPDATA 'Programs\FindIt'),
    $startMenuGroup,
    $startMenuShortcut,
    $desktopShortcut
)
foreach ($path in $knownInstallPaths) {
    if (Test-Path -LiteralPath $path) {
        $guardReasons.Add("A possible existing FindIt install or shortcut is present: '$path'.")
    }
}

if ($guardReasons.Count -gt 0) {
    throw "Refusing to run the installer smoke test:`n - $($guardReasons -join "`n - ")"
}

$resolvedInstaller = (Resolve-Path -LiteralPath $InstallerPath -PathType Leaf).Path
$runId = [guid]::NewGuid().ToString('N')
$testRoot = Join-Path $env:TEMP "FindIt Installer Smoke Test $runId"
$installPath = Join-Path $testRoot 'Installed FindIt'
$installExe = Join-Path $installPath 'FindIt.exe'
$uninstallerPath = Join-Path $installPath 'unins000.exe'
$sentinelPath = Join-Path $dataPath "installer-smoke-$runId.txt"
$sentinelContent = "FindIt installer smoke test $runId"
$dataDirectoryCreated = -not (Test-Path -LiteralPath $dataPath)
$sentinelCreated = $false

if (Test-Path -LiteralPath $testRoot) {
    throw "The unique smoke-test path unexpectedly already exists: '$testRoot'."
}
if (Test-Path -LiteralPath $sentinelPath) {
    throw "The unique smoke-test sentinel path unexpectedly already exists: '$sentinelPath'."
}

try {
    if ($dataDirectoryCreated) {
        New-Item -ItemType Directory -Path $dataPath | Out-Null
    }
    $sentinelCreated = $true
    [IO.File]::WriteAllText($sentinelPath, $sentinelContent, [Text.UTF8Encoding]::new($false))

    New-Item -ItemType Directory -Path $testRoot | Out-Null
    $installArguments = @(
        '/VERYSILENT',
        '/SUPPRESSMSGBOXES',
        '/NORESTART',
        '/SP-',
        '/TASKS=desktopicon',
        ('/DIR="{0}"' -f $installPath)
    )
    $installResult = Start-Process -FilePath $resolvedInstaller -ArgumentList $installArguments -Wait -PassThru -NoNewWindow
    if ($installResult.ExitCode -ne 0) {
        throw "Installer exited with code $($installResult.ExitCode)."
    }

    if (-not (Test-Path -LiteralPath $installExe -PathType Leaf)) {
        throw "Installed application was not found at '$installExe'."
    }
    if (-not (Test-Path -LiteralPath $uninstallerPath -PathType Leaf)) {
        throw "Generated uninstaller was not found at '$uninstallerPath'."
    }

    $registrations = @(Get-FindItUninstallEntries)
    $expectedRegistrations = @($registrations | Where-Object {
        $_.DisplayName -ceq 'FindIt' -and
        [string]::Equals(
            $_.InstallLocation.TrimEnd('\'),
            $installPath.TrimEnd('\'),
            [StringComparison]::OrdinalIgnoreCase)
    })
    if ($expectedRegistrations.Count -eq 0 -or $registrations.Count -ne $expectedRegistrations.Count) {
        throw 'Installed Apps registration is missing or does not point to the smoke-test install path.'
    }
    if (-not (Test-Path -LiteralPath $startMenuShortcut -PathType Leaf)) {
        throw "Start Menu shortcut was not created at '$startMenuShortcut'."
    }
    if (-not (Test-Path -LiteralPath $desktopShortcut -PathType Leaf)) {
        throw "The selected optional Desktop shortcut was not created at '$desktopShortcut'."
    }
    foreach ($shortcut in @($startMenuShortcut, $desktopShortcut)) {
        if (-not [string]::Equals(
                [IO.Path]::GetFullPath((Get-ShortcutTarget -Path $shortcut)),
                [IO.Path]::GetFullPath($installExe),
                [StringComparison]::OrdinalIgnoreCase)) {
            throw "Shortcut '$shortcut' does not target the installed FindIt executable."
        }
    }

    $uninstallResult = Start-Process -FilePath $uninstallerPath -ArgumentList @(
        '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART'
    ) -Wait -PassThru -NoNewWindow
    if ($uninstallResult.ExitCode -ne 0) {
        throw "Uninstaller exited with code $($uninstallResult.ExitCode)."
    }

    if (Test-Path -LiteralPath $installPath) {
        throw "Installer files remain after uninstall at '$installPath'."
    }
    if (@(Get-FindItUninstallEntries).Count -gt 0) {
        throw 'FindIt Installed Apps registration remains after uninstall.'
    }
    if ((Test-Path -LiteralPath $startMenuShortcut) -or (Test-Path -LiteralPath $desktopShortcut)) {
        throw 'One or more FindIt shortcuts remain after uninstall.'
    }
    if (Test-Path -LiteralPath $uninstallShortcut) {
        throw "The FindIt uninstall shortcut remains after uninstall at '$uninstallShortcut'."
    }
    if (-not (Test-Path -LiteralPath $sentinelPath -PathType Leaf) -or
        [IO.File]::ReadAllText($sentinelPath) -cne $sentinelContent) {
        throw 'The test data sentinel did not survive silent uninstall.'
    }

    Write-Host 'PASS: installer registration, shortcuts, silent uninstall, and data preservation.'
}
finally {
    Remove-TestShortcut -Path $startMenuShortcut -ExpectedTarget $installExe
    Remove-TestShortcut -Path $uninstallShortcut -ExpectedTarget $uninstallerPath
    Remove-TestShortcut -Path $desktopShortcut -ExpectedTarget $installExe
    if ((Test-Path -LiteralPath $startMenuGroup -PathType Container) -and
        @(Get-ChildItem -LiteralPath $startMenuGroup -Force).Count -eq 0) {
        Remove-Item -LiteralPath $startMenuGroup -Force
    }
    try {
        Remove-TestUninstallRegistration -InstallPath $installPath
    }
    catch {
        Write-Warning "Could not remove a test-owned uninstall registration. $_"
    }

    if ($sentinelCreated -and (Test-Path -LiteralPath $sentinelPath -PathType Leaf)) {
        try {
            if ([IO.File]::ReadAllText($sentinelPath) -ceq $sentinelContent) {
                Remove-Item -LiteralPath $sentinelPath -Force
            }
            else {
                Write-Warning "The test sentinel changed; leaving it untouched at '$sentinelPath'."
            }
        }
        catch {
            Write-Warning "Could not clean the test sentinel at '$sentinelPath'. $_"
        }
    }

    if ($dataDirectoryCreated -and (Test-Path -LiteralPath $dataPath -PathType Container)) {
        if (@(Get-ChildItem -LiteralPath $dataPath -Force).Count -eq 0) {
            Remove-Item -LiteralPath $dataPath -Force
        }
        else {
            Write-Warning "The data directory contains files beyond the test sentinel; preserving it at '$dataPath'."
        }
    }

    if (Test-Path -LiteralPath $installPath) {
        Remove-Item -LiteralPath $installPath -Recurse -Force
    }
    if ((Test-Path -LiteralPath $testRoot -PathType Container) -and
        @(Get-ChildItem -LiteralPath $testRoot -Force).Count -eq 0) {
        Remove-Item -LiteralPath $testRoot -Force
    }
}
