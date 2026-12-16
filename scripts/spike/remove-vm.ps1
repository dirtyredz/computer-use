<#
.SYNOPSIS
  Remove the throwaway S0 guest VM from build-host and clean up its files.
.DESCRIPTION
  Run from anywhere (runs on build-host over ssh when started elsewhere). Default is -DryRun (read-only);
  -Apply deletes. Only touches the Hyper-V VM named cu-spike-* and files under G:\computer-use-ci\
  (vm\<name>, plus the unattend ISO and vm-cred.txt once no cu-spike VM remains). The 5.5 GB eval ISO is kept unless -RemoveIso. Also deletes the
  local copy of the credentials on local workstation. Ends OK or FAILED.
.PARAMETER Apply
  Do the deletion.
.PARAMETER DryRun
  Explicit read-only mode (the default).
.PARAMETER RemoveIso
  Also delete the downloaded Windows evaluation ISO.
#>
[CmdletBinding()]
param(
    [switch]$Apply,
    [switch]$DryRun,
    [switch]$RemoveIso,
    [string]$VmName = 'cu-spike-win'
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
if ($Apply -and $DryRun) { throw 'Use either -Apply or -DryRun.' }
Assert-SpikeVmName $VmName
$mode = if ($Apply) { 'APPLY' } else { 'DRY-RUN' }
$argLine = "$(if ($Apply) { '-Apply ' })$(if ($RemoveIso) { '-RemoveIso ' })-VmName $VmName"

if ($env:COMPUTERNAME -ne 'build-host') {
    $tmp = Get-RepoTmp
    Start-Log 'remove-vm' (Join-Path $tmp 'logs')
    try {
        Write-Log "remove-vm ($mode) via ssh build-host"
        $rc = Invoke-OnBuildHost 'remove-vm.ps1' $argLine
        if ($rc -ne 0) { throw "remote script exited $rc" }
        $local = Join-Path $tmp 'vm-cred.txt'
        $remoteCredLeft = (& ssh -o LogLevel=ERROR build-host "Test-Path G:\computer-use-ci\vm-cred.txt") -eq 'True'
        if ((Test-Path $local) -and ($Apply) -and -not $remoteCredLeft) { Remove-Item $local -Force; Write-Log "deleted $local" }
        elseif ((Test-Path $local) -and -not $Apply) { Write-Log "WOULD delete $local if no cu-spike VM remains" }
        Write-Log 'OK'; exit 0
    } catch { Write-Log "FAILED: $_"; exit 1 }
}

$root = $script:RemoteRoot
Start-Log 'remove-vm' "$root\logs"
try {
    Write-Log "remove-vm ($mode) on build-host: vm=$VmName"
    $vm = Get-VM -Name $VmName -ErrorAction SilentlyContinue
    if ($vm) {
        Write-Log "VM $VmName state $($vm.State)"
        if ($Apply) {
            if ($vm.State -ne 'Off') { Stop-VM -Name $VmName -TurnOff -Force }
            Remove-VM -Name $VmName -Force
            Write-Log "VM $VmName removed"
        } else { Write-Log "WOULD stop and remove VM $VmName" }
    } else { Write-Log "no VM named $VmName" }

    $targets = @("$root\vm\$VmName")
    $others = @(Get-VM -Name 'cu-spike-*' -ErrorAction SilentlyContinue | Where-Object Name -ne $VmName)
    if ($others.Count -eq 0) { $targets += "$root\iso\cu-spike-unattend.iso", "$root\unattend-stage", "$root\vm-cred.txt" }
    else { Write-Log "other cu-spike VMs remain ($($others.Name -join ', ')); keeping shared unattend ISO and credentials" }
    if ($RemoveIso) { $targets += "$root\iso\win10-ent-eval.iso" }
    foreach ($t in $targets) {
        Assert-InsideRoot $t $root
        if (-not (Test-Path -LiteralPath $t)) { continue }
        if ($Apply) { Remove-Item -Recurse -Force -LiteralPath $t; Write-Log "deleted $t" } else { Write-Log "WOULD delete $t" }
    }
    Write-Log 'OK'; exit 0
} catch { Write-Log "FAILED: $_"; exit 1 }
