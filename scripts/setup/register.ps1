[CmdletBinding(DefaultParameterSetName='Preview')]
param(
    [Parameter(Mandatory,Position=0)][string]$Project,
    [Parameter(ParameterSetName='Preview')][switch]$DryRun,
    [Parameter(ParameterSetName='Write')][switch]$Apply,
    [switch]$ObserveOnly
)

$ErrorActionPreference = 'Stop'
$directory = Get-Item -LiteralPath $Project
if (!$directory.PSIsContainer -or $directory.PSProvider.Name -ne 'FileSystem') {
    throw 'Project must be a local directory.'
}
$root = $directory.FullName
if ($root.StartsWith('\\')) { throw 'Local projects only.' }
for ($item = $directory; $null -ne $item; $item = $item.Parent) {
    if ($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint) {
        throw 'Project path contains a reparse point.'
    }
}
$exe = (Get-Item -LiteralPath (Join-Path $PSScriptRoot '../../src/DeskControl/bin/Release/net8.0-windows10.0.19041.0/desk-control.exe')).FullName
$arguments = @('mcp','add','--scope','local','--transport','stdio','desk-control','--',$exe,'--project',$root)
if ($ObserveOnly) { $arguments += '--observe-only' }
if (!$Apply) {
    [pscustomobject]@{ workingDirectory = $root; command = 'claude'; arguments = $arguments } | ConvertTo-Json
    return
}
Push-Location -LiteralPath $root
try {
    & claude @arguments
    if ($LASTEXITCODE -ne 0) { throw "Local registration failed ($LASTEXITCODE)." }
} finally {
    Pop-Location
}
