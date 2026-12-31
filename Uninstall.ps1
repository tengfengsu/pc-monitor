param(
    [string]$InstallDir = "",
    [switch]$RestoreBaseline,
    [switch]$NoPrompt,
    [switch]$KeepData
)

$ErrorActionPreference = "Stop"

$TaskName = "PcMonAgent"
$RegHomeKey = "HKCU:\Software\PcMonitor"
$AppPathsKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\App Paths\pcmon.exe"
$ProtoKey = "HKCU:\Software\Classes\pcmon"
$AumidKey = "HKCU:\Software\Classes\AppUserModelId\PcMonitor"
$StartMenuLnk = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\PcMonitor.lnk"
$LocalBinCmd = Join-Path $env:USERPROFILE ".local\bin\pcmon.cmd"

function Normalize-FullPath {
    param([string]$RawPath)
    if ([string]::IsNullOrWhiteSpace($RawPath)) { return "" }
    $full = [System.IO.Path]::GetFullPath($RawPath.Trim())
    if ($full.Length -gt 3) {
        return $full.TrimEnd('\', '/')
    }
    return $full
}

function Test-PathEqualOrUnder {
    param([string]$Path, [string]$BaseDir)
    $p = Normalize-FullPath $Path
    $b = Normalize-FullPath $BaseDir
    if ([string]::IsNullOrWhiteSpace($p) -or [string]::IsNullOrWhiteSpace($b)) { return $false }
    return [string]::Equals($p, $b, [System.StringComparison]::OrdinalIgnoreCase) -or
        $p.StartsWith($b + "\", [System.StringComparison]::OrdinalIgnoreCase)
}

function Assert-SafePcMonitorDir {
    param([string]$DirPath)
    $norm = Normalize-FullPath $DirPath
    $root = Normalize-FullPath ([System.IO.Path]::GetPathRoot($norm))
    if ([string]::Equals($norm, $root, [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "拒绝删除盘符根目录: $norm"
    }

    $forbiddenSubtrees = @(
        [Environment]::GetFolderPath([Environment+SpecialFolder]::Windows),
        [Environment]::GetFolderPath([Environment+SpecialFolder]::ProgramFiles),
        [Environment]::GetFolderPath([Environment+SpecialFolder]::ProgramFilesX86)
    )
    foreach ($fb in $forbiddenSubtrees) {
        if (-not [string]::IsNullOrWhiteSpace($fb) -and ((Test-PathEqualOrUnder $norm $fb) -or (Test-PathEqualOrUnder $fb $norm))) {
            throw "拒绝删除系统受保护目录: $norm"
        }
    }

    $forbiddenAncestors = @(
        [Environment]::GetFolderPath([Environment+SpecialFolder]::UserProfile),
        [Environment]::GetFolderPath([Environment+SpecialFolder]::LocalApplicationData),
        [Environment]::GetFolderPath([Environment+SpecialFolder]::ApplicationData),
        [Environment]::GetFolderPath([Environment+SpecialFolder]::CommonApplicationData),
        [Environment]::GetFolderPath([Environment+SpecialFolder]::Desktop),
        [Environment]::GetFolderPath([Environment+SpecialFolder]::MyDocuments)
    )
    foreach ($fa in $forbiddenAncestors) {
        if (-not [string]::IsNullOrWhiteSpace($fa) -and (Test-PathEqualOrUnder $fa $norm)) {
            throw "拒绝删除用户主目录或 AppData 根目录: $norm"
        }
    }

    if (Test-Path -LiteralPath $norm) {
        $hasMarker = (Test-Path -LiteralPath (Join-Path $norm ".pcmon-runtime")) -or
            (Test-Path -LiteralPath (Join-Path $norm "bin\PcMonAgent.exe")) -or
            (Test-Path -LiteralPath (Join-Path $norm "dashboard.html"))
        if (-not $hasMarker) {
            $entries = @(Get-ChildItem -LiteralPath $norm -Force -ErrorAction SilentlyContinue)
            if ($entries.Count -gt 0) {
                throw "目标目录不含 PcMonitor 专属特征（.pcmon-runtime / bin\PcMonAgent.exe / dashboard.html）且非空，已拒绝删除: $norm"
            }
        }
    }
}

$registeredRoot = ""
try {
    $val = (Get-ItemProperty -Path $RegHomeKey -Name "RuntimeRoot" -ErrorAction SilentlyContinue).RuntimeRoot
    if (-not [string]::IsNullOrWhiteSpace($val)) { $registeredRoot = Normalize-FullPath $val }
} catch {}

if ([string]::IsNullOrWhiteSpace($InstallDir)) {
    if (-not [string]::IsNullOrWhiteSpace($env:PCMON_HOME)) {
        $InstallDir = Normalize-FullPath $env:PCMON_HOME
    } elseif (-not [string]::IsNullOrWhiteSpace($registeredRoot) -and (Test-Path -LiteralPath $registeredRoot)) {
        $InstallDir = $registeredRoot
    } else {
        try {
            $task = Get-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue
            if ($task -and $task.Actions -and $task.Actions.Count -gt 0 -and -not [string]::IsNullOrWhiteSpace($task.Actions[0].WorkingDirectory)) {
                $normWd = Normalize-FullPath $task.Actions[0].WorkingDirectory
                if (Test-Path -LiteralPath $normWd) { $InstallDir = $normWd }
            }
        } catch {}
    }
    if ([string]::IsNullOrWhiteSpace($InstallDir)) {
        $InstallDir = Normalize-FullPath (Join-Path $env:LOCALAPPDATA "PcMonitor")
    }
} else {
    $InstallDir = Normalize-FullPath $InstallDir
}

if (-not $KeepData) {
    Assert-SafePcMonitorDir -DirPath $InstallDir
}

$exePath = Normalize-FullPath (Join-Path $InstallDir "bin\PcMonAgent.exe")
$baselinePath = Join-Path $InstallDir "state\tune-baseline.json"
$cliOutPath = Join-Path $InstallDir "state\last-cli.txt"

function Stop-MatchingAgentProcess {
    param([string]$TargetExePath, [string]$TargetRoot)
    try {
        $task = Get-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue
        if ($task -and $task.Actions -and $task.Actions.Count -gt 0) {
            $wd = $task.Actions[0].WorkingDirectory
            if ([string]::IsNullOrWhiteSpace($wd) -or [string]::Equals((Normalize-FullPath $wd), $TargetRoot, [System.StringComparison]::OrdinalIgnoreCase)) {
                Stop-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue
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
        if ([string]::IsNullOrWhiteSpace($procExe) -or [string]::Equals($procExe, $TargetExePath, [System.StringComparison]::OrdinalIgnoreCase)) {
            Stop-Process -Id ([int]$cp.ProcessId) -Force -ErrorAction SilentlyContinue
            [void]$stoppedPids.Add([int]$cp.ProcessId)
        }
    }
    if ($cimProcs.Count -eq 0) {
        Get-Process -Name "PcMonAgent" -ErrorAction SilentlyContinue | ForEach-Object {
            $pPath = ""
            try { $pPath = Normalize-FullPath $_.Path } catch {}
            if ([string]::IsNullOrWhiteSpace($pPath) -or [string]::Equals($pPath, $TargetExePath, [System.StringComparison]::OrdinalIgnoreCase)) {
                Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue
                [void]$stoppedPids.Add($_.Id)
            }
        }
    }
    if ($stoppedPids.Count -gt 0) {
        Wait-Process -Id $stoppedPids.ToArray() -Timeout 5 -ErrorAction SilentlyContinue
        Start-Sleep -Milliseconds 300
    }
}

if (Test-Path -LiteralPath $baselinePath) {
    $shouldRestore = [bool]$RestoreBaseline
    if (-not $shouldRestore -and -not $NoPrompt -and [Environment]::UserInteractive) {
        try {
            $ans = Read-Host "检测到系统性能调优初始快照 ($baselinePath)，卸载前是否先还原？[Y/N]"
            if ($ans -match '^[Yy]') { $shouldRestore = $true }
        } catch {}
    }
    if ($shouldRestore) {
        Stop-MatchingAgentProcess -TargetExePath $exePath -TargetRoot $InstallDir
        if (Test-Path -LiteralPath $cliOutPath) {
            Remove-Item -LiteralPath $cliOutPath -Force -ErrorAction SilentlyContinue
        }
        if (-not (Test-Path -LiteralPath $exePath)) {
            throw "缺少程序文件 $exePath，无法还原系统调优基线，已中止卸载并保留 $baselinePath。"
        }
        Write-Host "正在按初始快照还原系统性能调优设置..."
        $p = Start-Process -FilePath $exePath -ArgumentList "--restore-baseline" -PassThru -Wait -WindowStyle Hidden
        if (Test-Path -LiteralPath $cliOutPath) {
            Get-Content -LiteralPath $cliOutPath -Encoding UTF8 | ForEach-Object { Write-Host $_ }
        }
        if ($p.ExitCode -ne 0) {
            throw "基线快照还原失败 (ExitCode=$($p.ExitCode))，已中止卸载并保留 $baselinePath 与运行目录。"
        }
    }
}

Stop-MatchingAgentProcess -TargetExePath $exePath -TargetRoot $InstallDir

Unregister-ScheduledTask -TaskName $TaskName -Confirm:$false -ErrorAction SilentlyContinue

foreach ($rk in @($ProtoKey, $AppPathsKey, $RegHomeKey, $AumidKey)) {
    if (Test-Path -LiteralPath $rk) {
        Remove-Item -LiteralPath $rk -Recurse -Force -ErrorAction SilentlyContinue
    }
}

if (Test-Path -LiteralPath $StartMenuLnk) {
    Remove-Item -LiteralPath $StartMenuLnk -Force -ErrorAction SilentlyContinue
}

if (Test-Path -LiteralPath $LocalBinCmd) {
    $isSameRoot = (-not [string]::IsNullOrWhiteSpace($registeredRoot)) -and
        [string]::Equals($registeredRoot, $InstallDir, [System.StringComparison]::OrdinalIgnoreCase)
    $cmdText = Get-Content -LiteralPath $LocalBinCmd -Raw -ErrorAction SilentlyContinue
    $isManagedShim = $cmdText -and ($cmdText.IndexOf("REM PcMonitor-Managed-Shim", [System.StringComparison]::Ordinal) -ge 0)
    if ($isManagedShim -or $isSameRoot -or ($cmdText -and $cmdText.IndexOf($InstallDir, [StringComparison]::OrdinalIgnoreCase) -ge 0)) {
        Remove-Item -LiteralPath $LocalBinCmd -Force -ErrorAction SilentlyContinue
    }
}

if (-not $KeepData -and (Test-Path -LiteralPath $InstallDir)) {
    Remove-Item -LiteralPath $InstallDir -Recurse -Force
    Write-Host "已卸载 PcMonitor 并清理运行目录: $InstallDir"
} else {
    Write-Host "已卸载 PcMonitor 服务与注册项（保留数据目录: $InstallDir）。"
}
