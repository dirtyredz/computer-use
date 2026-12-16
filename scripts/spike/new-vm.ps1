<#
.SYNOPSIS
  Create the throwaway S0 Windows guest (Hyper-V on build-host) that local workstation can RDP into.
.DESCRIPTION
  Run from anywhere. On local workstation it copies scripts/spike to build-host and runs itself there over ssh, then
  copies the credential file back to <repo>\.tmp\s0\vm-cred.txt (git-ignored). Default is -DryRun
  (read-only); -Apply does the work. Steps are idempotent, so a dropped ssh session can be re-run.
  Everything lives in G:\computer-use-ci\ and Hyper-V objects named cu-spike-*. Ends OK or FAILED.
.PARAMETER Apply
  Do the work. Without it the script only reports what it would do.
.PARAMETER DryRun
  Explicit read-only mode (the default).
#>
[CmdletBinding()]
param(
    [switch]$Apply,
    [switch]$DryRun,
    [string]$VmName = 'cu-spike-win',
    [ValidateRange(1, 3)][int]$MemGB = 3,
    [int]$Cpu = 2,
    [int]$DiskGB = 40
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '_common.ps1')
if ($Apply -and $DryRun) { throw 'Use either -Apply or -DryRun.' }
if ($VmName -notlike 'cu-spike-*') { throw 'VmName must start with cu-spike-' }
$mode = if ($Apply) { 'APPLY' } else { 'DRY-RUN' }
$argLine = "$(if ($Apply) { '-Apply ' })-VmName $VmName -MemGB $MemGB -Cpu $Cpu -DiskGB $DiskGB"

if ($env:COMPUTERNAME -ne 'build-host') {
    $tmp = Get-RepoTmp
    Start-Log 'new-vm' (Join-Path $tmp 'logs')
    try {
        Write-Log "new-vm ($mode) via ssh build-host"
        $rc = Invoke-OnBuildHost 'new-vm.ps1' $argLine
        if ($rc -ne 0) { throw "remote script exited $rc" }
        if ($Apply) {
            & scp -q -o LogLevel=ERROR "build-host:G:/computer-use-ci/vm-cred.txt" (Join-Path $tmp 'vm-cred.txt')
            if ($LASTEXITCODE -ne 0) { throw 'could not fetch vm-cred.txt' }
            Write-Log "credentials: $(Join-Path $tmp 'vm-cred.txt')"
        }
        Write-Log 'OK'; exit 0
    } catch { Write-Log "FAILED: $_"; exit 1 }
}

# ---- build-host side ----
$root = $script:RemoteRoot
$isoUrl = 'https://go.microsoft.com/fwlink/p/?LinkID=2208844&clcid=0x409&culture=en-us&country=US' # Microsoft Evaluation Center, Windows 10 Enterprise 22H2 x64 en-US
$isoPath = "$root\iso\win10-ent-eval.iso"
$unattendIso = "$root\iso\cu-spike-unattend.iso"
$vmDir = "$root\vm"
$credFile = "$root\vm-cred.txt"
$user = 'cuspike'

function New-Password {
    $rng = New-Object Security.Cryptography.RNGCryptoServiceProvider
    $sets = 'ABCDEFGHJKLMNPQRSTUVWXYZ', 'abcdefghijkmnpqrstuvwxyz', '23456789'
    $chars = foreach ($i in 0..17) {
        $b = New-Object byte[] 4; $rng.GetBytes($b)
        $s = $sets[$i % 3]; $s[[BitConverter]::ToUInt32($b, 0) % $s.Length]
    }
    -join $chars
}

function Get-Cred {
    if (Test-Path $credFile) {
        $h = @{}; Get-Content $credFile | ForEach-Object { if ($_ -match '^(\w+)=(.*)$') { $h[$Matches[1]] = $Matches[2] } }
        return $h
    }
    @{ user = $user; password = (New-Password) }
}

function Save-Cred($h) {
    "user=$($h.user)", "password=$($h.password)", "guest_ip=$($h.guest_ip)", "vm=$VmName" | Set-Content -Path $credFile -Encoding ascii
}

function New-UnattendXml([string]$pw) {
    $ns = 'xmlns:wcm="http://schemas.microsoft.com/WMIConfig/2002/State" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance"'
    $id = 'processorArchitecture="amd64" publicKeyToken="31bf3856ad364e35" language="neutral" versionScope="nonSxS"'
    $cmds = @(
        'reg add "HKLM\SYSTEM\CurrentControlSet\Control\Terminal Server" /v fDenyTSConnections /t REG_DWORD /d 0 /f',
        'netsh advfirewall firewall set rule group="remote desktop" new enable=Yes',
        'powercfg /change monitor-timeout-ac 0',
        'powercfg /change standby-timeout-ac 0',
        'powercfg /hibernate off'
    )
    $flc = ''; $n = 1
    foreach ($c in $cmds) { $flc += "<SynchronousCommand wcm:action=`"add`"><Order>$n</Order><CommandLine>$([Security.SecurityElement]::Escape($c))</CommandLine></SynchronousCommand>"; $n++ }
@"
<?xml version="1.0" encoding="utf-8"?>
<unattend xmlns="urn:schemas-microsoft-com:unattend">
 <settings pass="windowsPE">
  <component name="Microsoft-Windows-International-Core-WinPE" $id $ns>
   <SetupUILanguage><UILanguage>en-US</UILanguage></SetupUILanguage>
   <InputLocale>en-US</InputLocale><SystemLocale>en-US</SystemLocale><UILanguage>en-US</UILanguage><UserLocale>en-US</UserLocale>
  </component>
  <component name="Microsoft-Windows-Setup" $id $ns>
   <DiskConfiguration><Disk wcm:action="add"><DiskID>0</DiskID><WillWipeDisk>true</WillWipeDisk>
    <CreatePartitions>
     <CreatePartition wcm:action="add"><Order>1</Order><Type>EFI</Type><Size>100</Size></CreatePartition>
     <CreatePartition wcm:action="add"><Order>2</Order><Type>MSR</Type><Size>16</Size></CreatePartition>
     <CreatePartition wcm:action="add"><Order>3</Order><Type>Primary</Type><Extend>true</Extend></CreatePartition>
    </CreatePartitions>
    <ModifyPartitions>
     <ModifyPartition wcm:action="add"><Order>1</Order><PartitionID>1</PartitionID><Format>FAT32</Format><Label>System</Label></ModifyPartition>
     <ModifyPartition wcm:action="add"><Order>2</Order><PartitionID>2</PartitionID></ModifyPartition>
     <ModifyPartition wcm:action="add"><Order>3</Order><PartitionID>3</PartitionID><Format>NTFS</Format><Label>Windows</Label><Letter>C</Letter></ModifyPartition>
    </ModifyPartitions></Disk></DiskConfiguration>
   <ImageInstall><OSImage><InstallTo><DiskID>0</DiskID><PartitionID>3</PartitionID></InstallTo>
    <InstallFrom><MetaData wcm:action="add"><Key>/IMAGE/INDEX</Key><Value>1</Value></MetaData></InstallFrom></OSImage></ImageInstall>
   <UserData><AcceptEula>true</AcceptEula></UserData>
  </component>
 </settings>
 <settings pass="specialize">
  <component name="Microsoft-Windows-Shell-Setup" $id $ns><ComputerName>CU-SPIKE</ComputerName></component>
 </settings>
 <settings pass="oobeSystem">
  <component name="Microsoft-Windows-International-Core" $id $ns>
   <InputLocale>en-US</InputLocale><SystemLocale>en-US</SystemLocale><UILanguage>en-US</UILanguage><UserLocale>en-US</UserLocale>
  </component>
  <component name="Microsoft-Windows-Shell-Setup" $id $ns>
   <OOBE><HideEULAPage>true</HideEULAPage><HideOnlineAccountScreens>true</HideOnlineAccountScreens><HideWirelessSetupInOOBE>true</HideWirelessSetupInOOBE><ProtectYourPC>3</ProtectYourPC><SkipMachineOOBE>true</SkipMachineOOBE><SkipUserOOBE>true</SkipUserOOBE></OOBE>
   <UserAccounts><LocalAccounts><LocalAccount wcm:action="add"><Name>$user</Name><Group>Administrators</Group><Password><Value>$pw</Value><PlainText>true</PlainText></Password></LocalAccount></LocalAccounts></UserAccounts>
   <AutoLogon><Enabled>true</Enabled><LogonCount>5</LogonCount><Username>$user</Username><Password><Value>$pw</Value><PlainText>true</PlainText></Password></AutoLogon>
   <FirstLogonCommands>$flc</FirstLogonCommands>
  </component>
 </settings>
</unattend>
"@
}

function New-UnattendIso([string]$pw) {
    Add-Type -TypeDefinition @'
using System; using System.IO; using System.Runtime.InteropServices; using System.Runtime.InteropServices.ComTypes;
public static class CuIsoWriter {
  public static void Write(string path, object comStream) {
    IStream s = (IStream)comStream; System.Runtime.InteropServices.ComTypes.STATSTG st; s.Stat(out st, 1);
    long left = st.cbSize; byte[] buf = new byte[1048576]; IntPtr p = Marshal.AllocHGlobal(4);
    using (var fs = File.Create(path)) { while (left > 0) { int n = (int)Math.Min(left, (long)buf.Length); s.Read(buf, n, p); int r = Marshal.ReadInt32(p); if (r == 0) break; fs.Write(buf, 0, r); left -= r; } }
  }
}
'@
    $stage = "$root\unattend-stage"
    New-Item -ItemType Directory -Force $stage | Out-Null
    Set-Content -Path "$stage\autounattend.xml" -Value (New-UnattendXml $pw) -Encoding utf8
    $img = New-Object -ComObject IMAPI2FS.MsftFileSystemImage
    $img.FileSystemsToCreate = 3
    $img.VolumeName = 'CUUNATTEND'
    $img.Root.AddTree($stage, $false)
    [CuIsoWriter]::Write($unattendIso, $img.CreateResultImage().ImageStream)
    Remove-Item -Recurse -Force $stage
}

function Send-BootKeys($vm) {
    # The Windows DVD asks "Press any key to boot from CD": tap space for ~50 s at power-on.
    $cs = Get-CimInstance -Namespace root\virtualization\v2 -ClassName Msvm_ComputerSystem -Filter "Name='$($vm.Id)'"
    $kb = Get-CimAssociatedInstance -InputObject $cs -ResultClassName Msvm_Keyboard
    1..25 | ForEach-Object { Invoke-CimMethod -InputObject $kb -MethodName TypeKey -Arguments @{ keyCode = [uint32]0x20 } | Out-Null; Start-Sleep -Seconds 2 }
}

function Get-GuestIp([string]$name) {
    (Get-VMNetworkAdapter -VMName $name).IPAddresses | Where-Object { $_ -match '^\d+\.\d+\.\d+\.\d+$' -and $_ -notlike '169.254.*' } | Select-Object -First 1
}

function Test-Tcp([string]$ip, [int]$port) {
    $c = New-Object Net.Sockets.TcpClient
    try { $a = $c.BeginConnect($ip, $port, $null, $null); $a.AsyncWaitHandle.WaitOne(3000) -and $c.Connected } catch { $false } finally { $c.Close() }
}

Start-Log 'new-vm' "$root\logs"
try {
    Write-Log "new-vm ($mode) on build-host: vm=$VmName mem=${MemGB}GB cpu=$Cpu disk=${DiskGB}GB"
    New-Item -ItemType Directory -Force "$root\iso", $vmDir | Out-Null
    if (-not (Test-Path "$root\README.txt")) {
        Set-Content "$root\README.txt" "computer-use S0 spike (throwaway). Hyper-V VM '$VmName', files here only. Created by scripts/spike/new-vm.ps1, removed by remove-vm.ps1. Contact: computer-use project."
    }
    $existing = Get-VM -Name $VmName -ErrorAction SilentlyContinue

    Write-Log 'step 1: room check before heavy work'
    Test-RemoteRoom -Wait:$Apply

    Write-Log "step 2: Windows 10 Enterprise evaluation ISO -> $isoPath"
    $haveIso = (Test-Path $isoPath) -and ((Get-Item $isoPath).Length -gt 5GB)
    if ($haveIso) { Write-Log 'ISO already present' }
    elseif (-not $Apply) { Write-Log 'WOULD download ISO (~5.5 GB, Microsoft Evaluation Center) with curl.exe at BelowNormal' }
    else {
        $p = Start-Process curl.exe -ArgumentList '-L', '-C', '-', '--retry', '5', '-o', $isoPath, $isoUrl -PassThru -WindowStyle Hidden
        $p.PriorityClass = 'BelowNormal'
        while (-not $p.HasExited) { Start-Sleep -Seconds 30; Write-Log ("downloading: {0:N0} MB" -f ((Get-Item $isoPath -ErrorAction SilentlyContinue).Length / 1MB)) }
        if ($p.ExitCode -ne 0 -or (Get-Item $isoPath).Length -lt 5GB) { throw "ISO download failed (curl exit $($p.ExitCode))" }
    }

    Write-Log 'step 3: local test account + unattend ISO'
    $cred = Get-Cred
    if (Test-Path $unattendIso) { Write-Log 'unattend ISO already present' }
    elseif (-not $Apply) { Write-Log "WOULD generate password for local account '$user' and build $unattendIso" }
    else { New-UnattendIso $cred.password; Save-Cred $cred; Write-Log "unattend ISO built; credentials saved to $credFile" }

    Write-Log "step 4: Hyper-V VM $VmName (gen 2, $Cpu vCPU, $MemGB GB static, $DiskGB GB dynamic disk, Default Switch)"
    if ($existing) { Write-Log "VM exists (state $($existing.State)); not recreating" }
    elseif (-not $Apply) { Write-Log 'WOULD create and start the VM, tap space at the boot prompt, wait for RDP' }
    else {
        Test-RemoteRoom -Wait
        $vm = New-VM -Name $VmName -Generation 2 -MemoryStartupBytes ($MemGB * 1GB) -Path $vmDir `
            -NewVHDPath "$vmDir\$VmName\$VmName.vhdx" -NewVHDSizeBytes ($DiskGB * 1GB) -SwitchName 'Default Switch'
        Set-VM -VM $vm -CheckpointType Disabled -AutomaticStartAction Nothing -AutomaticStopAction ShutDown
        Set-VMMemory -VM $vm -DynamicMemoryEnabled $false
        Set-VMProcessor -VM $vm -Count $Cpu -Maximum 70
        Add-VMDvdDrive -VM $vm -Path $isoPath
        Add-VMDvdDrive -VM $vm -Path $unattendIso
        Set-VMFirmware -VM $vm -FirstBootDevice (Get-VMDvdDrive -VM $vm | Where-Object Path -eq $isoPath)
        Start-VM -VM $vm
        Write-Log 'VM started; tapping space for the boot prompt'
        Send-BootKeys $vm
        Get-CimInstance Win32_Process -Filter "Name='vmwp.exe'" | Where-Object { $_.CommandLine -match $vm.Id } |
            ForEach-Object { try { (Get-Process -Id $_.ProcessId).PriorityClass = 'BelowNormal' } catch { Write-Log "warn: vmwp priority: $_" } }
    }

    if ($Apply) {
        Write-Log 'step 5: waiting for guest install, IP and RDP (up to 75 min)'
        $deadline = (Get-Date).AddMinutes(75); $ip = $null; $n = 0
        while ((Get-Date) -lt $deadline) {
            $ip = Get-GuestIp $VmName
            if ($ip -and (Test-Tcp $ip 3389)) { break }
            if ($n++ % 4 -eq 0) { $v = Get-VM $VmName; Write-Log "waiting: state=$($v.State) heartbeat=$($v.Heartbeat) ip=$ip cpu=$($v.CPUUsage)%" }
            Start-Sleep -Seconds 30
        }
        if (-not ($ip -and (Test-Tcp $ip 3389))) { throw 'guest did not open RDP within 75 minutes' }
        $cred = Get-Cred; $cred.guest_ip = $ip; Save-Cred $cred
        Get-VMDvdDrive -VMName $VmName | ForEach-Object { Set-VMDvdDrive -VMName $VmName -ControllerNumber $_.ControllerNumber -ControllerLocation $_.ControllerLocation -Path $null }
        Write-Log "RDP is up at ${ip}:3389 (user $($cred.user)); install media ejected"
        try {
            $sec = ConvertTo-SecureString $cred.password -AsPlainText -Force
            $r = Invoke-Command -VMName $VmName -Credential (New-Object Management.Automation.PSCredential($cred.user, $sec)) -ScriptBlock {
                (Get-CimInstance Win32_OperatingSystem).Caption + ' build ' + [Environment]::OSVersion.Version + '; calc=' + (Test-Path "$env:windir\System32\calc.exe") + '; notepad=' + (Test-Path "$env:windir\System32\notepad.exe")
            }
            Write-Log "guest check: $r"
        } catch { Write-Log "warn: PowerShell Direct check skipped: $_" }
    }
    Write-Log 'OK'; exit 0
} catch { Write-Log "FAILED: $_"; exit 1 }
