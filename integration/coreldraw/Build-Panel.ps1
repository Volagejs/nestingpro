param([Parameter(Mandatory)] [string]$Output)
$ErrorActionPreference = 'Stop'
# CorelDRAW hosts .NET Framework WPF controls in its own process.
$framework = Join-Path $env:windir 'Microsoft.NET/Framework64/v4.0.30319'
$references = 'WindowsBase','PresentationCore','PresentationFramework' | ForEach-Object {
    "/reference:$framework\WPF\$_.dll"
}
& "$framework/csc.exe" /nologo /reference:System.Xaml.dll /target:library /platform:x64 "/out:$Output" @references "$PSScriptRoot\Workspace.cs"
if ($LASTEXITCODE -ne 0) { throw 'The CorelDRAW panel build failed.' }
