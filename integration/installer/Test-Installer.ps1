[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string]$Package,
    [string]$UpgradePackage,
    [string]$OutputDirectory = 'artifacts/installer-smoke',
    [string]$CollisionProbeGms,
    [switch]$RequireCorel,
    [switch]$RequireWindows10
)

$ErrorActionPreference = 'Stop'
$hostVersion = Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
$hostBuild = [int]$hostVersion.CurrentBuildNumber
$architecture = [System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString()
if ($RequireWindows10 -and ($architecture -ne 'X64' -or $hostVersion.InstallationType -ne 'Client' -or
    $hostBuild -lt 10240 -or $hostBuild -ge 22000)) {
    throw "Windows 10 x64 client is required for this acceptance test. Found $architecture $($hostVersion.InstallationType) build $hostBuild."
}
$registration = 'HKCU:\Software\NestingPro\Installer'
if (Test-Path -LiteralPath $registration) {
    throw 'A Nesting Pro MSI installation already exists for this user. Use a disposable Windows user to run the smoke test.'
}
$setup = (Resolve-Path -LiteralPath $Package).Path
$update = if ($UpgradePackage) { (Resolve-Path -LiteralPath $UpgradePackage).Path }
$output = Join-Path ([IO.Path]::GetFullPath($OutputDirectory)) ([Guid]::NewGuid().ToString('N'))
$install = Join-Path $output 'Installed Nesting Pro'
$presets = Join-Path $output 'Preset data'
[IO.Directory]::CreateDirectory($output) | Out-Null
[pscustomobject]@{
    Architecture = $architecture
    InstallationType = $hostVersion.InstallationType
    Build = $hostBuild
    DisplayVersion = $hostVersion.DisplayVersion
    RequireWindows10 = [bool]$RequireWindows10
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $output 'environment.json') -Encoding utf8
$msiexec = Join-Path $env:SystemRoot 'System32/msiexec.exe'
$corelGmsFolder = Join-Path $env:APPDATA 'Corel/CorelDRAW Graphics Suite 2026/Draw/GMS'
$ourGms = Join-Path $corelGmsFolder 'NestingProCorel2026.gms'
if ($RequireCorel -and (Test-Path -LiteralPath $ourGms)) {
    throw 'The CorelDRAW macro name is already occupied. The smoke test will leave the existing file untouched.'
}
$otherMacros = @{}
foreach ($file in (Get-ChildItem -LiteralPath $corelGmsFolder -Filter '*.gms' -File -ErrorAction SilentlyContinue)) {
    $otherMacros[$file.FullName] = (Get-FileHash -Algorithm SHA256 -LiteralPath $file.FullName).Hash
}

function Invoke-Msi([string]$Mode, [string]$Msi, [string]$Log, [string[]]$Properties = @(), [int]$ExpectedExit = 0) {
    $arguments = @($Mode, ('"{0}"' -f $Msi), '/qn', '/norestart', '/l*v', ('"{0}"' -f (Join-Path $output $Log)))
    $process = Start-Process -FilePath $msiexec -ArgumentList ($arguments + $Properties) -WindowStyle Hidden -Wait -PassThru
    if ($process.ExitCode -ne $ExpectedExit) {
        Select-String -LiteralPath (Join-Path $output $Log) -Pattern 'Return value 3|Dönen değer 3|Nesting Pro --|^Nesting Pro requires|Error [0-9]{4}' |
            Select-Object -Last 16 | ForEach-Object { Write-Host $_.Line }
        throw "Windows Installer $Mode failed with exit code $($process.ExitCode)."
    }
}
function Invoke-DesktopSmoke([string]$Switch, [string]$Report) {
    $desktop = Join-Path $install 'NestingPro.Desktop.exe'
    $reportFile = Join-Path $output $Report
    $process = Start-Process -FilePath $desktop -ArgumentList $Switch, ('"{0}"' -f $reportFile) -WindowStyle Hidden -PassThru
    try {
        if (!$process.WaitForExit(120000)) {
            $process.Kill()
            $process.WaitForExit()
            throw 'The installed desktop smoke test timed out.'
        }
        if ($process.ExitCode -ne 0 -or !(Test-Path -LiteralPath $reportFile)) {
            Get-Content -LiteralPath "$reportFile.error.txt" -ErrorAction SilentlyContinue | Write-Host
            throw "The installed desktop failed ($($process.ExitCode))."
        }
    }
    finally { $process.Dispose() }
    Get-Content -LiteralPath $reportFile
}
function Verify-Installation {
    $bridge = Join-Path $install 'NestingPro.CorelBridge.exe'
    $entry = Get-ItemProperty -LiteralPath $registration
    if ($entry.BridgePath -ne $bridge -or [IO.Path]::TrimEndingDirectorySeparator($entry.InstallDirectory) -ne $install -or
        [IO.Path]::TrimEndingDirectorySeparator($entry.PresetDirectory) -ne $presets -or
        !(Test-Path -LiteralPath $presets -PathType Container)) {
        throw 'The per-user MSI registration or preset directory is missing.'
    }
    foreach ($file in @('coreclr.dll', 'PresentationFramework.dll', 'Clipper2Lib.dll', 'NestingPro.CorelBridge.exe',
        'docs/INSTALLATION.md', 'docs/USER_GUIDE.tr.md', 'docs/USER_GUIDE.en.md',
        'docs/LICENSE.Clipper2.txt', 'docs/samples/150x300-krom.json', 'docs/samples/holed-sheet.svg',
        'integration/coreldraw/NestingProCommands.bas')) {
        if (!(Test-Path -LiteralPath (Join-Path $install $file) -PathType Leaf)) { throw "Missing installed file: $file" }
    }
    foreach ($file in @('NestingPro.Desktop.exe', 'NestingPro.CorelBridge.exe', 'coreclr.dll')) {
        $image = [IO.File]::ReadAllBytes((Join-Path $install $file))
        $header = [BitConverter]::ToInt32($image, 0x3c)
        if ([BitConverter]::ToUInt16($image, $header + 4) -ne 0x8664) { throw "Installed file is not x64: $file" }
    }
    $shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) 'Nesting Pro/Nesting Pro.lnk'
    if (!(Test-Path -LiteralPath $shortcut)) { throw 'The Start menu shortcut was not installed.' }
    if ($RequireCorel) {
        $probe = & $bridge --integration-probe
        if ($LASTEXITCODE -ne 0) { throw 'Installed bridge failed to detect CorelDRAW 2026 with VBA.' }
        $details = $probe | ConvertFrom-Json
        if ([IO.Path]::TrimEndingDirectorySeparator($details.UserGmsPath) -ne $corelGmsFolder -or
            $entry.CorelGmsPath2026 -ne $ourGms -or !(Test-Path -LiteralPath $ourGms)) {
            throw 'Windows Installer and CorelDRAW disagree about the installed user GMS path.'
        }
        & $bridge --verify-installed-gms $ourGms
        if ($LASTEXITCODE -ne 0) { throw 'CorelDRAW could not load the installed native GMS.' }
    }
    elseif ($entry.PSObject.Properties['CorelGmsPath2026']) {
        throw 'A standalone MSI smoke test unexpectedly registered a native macro.'
    }
    return [string]$entry.Version
}

$properties = @(('INSTALLFOLDER="{0}"' -f $install), ('DATAFOLDER="{0}"' -f $presets))
if (!$RequireCorel) { $properties += 'INSTALLCOREL=0' }
if ($CollisionProbeGms) {
    if (!$RequireCorel -or !(Test-Path -LiteralPath $corelGmsFolder -PathType Container)) {
        throw 'The collision probe requires an existing CorelDRAW GMS folder and -RequireCorel.'
    }
    $probeSource = (Resolve-Path -LiteralPath $CollisionProbeGms).Path
    $original = (Get-FileHash -LiteralPath $probeSource).Hash
    [IO.File]::Copy($probeSource, $ourGms, $false)
    try {
        Invoke-Msi '/i' $setup 'gms-collision.log' $properties 1603
        $expectedMessage = 'A CorelDRAW macro named NestingProCorel2026.gms already exists'
        if (!(Select-String -LiteralPath (Join-Path $output 'gms-collision.log') -Pattern $expectedMessage -SimpleMatch -Quiet) -or
            (Get-FileHash -LiteralPath $ourGms).Hash -ne $original -or (Test-Path -LiteralPath $registration)) {
            throw 'A pre-existing GMS was not protected by Windows Installer.'
        }
        Write-Output 'A foreign GMS with the same name was preserved and installation was declined.'
    }
    finally {
        if ((Get-ItemProperty -LiteralPath $registration -ErrorAction SilentlyContinue).BridgePath -eq
            (Join-Path $install 'NestingPro.CorelBridge.exe')) {
            Invoke-Msi '/x' $setup 'gms-collision-cleanup.log'
        }
        if ((Test-Path -LiteralPath $ourGms) -and (Get-FileHash -LiteralPath $ourGms).Hash -eq $original) {
            [IO.File]::Delete($ourGms)
        }
    }
}
$current = $null
try {
    Invoke-Msi '/i' $setup 'install.log' $properties
    $current = $setup
    $version = @(Verify-Installation)[-1]
    Invoke-DesktopSmoke '--smoke' 'wpf.txt'
    if ($RequireCorel) {
        $bridge = Join-Path $install 'NestingPro.CorelBridge.exe'
        $module = Join-Path $install 'integration/coreldraw/NestingProCommands.bas'
        $macroProbe = Join-Path $output ('NPInstaller_' + [Guid]::NewGuid().ToString('N').Substring(0, 8) + '.gms')
        & $bridge --accept-gms $module $macroProbe
        if ($LASTEXITCODE -ne 0) { throw 'The installed VBA source could not resolve the MSI bridge and selection context.' }
        Invoke-DesktopSmoke '--corel-smoke' 'corel-wpf.txt'
    }

    $sentinel = Join-Path $presets 'presets.json'
    [IO.File]::WriteAllText($sentinel, '[{"Name":"MSI fixture preset"}]')
    if ($update) {
        $upgradeProperties = if ($RequireCorel) { @() } else { @('INSTALLCOREL=0') }
        Invoke-Msi '/i' $update 'upgrade.log' $upgradeProperties
        $current = $update
        $updatedVersion = @(Verify-Installation)[-1]
        if ([version]$updatedVersion -le [version]$version -or
            [IO.File]::ReadAllText($sentinel) -ne '[{"Name":"MSI fixture preset"}]') {
            throw 'The major upgrade did not retain the preset or install the new version.'
        }
        Invoke-DesktopSmoke '--smoke' 'wpf-upgrade.txt'
        Write-Output "Major upgrade passed: $version -> $updatedVersion."
    }

    Invoke-Msi '/x' $current 'uninstall.log'
    $current = $null
    $shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) 'Nesting Pro/Nesting Pro.lnk'
    if ((Get-ChildItem -LiteralPath $install -File -Recurse -ErrorAction SilentlyContinue) -or
        (Test-Path -LiteralPath $shortcut) -or
        (Test-Path -LiteralPath $registration) -or ($RequireCorel -and (Test-Path -LiteralPath $ourGms))) {
        throw 'Uninstall left an owned desktop, bridge, shortcut, registration or GMS behind.'
    }
    if ([IO.File]::ReadAllText($sentinel) -ne '[{"Name":"MSI fixture preset"}]') {
        throw 'Uninstall changed or removed a user preset.'
    }
    foreach ($macro in $otherMacros.GetEnumerator()) {
        if (!(Test-Path -LiteralPath $macro.Key) -or
            (Get-FileHash -Algorithm SHA256 -LiteralPath $macro.Key).Hash -ne $macro.Value) {
            throw 'Install or uninstall changed another CorelDRAW macro.'
        }
    }
    Write-Output "Install, self-contained launch, registry, preset preservation and uninstall passed. Logs: $output"
}
finally {
    if ($current) { Invoke-Msi '/x' $current 'cleanup.log' }
}
