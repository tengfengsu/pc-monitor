# PcMonAgent 看板视觉与交互约束（DESIGN.md）

- **作者**：sutf
- **适用范围**：`dashboard.html` 与 `PcMonAgent.cs` 本地看板输出

## 1. 工作台定位（Operate Mode）

- 面向本机日常值守与快速排障，首屏 0.5 秒给出健康结论、虚拟内存 Commit 安全余量与 4 项次级指标，不堆砌营销式大标题或装饰卡片。
- 坚持零构建单文件 HTML/CSS/JS 与内置 `csc.exe` `/target:winexe` 架构，内置零依赖系统托盘（`NotifyIcon`），不引入前端框架、外链字体或常驻高开销轮询。

## 2. 令牌隔离与色彩约束

- 所有 CSS 变量统一以 `--pm-*` 命名，避免与宿主页 `:root` 令牌冲突；所有主题色成对定义于 `:root` 与 `html[data-theme="dark"]`。
- 次级进度条常态使用中性灰（`--pm-bar-neutral`），仅在达到 `PCMON_STATUS.Thresholds` 告警或紧急阈值时切语义色（`--pm-warn` / `--pm-crit`）。
- 趋势图 4 项指标色集中于 `--pm-chart-commit`、`--pm-chart-ram`、`--pm-chart-cpu`、`--pm-chart-vram`，Canvas 绘制时通过 `getComputedStyle` 动态解析，切换主题同步重绘。

## 3. 排版与防溢出规则

- 正文与卡片主数字（`.hero-num`、`.mini-val`）优先系统无衬线字体（不优先声明 `Inter`）并开启 `font-variant-numeric: tabular-nums`；`--pm-font-mono` 仅用于 Canvas 图表刻度、进程原名与 PID（`.proc-raw`、`.vram-raw`）、GB/MB 容量数值（`.proc-gb`、`.clean-size`、`.vram-mb`）及路径/代码标签。
- 进程列表左侧标题容器必须设置 `min-width: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap`，右侧容量加 `flex-shrink: 0`。
- 底栏左右两栏合并为单层外框容器（`.card.bottom-grid`）以 `1px` 分隔线切分（`<780px` 转上下分隔）；右下角 `.feed-list` 外层包裹渐隐遮罩容器，仅在内容溢出且未滚到底部时启用 `24px~28px` 底部渐隐。
- 清理弹窗路径文本必须启用 `overflow-wrap: anywhere`，防止长路径撑破窄屏弹窗。

## 4. 反模式禁令

- 禁止在静态只读预览态（非 `http:`）调用原生阻塞 `alert()`，统一使用页内非阻塞提示条引导 `Win + R` 输入 `pcmon` 打开本地活跃端口看板。
- 禁止在 HTML 中硬编码硬件型号、固定端口、固定阈值、系统盘符或个人 Bot 名称，统一由 `PCMON_STATUS`（含 `Thresholds` 与 `Capabilities`）动态填充。
- 禁止将写操作令牌写入磁盘文件或静态 JS，写令牌仅驻留守护进程内存并通过同源 `GET /api/bootstrap` 下发。
- 禁止使用默认 AI 亮紫（`#8b5cf6`）作为指标色；禁止对弹窗遮罩与浮层提示使用 `backdrop-filter: blur(...)`；底部说明与空态区保持扁平分隔，不做厚重全员卡片化。

## 5. 双断点与双态验收清单

- **视口双断点**：`1440px` 宽屏与 `390px` 窄屏均无横向滚动条、无进程名或长路径溢出。
- **主题双态**：浅色与深色模式文字对比度清晰，切换主题后趋势图立即以对应 `--pm-chart-*` 重绘。
- **运行双态**：实时 HTTP 本地看板（含独立模式与外接联动模式）与 `file:///` 静态预览态均正常渲染；静态态点击操作按钮弹出页内提示条且零原生 `alert`。
