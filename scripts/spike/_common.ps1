# Shared helpers for scripts/spike/*.ps1 (dot-sourced). Runs on local workstation and on build-host (Windows PowerShell 5.1).
$script:LogFile = $null
$script:RemoteRoot = 'G:\computer-use-ci'

function Start-Log([string]$Name, [string]$Dir) {
    New-Item -ItemType Directory -Force -Path $Dir | Out-Null
    $script:LogFile = Join-Path $Dir ('{0}-{1}.log' -f $Name, (Get-Date -Format 'yyyyMMdd-HHmmss'))
}

function Write-Log([string]$Msg) {
    $line = '{0} {1}' -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $Msg
    Write-Host $line
    if ($script:LogFile) { Add-Content -Path $script:LogFile -Value $line }
}

function Get-RepoTmp {
    # <main repo>\.tmp\s0 (git-ignored); resolves through worktrees via the common git dir.
    $common = (& git -C $PSScriptRoot rev-parse --path-format=absolute --git-common-dir) 2>$null
    $root = if ($common) { Split-Path -Parent $common } else { Split-Path -Parent (Split-Path -Parent $PSScriptRoot) }
    $dir = Join-Path $root '.tmp\s0'
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    $dir
}

# build-host must have >= MinFreeGB free RAM and CPU < MaxCpu% before a heavy step. With -Wait, retry up to WaitMinutes.
function Test-RemoteRoom {
    param([int]$MinFreeGB = 8, [int]$MaxCpu = 50, [switch]$Wait, [int]$WaitMinutes = 30)
    $deadline = (Get-Date).AddMinutes($WaitMinutes)
    while ($true) {
        $freeGB = [math]::Round((Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory / 1MB, 1)
        $samples = 1..3 | ForEach-Object { Start-Sleep -Seconds 2; (Get-CimInstance Win32_Processor | Measure-Object LoadPercentage -Average).Average }
        $cpu = [math]::Round(($samples | Measure-Object -Average).Average, 0)
        $ok = ($freeGB -ge $MinFreeGB) -and ($cpu -lt $MaxCpu)
        Write-Log ("room check: free RAM {0} GB (need >= {1}), CPU {2}% (need < {3}) -> {4}" -f $freeGB, $MinFreeGB, $cpu, $MaxCpu, $(if ($ok) { 'OK' } else { 'BUSY' }))
        if ($ok) { return }
        if (-not $Wait) { Write-Log 'BUSY (dry run: not waiting)'; return }
        if ((Get-Date) -gt $deadline) { throw "build-host stayed busy for $WaitMinutes minutes" }
        Start-Sleep -Seconds 60
    }
}

# From local workstation: copy scripts/spike/*.ps1 to build-host and run one of them there. Returns the remote exit code.
function Invoke-OnBuildHost([string]$ScriptName, [string]$ArgLine) {
    $sshOpt = @('-o', 'LogLevel=ERROR', '-o', 'ServerAliveInterval=30')
    & ssh @sshOpt build-host "New-Item -ItemType Directory -Force '$($script:RemoteRoot)\scripts' | Out-Null" | Out-Host
    $files = (Get-ChildItem -Path $PSScriptRoot -Filter '*.ps1').FullName
    & scp -q @sshOpt @files "build-host:G:/computer-use-ci/scripts/"
    if ($LASTEXITCODE -ne 0) { throw 'scp to build-host failed' }
    & ssh @sshOpt build-host "& '$($script:RemoteRoot)\scripts\$ScriptName' $ArgLine" | Out-Host
    $LASTEXITCODE
}

# One literal VM name only: no wildcards, separators or dots, so it can never address a path outside the spike root.
function Assert-SpikeVmName([string]$Name) {
    if ($Name -cnotmatch '^cu-spike-[A-Za-z0-9-]+$') { throw "VmName must match ^cu-spike-[A-Za-z0-9-]+`$ (got '$Name')" }
}

# Throws unless Path resolves to a location strictly inside Root.
function Assert-InsideRoot([string]$Path, [string]$Root) {
    $full = [IO.Path]::GetFullPath($Path)
    $base = [IO.Path]::GetFullPath($Root).TrimEnd('\') + '\'
    if (-not $full.StartsWith($base, [StringComparison]::OrdinalIgnoreCase)) { throw "refusing path outside ${base}: $full" }
}
