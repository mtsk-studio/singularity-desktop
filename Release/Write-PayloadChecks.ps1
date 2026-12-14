[CmdletBinding()]
param([Parameter(Mandatory)][string]$Publish,[Parameter(Mandatory)][string]$Output)
$ErrorActionPreference='Stop'
# Bake the list into the uninstaller. Never trust an editable list in the install folder.
$root=(Resolve-Path -LiteralPath $Publish).Path
$paths=Get-ChildItem -LiteralPath $root -File -Recurse | ForEach-Object {
    $name=[IO.Path]::GetRelativePath($root,$_.FullName)
    if($name -notmatch '^[\w .()+,\\@-]+$' -or $name.StartsWith('..')){throw "Unsupported package path $name"}
    $name
}
if($paths -notcontains 'SingularityDesktop.exe' -or $paths -notcontains 'SingularityDesktop.dll'){throw 'Application payload missing'}
$paths | Sort-Object | ForEach-Object {"  CheckPayloadFile('$_');"} | Set-Content -LiteralPath $Output -Encoding utf8BOM
