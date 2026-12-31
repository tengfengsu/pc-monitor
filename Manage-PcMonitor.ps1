param(
    [ValidateSet("Deploy", "Build", "Start", "Stop", "Status")]
    [string]$Action = "Status",
    [string]$RuntimeRoot = ""
)

$ErrorActionPreference = "Stop"
$ToolDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$SrcCs = Join-Path $ToolDir "PcMonAgent.cs"
$SrcHtml = Join-Path $ToolDir "dashboard.html"
$SrcCfg = Join-Path $ToolDir "config.json"
$SrcCmd = Join-Path $ToolDir "pcmon.cmd"
$TaskName = "PcMonAgent"
$RegHomeKey = "HKCU:\Software\PcMonitor"
$AppPathsKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\App Paths\pcmon.exe"
$AumidKey = "HKCU:\Software\Classes\AppUserModelId\PcMonitor"

function Normalize-FullPath {
    param([string]$RawPath)
    if ([string]::IsNullOrWhiteSpace($RawPath)) { return "" }
    $full = [System.IO.Path]::GetFullPath($RawPath.Trim())
    if ($full.Length -gt 3) {
        return $full.TrimEnd('\', '/')
    }
    return $full
}

function Resolve-RuntimeRoot {
    param([string]$ExplicitRoot)
    if (-not [string]::IsNullOrWhiteSpace($ExplicitRoot)) {
        return (Normalize-FullPath $ExplicitRoot)
    }
    if (-not [string]::IsNullOrWhiteSpace($env:PCMON_HOME)) {
        return (Normalize-FullPath $env:PCMON_HOME)
    }
    try {
        $regVal = (Get-ItemProperty -Path $RegHomeKey -Name "RuntimeRoot" -ErrorAction SilentlyContinue).RuntimeRoot
        if (-not [string]::IsNullOrWhiteSpace($regVal)) {
            $normReg = Normalize-FullPath $regVal
            if (Test-Path -LiteralPath $normReg) { return $normReg }
        }
    } catch {}
    try {
        $task = Get-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue
        if ($task -and $task.Actions -and $task.Actions.Count -gt 0) {
            $wd = $task.Actions[0].WorkingDirectory
            if (-not [string]::IsNullOrWhiteSpace($wd)) {
                $normWd = Normalize-FullPath $wd
                if (Test-Path -LiteralPath $normWd) { return $normWd }
            }
        }
    } catch {}
    return (Normalize-FullPath (Join-Path $env:LOCALAPPDATA "PcMonitor"))
}

function Get-ActivePort {
    param([string]$RootPath)
    $portFile = Join-Path $RootPath "state\port.txt"
    if (Test-Path -LiteralPath $portFile) {
        $raw = (Get-Content -LiteralPath $portFile -ErrorAction SilentlyContinue | Select-Object -First 1)
        $parsed = 0
        if ($raw -and [int]::TryParse($raw.Trim(), [ref]$parsed) -and $parsed -ge 1024 -and $parsed -le 65535) {
            return $parsed
        }
    }
    $cfgPath = Join-Path $RootPath "config.json"
    if (Test-Path -LiteralPath $cfgPath) {
        try {
            $cfg = Get-Content -LiteralPath $cfgPath -Raw -Encoding UTF8 | ConvertFrom-Json
            if ($cfg.Port -and [int]$cfg.Port -ge 1024 -and [int]$cfg.Port -le 65535) {
                return [int]$cfg.Port
            }
        } catch {}
    }
    return 18962
}

$RuntimeRoot = Resolve-RuntimeRoot -ExplicitRoot $RuntimeRoot
$BinDir = Join-Path $RuntimeRoot "bin"
$ExePath = Join-Path $BinDir "PcMonAgent.exe"
$LocalBinDir = Join-Path $env:USERPROFILE ".local\bin"
$LocalBinCmd = Join-Path $LocalBinDir "pcmon.cmd"

function Stop-AgentProcess {
    param([switch]$IncludeRegisteredTaskExe)
    $targetExes = New-Object 'System.Collections.Generic.HashSet[string]' ([System.StringComparer]::OrdinalIgnoreCase)
    [void]$targetExes.Add((Normalize-FullPath $ExePath))

    try {
        $task = Get-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue
        if ($task -and $task.Actions -and $task.Actions.Count -gt 0) {
            $taskExe = $task.Actions[0].Execute
            if (-not [string]::IsNullOrWhiteSpace($taskExe)) {
                $normTaskExe = Normalize-FullPath ($taskExe.Trim('"'))
                if ($IncludeRegisteredTaskExe -or $targetExes.Contains($normTaskExe)) {
                    [void]$targetExes.Add($normTaskExe)
                    Stop-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue
                }
            }
        }
    } catch {}

    $cimProcs = @()
    try {
        $cimProcs = @(Get-CimInstance Win32_Process -Filter "Name = 'PcMonAgent.exe'" -ErrorAction SilentlyContinue)
    } catch {}

    $stoppedPids = New-Object 'System.Collections.Generic.List[int]'
    foreach ($cp in $cimProcs) {
        $procExe = if ($cp.ExecutablePath) { Normalize-FullPath $cp.ExecutablePath } else { "" }
        if ([string]::IsNullOrWhiteSpace($procExe) -or $targetExes.Contains($procExe)) {
            Stop-Process -Id ([int]$cp.ProcessId) -Force -ErrorAction SilentlyContinue
            [void]$stoppedPids.Add([int]$cp.ProcessId)
        }
    }
    if ($cimProcs.Count -eq 0) {
        Get-Process -Name "PcMonAgent" -ErrorAction SilentlyContinue | ForEach-Object {
            $pPath = ""
            try { $pPath = Normalize-FullPath $_.Path } catch {}
            if ([string]::IsNullOrWhiteSpace($pPath) -or $targetExes.Contains($pPath)) {
                Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue
                [void]$stoppedPids.Add($_.Id)
            }
        }
    }
    if ($stoppedPids.Count -gt 0) {
        Wait-Process -Id $stoppedPids.ToArray() -Timeout 5 -ErrorAction SilentlyContinue
        Start-Sleep -Milliseconds 250
    }
}

function Invoke-AgentBuild {
    New-Item -ItemType Directory -Path $BinDir -Force | Out-Null
    $csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    if (-not (Test-Path -LiteralPath $csc)) { throw "未找到内置编译器: $csc" }

    & $csc /nologo /optimize+ /platform:x64 /target:winexe `
        /out:$ExePath `
        /r:"System.Web.Extensions.dll" `
        /r:"System.Management.dll" `
        /r:"System.Core.dll" `
        /r:"System.Windows.Forms.dll" `
        /r:"System.Drawing.dll" `
        /r:"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Runtime.dll" `
        /r:"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Runtime.WindowsRuntime.dll" `
        /r:"C:\Windows\System32\WinMetadata\Windows.UI.winmd" `
        /r:"C:\Windows\System32\WinMetadata\Windows.Data.winmd" `
        $SrcCs
    if ($LASTEXITCODE -ne 0) { throw "PcMonAgent.cs 编译失败 (ExitCode=$LASTEXITCODE)" }
}

function Sync-StartMenuShortcut {
    $programsDir = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs"
    New-Item -ItemType Directory -Path $programsDir -Force | Out-Null
    $lnkPath = Join-Path $programsDir "PcMonitor.lnk"

    New-Item -Path $AumidKey -Force | Out-Null
    Set-ItemProperty -Path $AumidKey -Name "DisplayName" -Value "PcMonitor"

    $p = Start-Process -FilePath $ExePath -ArgumentList ("--register-shortcut `"{0}`"" -f $lnkPath) -PassThru -Wait -WindowStyle Hidden
    if ($p.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $lnkPath)) {
        throw "创建带 AppUserModelID 的开始菜单快捷方式失败 (ExitCode=$($p.ExitCode))"
    }
}

function Sync-AssetsAndRegistrations {
    New-Item -ItemType Directory -Path $RuntimeRoot -Force | Out-Null
    Set-Content -LiteralPath (Join-Path $RuntimeRoot ".pcmon-runtime") -Value "PcMonitorRuntime=1" -Encoding ASCII
    Copy-Item -LiteralPath $SrcHtml -Destination (Join-Path $RuntimeRoot "dashboard.html") -Force
    $dstCfg = Join-Path $RuntimeRoot "config.json"
    if (-not (Test-Path -LiteralPath $dstCfg)) {
        Copy-Item -LiteralPath $SrcCfg -Destination $dstCfg -Force
    }
    Copy-Item -LiteralPath $SrcCmd -Destination (Join-Path $BinDir "pcmon.cmd") -Force
    if (Test-Path -LiteralPath $LocalBinDir) {
        Copy-Item -LiteralPath $SrcCmd -Destination $LocalBinCmd -Force
    }

    New-Item -Path $RegHomeKey -Force | Out-Null
    Set-ItemProperty -Path $RegHomeKey -Name "RuntimeRoot" -Value $RuntimeRoot

    New-Item -Path $AppPathsKey -Force | Out-Null
    Set-ItemProperty -Path $AppPathsKey -Name "(Default)" -Value $ExePath
    Set-ItemProperty -Path $AppPathsKey -Name "Path" -Value $BinDir

    $protoKey = "HKCU:\Software\Classes\pcmon"
    $cmdKey = "HKCU:\Software\Classes\pcmon\shell\open\command"
    New-Item -Path $cmdKey -Force | Out-Null
    Set-ItemProperty -Path $protoKey -Name "(Default)" -Value "URL:PC Monitor Protocol"
    Set-ItemProperty -Path $protoKey -Name "URL Protocol" -Value ""
    Set-ItemProperty -Path $cmdKey -Name "(Default)" -Value ("`"{0}`" --uri `"%1`"" -f $ExePath)

    Sync-StartMenuShortcut

    $act = New-ScheduledTaskAction -Execute $ExePath -Argument "--daemon" -WorkingDirectory $RuntimeRoot
    $trg = New-ScheduledTaskTrigger -AtLogOn -User $env:USERNAME
    $set = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit ([TimeSpan]::Zero) -MultipleInstances IgnoreNew
    Register-ScheduledTask -TaskName $TaskName -Action $act -Trigger $trg -Settings $set -Description "PcMonitor Native Low-Overhead System Health Monitor" -Force | Out-Null
}

switch ($Action) {
    "Stop" {
        Stop-AgentProcess
        Write-Host "PcMonAgent 已停止。"
    }
    "Build" {
        Stop-AgentProcess
        Invoke-AgentBuild
        Copy-Item -LiteralPath $SrcHtml -Destination (Join-Path $RuntimeRoot "dashboard.html") -Force
        Copy-Item -LiteralPath $SrcCmd -Destination (Join-Path $BinDir "pcmon.cmd") -Force
        if (Test-Path -LiteralPath $LocalBinDir) {
            Copy-Item -LiteralPath $SrcCmd -Destination $LocalBinCmd -Force
        }
        Write-Host "编译并同步看板模板完成: $ExePath"
    }
    "Deploy" {
        Stop-AgentProcess -IncludeRegisteredTaskExe
        Invoke-AgentBuild
        Sync-AssetsAndRegistrations
        Start-ScheduledTask -TaskName $TaskName
        Start-Sleep -Milliseconds 1500
        & $MyInvocation.MyCommand.Path -Action Status -RuntimeRoot $RuntimeRoot
    }
    "Start" {
        Start-ScheduledTask -TaskName $TaskName
        Start-Sleep -Milliseconds 1200
        & $MyInvocation.MyCommand.Path -Action Status -RuntimeRoot $RuntimeRoot
    }
    "Status" {
        $p = $null
        try {
            $normExe = Normalize-FullPath $ExePath
            $matchCim = Get-CimInstance Win32_Process -Filter "Name = 'PcMonAgent.exe'" -ErrorAction SilentlyContinue |
                Where-Object { [string]::IsNullOrWhiteSpace($_.ExecutablePath) -or [string]::Equals((Normalize-FullPath $_.ExecutablePath), $normExe, [System.StringComparison]::OrdinalIgnoreCase) } |
                Select-Object -First 1
            if ($matchCim) {
                $p = Get-Process -Id ([int]$matchCim.ProcessId) -ErrorAction SilentlyContinue
            }
        } catch {}
        if (-not $p) {
            $p = Get-Process -Name "PcMonAgent" -ErrorAction SilentlyContinue | Select-Object -First 1
        }
        if (-not $p) {
            Write-Host "PcMonAgent 当前未运行。RuntimeRoot=$RuntimeRoot"
            exit 1
        }
        $perf = Get-CimInstance Win32_PerfFormattedData_PerfProc_Process -Filter "IDProcess = $($p.Id)" -ErrorAction SilentlyContinue
        $privMb = if ($perf) { [math]::Round($perf.WorkingSetPrivate / 1MB, 2) } else { -1 }
        $port = Get-ActivePort -RootPath $RuntimeRoot
        $ping = $false
        try { $ping = (Invoke-RestMethod -Uri ("http://127.0.0.1:{0}/api/ping" -f $port) -TimeoutSec 2).ok } catch {}
        Write-Host ("PcMonAgent 运行中 | PID={0} | 专用活动工作集={1} MB | 本地看板接口(127.0.0.1:{2})={3} | RuntimeRoot={4}" -f $p.Id, $privMb, $port, $ping, $RuntimeRoot)
    }
}
