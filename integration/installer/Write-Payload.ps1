[CmdletBinding()]
param([Parameter(Mandatory)] [string]$Source, [Parameter(Mandatory)] [string]$Output)

$ErrorActionPreference = 'Stop'
$sourceRoot = (Resolve-Path -LiteralPath $Source).Path
$xml = [Xml.XmlDocument]::new()
$ns = 'http://wixtoolset.org/schemas/v4/wxs'
function Add-Element($Parent, [string]$Name, [hashtable]$Attributes) {
    $element = $xml.CreateElement($Name, $ns)
    foreach ($attribute in $Attributes.GetEnumerator()) {
        $element.SetAttribute($attribute.Key, [string]$attribute.Value)
    }
    [void]$Parent.AppendChild($element)
    return $element
}
function Get-Identity([string]$Relative) {
    return [Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes("NestingPro/Msi/$($Relative.ToLowerInvariant())"))
}
function Write-Directory($Parent, [string]$Path) {
    $files = @(Get-ChildItem -LiteralPath $Path -File | Sort-Object Name)
    foreach ($file in $files) {
        $relative = [IO.Path]::GetRelativePath($sourceRoot, $file.FullName)
        $identity = Get-Identity $relative
        $guid = [Guid]::new([byte[]]$identity[0..15])
        $id = 'c' + $guid.ToString('N')
        $component = Add-Element $Parent 'Component' @{ Id = $id; Guid = $guid.ToString() }
        [void](Add-Element $component 'File' @{ Id = "f$id"; Source = $file.FullName })
        [void](Add-Element $component 'RegistryValue' @{
            Root = 'HKCU'; Key = 'Software\NestingPro\Installer\Files'; Name = $id; Value = '1'; KeyPath = 'yes'
        })
        if ($file -eq $files[0] -and $Path -ne $sourceRoot) {
            [void](Add-Element $component 'RemoveFolder' @{ Id = "r$id"; On = 'uninstall' })
        }
        [void](Add-Element $group 'ComponentRef' @{ Id = $id })
    }
    foreach ($subfolder in (Get-ChildItem -LiteralPath $Path -Directory | Sort-Object Name)) {
        $relative = [IO.Path]::GetRelativePath($sourceRoot, $subfolder.FullName)
        $identity = Get-Identity $relative
        $directoryId = 'd' + [Convert]::ToHexString([byte[]]$identity[0..15])
        $node = Add-Element $Parent 'Directory' @{ Id = $directoryId; Name = $subfolder.Name }
        Write-Directory $node $subfolder.FullName
    }
}

$wix = Add-Element $xml 'Wix' @{}
$directories = Add-Element $wix 'Fragment' @{}
$directory = Add-Element $directories 'DirectoryRef' @{ Id = 'INSTALLFOLDER' }
$definitions = Add-Element $wix 'Fragment' @{}
$group = Add-Element $definitions 'ComponentGroup' @{ Id = 'Payload' }
Write-Directory $directory $sourceRoot
$xml.Save($Output)
