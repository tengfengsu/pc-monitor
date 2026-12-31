param(
    [string]$InstallDir = "",
    [switch]$NoOpen
)

$ErrorActionPreference = "Stop"

if (-not [Environment]::Is64BitOperatingSystem) {
    throw "PcMonitor 仅支持 64 位 Windows 10 (1903+) 或 Windows 11。"
}

$curVer = Get-ItemProperty -Path "HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion" -ErrorAction SilentlyContinue
$buildNum = 0
if ($curVer -and $curVer.CurrentBuildNumber) {
    [void][int]::TryParse([string]$curVer.CurrentBuildNumber, [ref]$buildNum)
}
if ($buildNum -lt 18362) {
    throw "当前系统版本 Build=$buildNum，PcMonitor 需要 64 位 Windows 10 1903+ (Build >= 18362)。"
}

function Normalize-FullPath {
    param([string]$RawPath)
    if ([string]::IsNullOrWhiteSpace($RawPath)) { return "" }
    $full = [System.IO.Path]::GetFullPath($RawPath.Trim())
    if ($full.Length -gt 3) {
        return $full.TrimEnd('\', '/')
    }
    return $full
}

function Resolve-InstallDir {
    param([string]$ExplicitDir)
    if (-not [string]::IsNullOrWhiteSpace($ExplicitDir)) {
        return (Normalize-FullPath $ExplicitDir)
    }
    if (-not [string]::IsNullOrWhiteSpace($env:PCMON_HOME)) {
        return (Normalize-FullPath $env:PCMON_HOME)
    }
    try {
        $regVal = (Get-ItemProperty -Path "HKCU:\Software\PcMonitor" -Name "RuntimeRoot" -ErrorAction SilentlyContinue).RuntimeRoot
        if (-not [string]::IsNullOrWhiteSpace($regVal)) {
            $normReg = Normalize-FullPath $regVal
            if (Test-Path -LiteralPath $normReg) { return $normReg }
        }
    } catch {}
    try {
        $task = Get-ScheduledTask -TaskName "PcMonAgent" -ErrorAction SilentlyContinue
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

function Get-ResolvedPort {
    param([string]$RootPath)
    $portFile = Join-Path $RootPath "state\port.txt"
    if (Test-Path -LiteralPath $portFile) {
        $rawPort = (Get-Content -LiteralPath $portFile -ErrorAction SilentlyContinue | Select-Object -First 1)
        $parsed = 0
        if ($rawPort -and [int]::TryParse($rawPort.Trim(), [ref]$parsed) -and $parsed -ge 1024 -and $parsed -le 65535) {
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

$InstallDir = Resolve-InstallDir -ExplicitDir $InstallDir

$manageScript = Join-Path $PSScriptRoot "Manage-PcMonitor.ps1"
if (-not (Test-Path -LiteralPath $manageScript)) {
    throw "未找到部署脚本: $manageScript"
}

& $manageScript -Action Deploy -RuntimeRoot $InstallDir

$port = Get-ResolvedPort -RootPath $InstallDir
$url = "http://127.0.0.1:$port/"
$pingOk = $false
for ($attempt = 0; $attempt -lt 5; $attempt++) {
    try {
        $resp = Invoke-RestMethod -Uri ("http://127.0.0.1:{0}/api/ping" -f $port) -TimeoutSec 2
        if ($resp -and $resp.ok -eq $true) {
            $pingOk = $true
            break
        }
    } catch {}
    Start-Sleep -Milliseconds 300
}
if (-not $pingOk) {
    throw ("PcMonitor 启动后本地接口探测失败 ({0}api/ping)，请检查 {1}" -f $url, (Join-Path $InstallDir "state\error.log"))
}

if (-not $NoOpen) {
    Start-Process $url
}

Write-Host ""
Write-Host "PcMonitor 安装完成："
Write-Host "  - 运行目录: $InstallDir"
Write-Host "  - 监控看板: $url"
Write-Host "  - 快捷入口: 按 Win + R 输入 pcmon 回车即可打开看板（已注册 App Paths，无需配置 PATH）"
Write-Host "  - 系统托盘: 右下角托盘图标支持左键开看板、右键立即刷新/免打扰/开关自启/退出"
Write-Host "  - 卸载方式: powershell -ExecutionPolicy Bypass -File `"$(Join-Path $PSScriptRoot 'Uninstall.ps1')`""
