[CmdletBinding()]
param(
    [ValidatePattern('^\d{1,3}\.\d{1,3}\.\d{1,5}$')] [string]$Version = '0.17.1',
    [string]$OutputDirectory = 'artifacts/installer',
    [string]$CorelGms,
    [string]$Dotnet = 'dotnet'
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$destination = [IO.Path]::GetFullPath($OutputDirectory)
$nativeMacro = if ($CorelGms) { (Resolve-Path -LiteralPath $CorelGms).Path }
$versionValue = [version]$Version
if ($versionValue.Major -gt 255 -or $versionValue.Minor -gt 255 -or $versionValue.Build -gt 65535) {
    throw 'The version is outside Windows Installer product version limits.'
}
if ($nativeMacro) {
    $stream = [IO.File]::OpenRead($nativeMacro)
    try {
        $header = [byte[]]::new(4)
        $count = $stream.Read($header, 0, $header.Length)
        if ($count -ne 4 -or [Convert]::ToHexString($header) -ne '474D5301') {
            throw 'The GMS payload must originate from a real CorelDRAW macro project.'
        }
    }
    finally { $stream.Dispose() }
}

function Invoke-Dotnet {
    & $Dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet failed ($LASTEXITCODE): $($args -join ' ')" }
}

$build = Join-Path $destination ('build-' + [Guid]::NewGuid().ToString('N'))
$payload = Join-Path $build 'payload'
$bridgeOutput = Join-Path $build 'bridge'
[IO.Directory]::CreateDirectory($build) | Out-Null
$previousRollForward = $env:DOTNET_ROLL_FORWARD
Push-Location $root
try {
    $desktop = 'src/NestingPro.Desktop/NestingPro.Desktop.csproj'
    $bridge = 'src/NestingPro.CorelBridge/NestingPro.CorelBridge.csproj'
    $runtimeSettings = @('-r', 'win-x64', '-p:SelfContained=true', '-p:NuGetLockFilePath=packages.win-x64.lock.json')
    foreach ($project in @($desktop, $bridge)) {
        Invoke-Dotnet restore $project @runtimeSettings --locked-mode
    }
    Invoke-Dotnet publish $desktop @runtimeSettings -c Release --no-restore -o $payload '-p:DebugType=None' '-p:DebugSymbols=false'
    Invoke-Dotnet publish $bridge @runtimeSettings -c Release --no-restore -o $bridgeOutput '-p:DebugType=None' '-p:DebugSymbols=false'
    foreach ($entry in @('exe', 'dll', 'deps.json', 'runtimeconfig.json')) {
        Copy-Item -LiteralPath (Join-Path $bridgeOutput "NestingPro.CorelBridge.$entry") -Destination $payload
    }
    foreach ($asset in @('hostfxr.dll', 'coreclr.dll', 'PresentationFramework.dll', 'NestingPro.Desktop.exe',
        'NestingPro.CorelBridge.exe', 'Clipper2Lib.dll')) {
        if (!(Test-Path -LiteralPath (Join-Path $payload $asset) -PathType Leaf)) {
            throw "Incomplete self-contained Windows x64 payload: $asset"
        }
    }

    if ($nativeMacro) { & "$root/integration/coreldraw/Build-Panel.ps1" -Output (Join-Path $payload "NestingPro.Workspace.dll") }
    $manuals = Join-Path $payload 'docs'
    $corelAssets = Join-Path $payload 'integration/coreldraw'
    $samples = Join-Path $manuals 'samples'
    foreach ($directory in @($manuals, $corelAssets, $samples)) {
        [IO.Directory]::CreateDirectory($directory) | Out-Null
    }
    Copy-Item -LiteralPath @('INSTALLATION.md', 'USER_GUIDE.tr.md', 'USER_GUIDE.en.md', 'ARCHITECTURE.md', 'TESTING.md',
        'LICENSE', 'THIRD_PARTY_NOTICES.md') -Destination $manuals
    Copy-Item -LiteralPath 'integration/coreldraw/NestingProCommands.bas' -Destination $corelAssets
    Copy-Item -LiteralPath 'integration/coreldraw/icons' -Destination $corelAssets -Recurse
    Copy-Item -LiteralPath @('samples/README.md', 'samples/150x300-krom.json', 'samples/holed-sheet.svg') -Destination $samples
    $assets = Get-Content 'src/NestingPro.Desktop/obj/project.assets.json' -Raw | ConvertFrom-Json
    $clipperLicense = $assets.packageFolders.PSObject.Properties.Name | ForEach-Object {
        Join-Path $_ 'clipper2/2.0.0/License.txt'
    } | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    if (!$clipperLicense) { throw 'The restored Clipper2 license is missing.' }
    Copy-Item -LiteralPath $clipperLicense -Destination (Join-Path $manuals 'LICENSE.Clipper2.txt')
    $runtime = Get-Content -LiteralPath (Join-Path $payload 'NestingPro.Desktop.runtimeconfig.json') -Raw | ConvertFrom-Json
    foreach ($framework in $runtime.runtimeOptions.includedFrameworks) {
        $runtimePackage = "$($framework.name.ToLowerInvariant()).runtime.win-x64/$($framework.version)"
        $licenses = @($assets.packageFolders.PSObject.Properties.Name | ForEach-Object {
            Get-ChildItem -LiteralPath (Join-Path $_ $runtimePackage) -File -ErrorAction SilentlyContinue |
                Where-Object { $_.Name -match '^LICENSE(\.TXT)?$|^THIRD-PARTY-NOTICES\.TXT$' }
        })
        if ($licenses.Count -eq 0) { throw "The runtime license is missing: $runtimePackage" }
        foreach ($license in $licenses) {
            Copy-Item -LiteralPath $license.FullName -Destination (Join-Path $manuals "$($framework.name).$($license.Name)")
        }
    }

    $harvested = Join-Path $build 'Payload.wxs'
    & (Join-Path $PSScriptRoot 'Write-Payload.ps1') -Source $payload -Output $harvested
    Invoke-Dotnet tool restore
    # WiX 5 runs on .NET 6. Use the installed supported SDK runtime on the build host.
    $env:DOTNET_ROLL_FORWARD = 'Major'
    $flavor = if ($nativeMacro) { '' } else { '-standalone' }
    $package = Join-Path $destination "NestingPro-$Version-win-x64$flavor.msi"
    $macroVariables = if ($nativeMacro) { @('-d', 'HasGms=1', '-d', "Gms=$nativeMacro") } else { @('-d', 'HasGms=0') }
    $sources = @((Join-Path $PSScriptRoot 'NestingPro.wxs'), $harvested)
    Invoke-Dotnet tool run wix build -arch x64 -d "Version=$Version" @macroVariables @sources -o $package
    $hash = Get-FileHash -Algorithm SHA256 -LiteralPath $package
    [IO.File]::WriteAllText("$package.sha256", "$($hash.Hash)  $([IO.Path]::GetFileName($package))" + [Environment]::NewLine)
    Write-Output $package
}
finally {
    $env:DOTNET_ROLL_FORWARD = $previousRollForward
    Pop-Location
}
