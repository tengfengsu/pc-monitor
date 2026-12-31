# PcMonitor

轻量级 Windows 本机健康与资源监控工具，内置零构建本地 Web 看板、系统托盘、磁盘清理、免 UAC 性能调优与显存占用回收。

- **零外部依赖**：使用系统自带 `.NET Framework 4.x csc.exe` 编译为单文件无窗守护进程 `PcMonAgent.exe`
- **零构建看板**：单文件 `dashboard.html` 提供本地响应式监控面板（支持明暗主题切换）
- **低资源常驻**：5 分钟采样周期，独立 STA 系统托盘图标，仅在本地回环地址（默认 `127.0.0.1:18962`，冲突自动顺延 `+1..+10`）提供服务

## 系统要求

- 64 位 Windows 10 1903+（Build ≥ 18362）或 Windows 11
- Windows PowerShell 5.1+（系统内置）

## 快速安装

```powershell
powershell -ExecutionPolicy Bypass -File .\Install.ps1
```

可选参数：

- `-InstallDir <path>`：指定运行目录（默认 `%LOCALAPPDATA%\PcMonitor`，也支持 `PCMON_HOME` 环境变量）
- `-NoOpen`：安装完成后不自动打开浏览器看板

安装后：

- 按 `Win + R` 输入 `pcmon` 回车即可打开看板（已注册 `HKCU` `App Paths`，无需配置 `PATH`）
- 右下角系统托盘图标支持左键开看板、右键立即刷新 / 免打扰 / 开关自启 / 退出

## 主要功能

- **资源监控与告警**：监控虚拟内存 Commit、物理内存、CPU、GPU 显存与系统盘余量；支持大小核与纯核显自适应阈值、桌面原生 Toast 通知及可选 `WebhookUrl` 推送
- **磁盘清理**：扫描与清理通用临时文件、崩溃转储、浏览器缓存、npm/pip 缓存（`C1..C7`）及自定义目录 `CustomCleanDirs`
- **免 UAC 性能调优**：支持电源方案、透明/动画视觉项、游戏模式、插电态 PCIe 链路省电与 Win11 窗口化渲染直通等开关，首次修改自动记录基线快照以便一键回滚
- **显存扫描与回收**：按需读取物理显存占用分布，支持安全重置带存活父宿主的后台渲染子进程（`--type=gpu-process`）
- **本地安全模型**：仅监听回环地址；写操作令牌驻留守护内存，通过同源 `GET /api/bootstrap` 下发，并校验 `Host`、`Origin` 与 `Sec-Fetch-Site`

## 常用维护命令

```powershell
# 查看运行状态与活跃端口
powershell -ExecutionPolicy Bypass -File .\Manage-PcMonitor.ps1 -Action Status

# 修改源码后重新编译并热更新部署
powershell -ExecutionPolicy Bypass -File .\Manage-PcMonitor.ps1 -Action Deploy

# 仅编译 / 启停
powershell -ExecutionPolicy Bypass -File .\Manage-PcMonitor.ps1 -Action Build
powershell -ExecutionPolicy Bypass -File .\Manage-PcMonitor.ps1 -Action Start
powershell -ExecutionPolicy Bypass -File .\Manage-PcMonitor.ps1 -Action Stop
```

## 卸载

```powershell
# 卸载前可选先还原性能调优基线
powershell -ExecutionPolicy Bypass -File .\Uninstall.ps1 -RestoreBaseline
```

可选参数：`-InstallDir <path>`、`-RestoreBaseline`、`-KeepData`、`-NoPrompt`。

## 配置说明

运行目录中的 `config.json` 在首次部署时从仓库默认配置复制，后续升级不会覆盖你的本地定制：

- `Port`：默认监控端口（默认 `18962`，冲突时自动顺延最多 10 个端口并写入 `state\port.txt`）
- `ShowTrayIcon`：是否显示系统托盘图标
- `SampleIntervalSeconds`：采样间隔（秒，默认 `300`）
- `WebhookUrl`：可选外部告警 Webhook 地址（独立模式留空即可）
- `Thresholds`：各项资源告警与紧急阈值
- `ProtectedProcesses` / `CompilerProcesses` / `BrowsersAndEditors`：进程分类与保护白名单
- `SafeTempSubfolders` / `CustomCleanDirs`：临时目录安全前缀与自定义清理目录

更多看板视觉与交互约定见 [DESIGN.md](DESIGN.md)。

## 许可证

[MIT](LICENSE)
