# TouchCraft

**Windows 精准触摸板手势自定义工具（v0.2.4）**

TouchCraft 用 Raw Input 旁听 Precision Touchpad 的 HID 报告，把边缘滑动、向内/对角滑动、双指与三指手势映射成可自定义的动作；运行期间可以自动接管冲突的 Windows 内置触摸板手势，退出时恢复原值。

![TouchCraft 设置界面](docs/ui-settings.png)

> TouchCraft 不是内核驱动：不替换触摸板驱动、不需要管理员、不修改系统文件。Windows 自带的精准触摸板驱动继续负责光标、滚动和点击；手势接管只改当前用户的触摸板设置，并保存快照用于恢复。

## 功能

- **4 条边缘（沿边滑）**：从边缘带内起手、沿边滑动 → 连续调节（音量 / 亮度 / 视频进度 / 窗口贴边 / 自定义按键对）。`step_mm` 是每档需要的滑动距离，`amount` 是每档幅度。
- **4 条边缘（向内滑）**：从一条边的中段（边缘带内，且不在相邻边的带内）起手，垂直于边向内滑 ≥ `inward_threshold_mm`（默认 8mm）→ 触发一次。
- **4 个角落（长按）**：单指落在角落 12mm 见方内、按住基本不动到 `corner_hold_ms`（默认 450ms）→ 触发一次。
- **4 个角落（对角向内滑）**：从角落 12mm 见方内起手，朝中心方向斜滑；两轴位移都 ≥ `drag_threshold_mm`、长短轴比 ≤ 2:1、斜向距离 ≥ `diagonal_threshold_mm`（默认 10mm）→ 触发一次。轴向占优的斜滑仍按沿边滑处理。
- **三指捏合**：三指收拢 / 张开 → 各绑一个动作。
- **双指手势**：双指轻点、双指长按、双指上/下/左/右滑、双指捏合内/外，共 8 个触发 id。默认轻点 = 右键、长按 = 剪贴板历史、捏合 = 缩小 / 放大；**双指滑动默认留空，原生双指滚动保持可用**。
- **自动接管系统手势**：运行时关闭冲突的 Windows 触摸板手势（三/四指手势、双指缩放、双指轻点；绑定双指滑动时还会接管双指滚动），退出时恢复原值；崩溃或强杀后下次启动先恢复再重新接管。
- **界面自定义**：26 个手势绑定的动作、步进、幅度、自定义快捷键、运行程序/打开文件（命令 + 参数）、连续手势的自定义按键对，都可以在设置窗口里直接改，修改即保存。
- **常用系统快捷动作**：内置 62 个预设，涵盖媒体、桌面、窗口贴边/分屏布局、任务管理器、文件资源管理器、Windows 设置、运行对话框、终端、计算器、记事本、搜索、快速设置、通知中心、剪贴板历史、表情符号、投影、录屏、语音输入、屏幕键盘、放大镜等。
- **托盘常驻与开机自启**：关闭窗口只隐藏到托盘；托盘菜单提供暂停手势、开机自启、打开配置、打开 Windows 触摸板设置、退出；设置窗口里可以切换「开机自启」与「启动时最小化到托盘」。
- **滚轮防误触**：在已收起的下拉框或步进/幅度数字框上滚动鼠标滚轮时，只滚动手势列表，不会改变已选动作或数值（下拉列表展开时仍可用滚轮选择）。
- **低权限处理**：以 Low 完整性启动且接管开启时自动请求 UAC 提权；取消授权则继续低权限运行，界面提示并可点「以管理员重启」。新的 Medium/High 实例会替换并让旧实例优雅退出。

## 下载与安装

- **发布包**：从 [Releases](https://github.com/msealing/TouchCraft/releases/latest) 下载 `TouchCraft-v0.2.4-win-x64.zip`，解压后运行 `TouchCraft.exe`。
- **运行要求**：Windows 11（手势接管中的双指缩放/滚动/轻点依赖 `SPI_SETTOUCHPADPARAMETERS`，需要 Windows 11 24H2 及以上；更早的系统会退回只写注册表）；[.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)。
- **安装到本地**：解压后可直接运行 `TouchCraft.exe`；如需固定安装到 `%LOCALAPPDATA%\Programs\TouchCraft\` 并创建桌面/开始菜单快捷方式，可在仓库中运行 `install.ps1`（或 `build.ps1`，它会自动构建并安装）。
- 只支持 **Precision Touchpad**（设备管理器显示为 HID-compliant touch pad / 精准触摸板）。
- 关闭设置窗口后程序留在托盘继续工作；退出用托盘右键 → **退出 TouchCraft**（会自动恢复系统手势）。

## 默认手势（26 项）

| 手势 | 触发 id | 默认动作 |
|---|---|---|
| 左边缘上下滑 | `edge_left` | 音量：每 2.5mm 一档，每档按 2 次音量加/减键 |
| 右边缘上下滑 | `edge_right` | 亮度：每 2.5mm 一档，每档 ±4% |
| 上边缘左右滑 | `edge_top` | 视频进度：每 4mm 发送一次 → / ← 方向键（右滑前进、左滑后退） |
| 下边缘左右滑 | `edge_bottom` | 窗口贴右 / 贴左（右滑 `Win+→`，左滑 `Win+←`） |
| 左缘中段向内（向右）滑 | `inward_left` | 上一个虚拟桌面（Win+Ctrl+←） |
| 右缘中段向内（向左）滑 | `inward_right` | 通知中心（Win+N） |
| 上缘中段向内（向下）滑 | `inward_top` | 任务视图（Win+Tab） |
| 下缘中段向内（向上）滑 | `inward_bottom` | 显示桌面（Win+D） |
| 左上角向右下斜滑 | `inward_top_left` | 窗口贴左（Win+←，分屏左半屏） |
| 右上角向左下斜滑 | `inward_top_right` | 窗口贴右（Win+→，分屏右半屏） |
| 左下角向右上斜滑 | `inward_bottom_left` | 分屏布局（Win+Z） |
| 右下角向左上斜滑 | `inward_bottom_right` | 任务管理器（Ctrl+Shift+Esc） |
| 左上角长按 450ms | `corner_top_left` | 播放 / 暂停 |
| 右上角长按 450ms | `corner_top_right` | 静音 |
| 左下角长按 450ms | `corner_bottom_left` | 上一曲 |
| 右下角长按 450ms | `corner_bottom_right` | 未设置（防手掌误触） |
| 三指捏合 · 向内 | `pinch3_in` | 截屏（Win+Shift+S） |
| 三指捏合 · 向外 | `pinch3_out` | 文件资源管理器（Win+E） |
| 双指轻点 | `tap2` | 鼠标右键点击 |
| 双指长按 | `hold2` | 剪贴板历史（Win+V） |
| 双指上滑 | `swipe2_up` | 未设置（保留原生双指滚动） |
| 双指下滑 | `swipe2_down` | 未设置（保留原生双指滚动） |
| 双指左滑 | `swipe2_left` | 未设置（保留原生双指滚动） |
| 双指右滑 | `swipe2_right` | 未设置（保留原生双指滚动） |
| 双指捏合 · 向内 | `pinch2_in` | 缩小（Ctrl+-） |
| 双指捏合 · 向外 | `pinch2_out` | 放大（Ctrl++） |

> 边缘带默认 6mm 宽：手指要先落在带内再滑；从中间滑到边缘不算。沿边滑、向内滑、对角内滑在第一次识别后都会独占本次触摸，只触发一个。向内滑（四向和对角）识别时会冻结光标直到抬手。旧配置中未设置的绑定会自动补上默认动作；已经手动选过的动作会保留。

## 系统手势自动接管

设置窗口右下角的「运行时接管冲突的系统手势（退出后自动恢复）」对应配置 `takeover_system_gestures`（默认 `true`）。接管范围按当前绑定动态计算：

| 何时接管 | 关闭的系统手势 | 生效方式 |
|---|---|---|
| 接管开关打开 | Windows 三指/四指点按与滑动（`ThreeFingerTapEnabled`、`ThreeFingerSlideEnabled`、`FourFingerTapEnabled`、`FourFingerSlideEnabled` → 0） | 写 HKCU `Software\Microsoft\Windows\CurrentVersion\PrecisionTouchPad` + 通过 `IImmersiveSettingsCache.OnSettingChanged` 通知 Explorer 重读设置缓存 |
| 绑定了 `pinch2_in/out` 或 `pinch3_in/out` 任意一项 | 双指捏合缩放（`ZoomEnabled` → 0） | 文档化 API `SystemParametersInfo(SPI_SETTOUCHPADPARAMETERS)`（Windows 11 24H2+，立即生效） |
| 绑定了 `swipe2_up/down/left/right` 任意一项 | 双指滚动 / 平移（`PanEnabled` → 0） | 同上；**只有显式绑定双指滑动才会关闭原生双指滚动** |
| 绑定了 `tap2` | Windows 双指轻点（`TwoFingerTapEnabled` → 0），由 TouchCraft 的 `tap2` 发送右键 | 同上 |

默认绑定下：三/四指手势、双指缩放、系统双指轻点被接管；**双指滚动保持系统原生**（`swipe2_*` 默认留空，`pinch2_*` 双指捏合不会关闭滚动）。界面底部状态会显示当前接管了哪些手势。

- **退出即恢复**：`Apply` 前把原值（含原 DWORD、是否存在）写入配置文件同目录的 `takeover-backup.json`。正常退出（托盘退出、`--auto-exit`）恢复原值并删除备份；上次被强杀或崩溃时，下次启动先读取备份恢复，再重新接管。
- **只恢复仍是自己改过的值**：恢复时若某个开关仍处于 TouchCraft 写入的“关闭”状态才还原；如果运行期间在 Windows 设置里手动改过某项，会尊重手动选择。
- **双指捏合与滚动**：`pinch2_*` 使用质心漂移约束，不会关闭原生滚动；极少数情况下捏合时可能伴随轻微滚动，可清空 `pinch2_*` 绑定或关闭接管。
- **技术要求**：`SPI_SETTOUCHPADPARAMETERS` 需要 Windows 11 24H2+。三/四指手势没有公开 Setter，使用注册表 + Explorer 的 `IImmersiveSettingsCache` COM 通知（未文档化、setting id 随版本变动，因此广播 0x00–0x5F 一段 id 让 Explorer 重读注册表）；若 COM 通知不可用，注册表改动仍保留，但需要重启资源管理器或重新登录才生效，状态栏会显示原因。

## 界面自定义

每个手势行的动作下拉框最前面是「未设置」「自定义快捷键…」「运行程序 / 打开文件…」（连续手势是「未设置」「自定义按键对…」等）：

- **自定义快捷键**：选中后出现输入框，填如 `ctrl+alt+t`、`win+e`、`f5`。
- **运行程序 / 打开文件**：第一行填程序、文件或 URL（如 `notepad.exe`），第二行「参数」单独填（如 `C:\note.txt`）；两行都可直接改。
- **自定义按键对（连续手势）**：选中后行会自动变高，出现「上滑 / 右滑按键」和「下滑 / 左滑按键」两个输入框，以及步进 mm/档；例如 `volume_up` / `volume_down`，或 `win+right` / `win+left`。
- **滚轮防误触**：在已收起的下拉框、步进/幅度数字框上滚动滚轮时只滚动手势列表；下拉列表展开时滚轮仍可滚动候选项。
- 修改即时保存；手动编辑 JSON 后点「重新加载」。

## 配置

- 优先：`%APPDATA%\TouchCraft\config.json`，日志 `touchcraft.log` 与 `takeover-backup.json` 同目录。
- 如果该目录当前不可写（低权限或受限终端），自动退到 EXE 同目录 `TouchCraftData\config.json`（此模式下无法接管系统手势，界面会提示低权限）。
- 界面按钮：打开配置文件、重新加载、恢复默认。示例见 [`config.example.json`](config.example.json)。

### 顶层字段

| 字段 | 默认 | 含义 |
|---|---|---|
| `enabled` | `true` | 总开关 |
| `freeze_cursor` | `true` | 边缘滑动/向内滑期间用 ClipCursor 把光标钉在 1×1 px |
| `edge_width_mm` | `6` | 边缘带宽度（mm），也是四向向内滑的起手带宽度 |
| `corner_size_mm` | `12` | 角落长按与对角内滑的起手区边长（mm） |
| `corner_hold_ms` | `450` | 角落长按时间（ms） |
| `drag_threshold_mm` | `3` | 沿边滑起手距离，以及对角内滑每轴的最小位移（mm） |
| `inward_threshold_mm` | `8` | 四向向内滑需要的内向位移（mm）；要求内向位移 > 1.5× 侧向位移 |
| `diagonal_threshold_mm` | `10` | 对角内滑的斜向总位移（mm）；同时要求长短轴比 ≤ 2:1 |
| `two_swipe_distance_mm` | `12` | 双指滑动：双指质心相对起点的位移（mm），要求主轴 > 1.4× 副轴 |
| `two_tap_ms` | `300` | 双指轻点的最长按下时间（ms） |
| `two_hold_ms` | `500` | 双指长按需要静止的时间（ms） |
| `two_tap_slop_mm` | `4` | 双指轻点/长按的移动与间距变化容差（mm） |
| `takeover_system_gestures` | `true` | 运行时接管冲突的 Windows 触摸板手势，退出恢复 |
| `start_minimized` | `true` | 开机自启时只启动到托盘；可在界面切换 |
| `pad_width_mm` / `pad_height_mm` | `120` / `75` | 触控板实际尺寸，用于把 HID 坐标换算成 mm；可按实际板子微调 |
| `pinch_in_ratio` / `pinch_out_ratio` | `0.78` / `1.24` | 三指/双指捏合：平均间距缩小到 78% / 放大到 124% 时触发 |
| `pinch_min_delta_mm` | `2.5` | 捏合平均间距至少变化这么多 mm |
| `pinch_max_drift_mm` | `4.5` | 捏合时质心漂移上限；超过则锁定为滑动，本触摸周期不再判捏合 |
| `bindings` | — | 触发 id → 动作 |

### 动作（`bindings.<id>` 里的 `type`）

| `type` | 字段 | 说明 |
|---|---|---|
| `none` | — | 不绑定 |
| `adjust` | `target`, `step_mm`, `amount`, `reverse`；`target=custom` 时用 `up`/`down` | 连续调节。`target`: `volume`（每档按 amount 次音量键）、`brightness`（每档 amount 个百分点）、`seek`（每档 amount 次方向键）、`custom`（每档发送 `up` 或 `down` 快捷键）。`reverse` 反转方向。 |
| `preset` | `name` | 内置动作 |
| `keys` | `keys` | 任意快捷键，例如 `ctrl+alt+t`、`win+e`、`f5`、`ctrl+plus` |
| `run` | `command`, `args` | 启动程序 / 打开文件或 URL。也可写成 `command: "notepad.exe|C:\\note.txt"`；支持 `%VAR%` 环境变量 |

触发 id：`edge_left`、`edge_right`、`edge_top`、`edge_bottom`、`corner_top_left`、`corner_top_right`、`corner_bottom_left`、`corner_bottom_right`、`pinch3_in`、`pinch3_out`、`inward_left`、`inward_right`、`inward_top`、`inward_bottom`、`inward_top_left`、`inward_top_right`、`inward_bottom_left`、`inward_bottom_right`、`tap2`、`hold2`、`swipe2_up`、`swipe2_down`、`swipe2_left`、`swipe2_right`、`pinch2_in`、`pinch2_out`。

### 内置 preset（62 个）

- **媒体**：`play_pause`、`mute`、`volume_up`、`volume_down`、`prev_track`、`next_track`
- **桌面与系统**：`prev_desktop`、`next_desktop`、`screenshot`、`task_view`、`show_desktop`、`lock`、`right_click`、`touchpad_settings`、`file_explorer`、`settings`、`task_manager`、`run_dialog`、`terminal`、`calculator`、`notepad`、`windows_search`、`quick_settings`、`notifications`、`clipboard`、`emoji`
- **窗口与编辑**：`alt_tab`、`minimize_all`、`maximize_window`、`minimize_window`、`window_left`、`window_right`、`close_tab`、`new_window`、`new_tab`、`reopen_tab`、`close_window`、`next_tab`、`prev_tab`、`browser_back`、`browser_forward`、`zoom_in`、`zoom_out`、`copy`、`paste`、`undo`、`cut`、`select_all`、`redo`、`save`、`find`、`print`、`refresh`、`fullscreen`
- **高级**：`snap_layouts`（Win+Z 分屏布局）、`project`（Win+P 投影）、`game_bar`（Win+G）、`screen_record`（Win+Alt+R）、`voice_typing`（Win+H）、`touch_keyboard`（Win+Ctrl+O）、`magnifier`（Win++）、`connect`（Win+K）

快捷键写法：`ctrl` / `shift` / `alt` / `win` 加 `+`；支持 `a-z`、`0-9`、`f1-f24`、`enter`、`esc`、`tab`、`space`、`backspace`、`delete`、`insert`、`home`、`end`、`pageup`、`pagedown`、四个方向键、`plus`、`minus`、`comma`、`period`、`slash`、`backtick`、`lbracket`、`rbracket`、媒体/音量键名（`volume_up`、`mute`、`next_track` 等）。

## 冲突与限制

- TouchCraft 旁听 Raw Input，不能阻止 Windows 自身的触摸板手势；需要无冲突时请保持接管开关开启。关闭接管后，三/四指手势、双指缩放等会与绑定动作同时触发。
- **双指滑动与系统双指滚动重叠**：绑定任意 `swipe2_*` 会触发双指滚动接管（`PanEnabled=0`），原生双指滚动在该模式下不可用，退出 TouchCraft 后恢复。默认留空 `swipe2_*`，原生双指滚动保持可用。
- **双指捏合不关闭原生滚动**；但 Windows 仍会处理双指平移，极端情况下捏合可能伴随轻微滚动。
- 亮度只走 WMI（`root\WMI` → `WmiMonitorBrightnessMethods`）：内屏可用，外接显示器/部分远程桌面不支持；经典 WMI 不可用时自动改用 PowerShell `Invoke-CimMethod` 重试。低权限运行时直接提示，不再反复尝试。
- 四向向内滑要求从边的中段起手（不在相邻边的 6mm 带内）；从角上沿边滑仍是沿边连续手势。对角内滑要求长短轴比 ≤ 2:1，轴向明显占优时仍走沿边滑。
- 双指轻点：两指在 `two_tap_ms` 内抬起且移动/间距变化不超过容差时触发 `tap2`（默认右键）；系统 `TwoFingerTapEnabled` 被接管关闭。
- 触控板仅支持最多 4 个触点；没有五指手势。物理按键取消当前触摸的逻辑已存在于状态机中，但触摸板集成物理按键尚未接入。
- 视频进度发送方向键；若播放器不响应 ←/→，可把 `edge_top` 改为 `keys` 或 `run` 绑定。截图依赖 Snipping Tool 的 Win+Shift+S 热键。
- 三/四指系统手势的即时生效依赖未文档化的 `IImmersiveSettingsCache` 通知；不同 Windows 版本若改变接口或 ID，可能退回「写注册表但需重新登录生效」。`SPI_SETTOUCHPADPARAMETERS` 需要 Windows 11 24H2+。
- 触控板尺寸、边缘宽度与各阈值均为可配置项；若实际触控板尺寸不同，请调整 `pad_width_mm` / `pad_height_mm`。

## 测试

- `TouchCraft.Tests`：140 项合成帧与配置检查，覆盖边缘滑动、角落长按、向内/对角滑动、三指捏合、双指轻点/长按/滑动/捏合、防误判、默认绑定、快捷键解析与配置容错。
- `TouchCraft.Smoke`：真实动作冒烟测试（WMI 亮度 ±4% 并恢复、音量键、错误输入），8 项。
- `TouchCraft.TakeoverTest`：真实 HKCU + SPI + Explorer COM 的系统手势接管集成测试（Apply / Restore / 模拟崩溃恢复），17 项。
- `build.ps1` 会依次执行上述测试并发布、安装。冒烟与接管测试会临时修改亮度/音量与触摸板设置，结束后恢复原值；可用 `-SkipTests`、`-SkipSmoke`、`-SkipInstall` 跳过。

## 目录结构

| 路径 | 内容 |
|---|---|
| `TouchCraft\` | 主程序（C# .NET 10 WinForms） |
| `TouchCraft\TouchpadSource.cs`、`Native.cs` | PTP HID 枚举/报文解析/Raw Input（基于 EdgePad 的 MIT 代码改写） |
| `TouchCraft\GestureEngine.cs` | 纯手势状态机（边缘、角落、向内/对角、三指、双指） |
| `TouchCraft\SystemGestureTakeover.cs` | 系统手势接管：SPI 标志、注册表快照/恢复、Explorer 缓存通知、崩溃恢复 |
| `TouchCraft\Elevation.cs`、`IntegrityLevel.cs` | 低权限检测、UAC 提权与完整性级别 |
| `TouchCraft\ActionExecutor.cs`、`Hotkeys.cs`、`Catalog.cs` | 动作执行、快捷键解析与 SendInput、预设目录、亮度 WMI + CIM 回退 |
| `TouchCraft\SettingsForm.cs`、`BindingRow.cs`、`WheelSafeControls.cs`、`PadView.cs`、`ToastForm.cs`、`TrayApp.cs` | 设置界面、绑定行与滚轮防误触、区域预览、提示条、托盘与后台服务 |
| `TouchCraft.Tests\` | 140 项合成帧与配置自测 |
| `TouchCraft.Smoke\` | 真实动作冒烟测试 |
| `TouchCraft.TakeoverTest\` | 系统手势接管集成测试 |
| `docs\` | 界面截图 |
| `tools\` | `dotnet-install.ps1`、窗口截图脚本 |
| `probes\` | SPI/COM 与 WMI 诊断脚本（开发用） |
| `build.ps1` | 构建 + 测试 + 发布 + 安装 |
| `install.ps1` | 复制到 `%LOCALAPPDATA%\Programs\TouchCraft` 并创建桌面/开始菜单快捷方式 |
| `config.example.json` | 默认配置 |

## 构建

环境要求：Windows 10/11 x64、[.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)（仓库不包含 SDK；`build.ps1` 优先使用本地 `dotnet\dotnet.exe`，否则使用 PATH 上的 `dotnet`）。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

脚本会构建主程序，运行 `TouchCraft.Tests`、`TouchCraft.Smoke`、`TouchCraft.TakeoverTest`，发布到 `dist\TouchCraft`，然后调用 `install.ps1` 安装到 `%LOCALAPPDATA%\Programs\TouchCraft`。仅构建不安装可用 `-SkipInstall`；跳过测试可用 `-SkipTests`。

## 实现要点

- `TouchpadSource`：SetupAPI 枚举 HID 接口，用 `HidP_GetCaps/GetValueCaps/GetUsageValue/GetUsages` 解析 PTP 集合（支持多 ReportId、多 LinkCollection 槽位、Hybrid 分帧拼包）；丢弃 (0,0)/(max,max) 伪触点；只注册 Usage Page 0x0D / Usage 0x05。
- `GestureEngine` 每次触摸只允许一个 owner。边缘滑动：起手 3mm、2:1 轴向偏置、6mm 未起手则本次触摸不再判边缘；滑出边缘带或手指数变化立即结束并解冻。角落长按：1.5mm 容差内静止到 `corner_hold_ms`。三指捏合：间距变化 ≥ `pinch_min_delta_mm`、质心漂移 < `pinch_max_drift_mm` 且漂移 ≤ 0.9×间距变化，明显平移后锁定。
- 四向向内滑：起手点在边缘带内且不在相邻边缘带内；内向位移 ≥ `inward_threshold_mm` 且 > 1.5×侧向位移；owner 独占，冻结光标到抬手。
- 对角向内滑：起手在角落区；两轴都朝内、各 ≥ `drag_threshold_mm`、长短轴比 ≤ 2:1、斜距 ≥ `diagonal_threshold_mm`；owner 独占并冻结光标到抬手。移动超过 1.5mm 取消角落长按候选，但不会阻止之后达到阈值的对角内滑。
- 双指手势：恰有两指按下时开始跟踪，手指数离开 2 或曾出现 3 指后本次触摸不再重启。轻点在第一次抬手（n<2）时且 ≤ `two_tap_ms`、位移与间距变化在 `two_tap_slop_mm` 内触发；长按需静止到 `two_hold_ms`；滑动看质心位移 ≥ `two_swipe_distance_mm` 且主轴 > 1.4×副轴；捏合看间距比例 ≤0.78 / ≥1.24、变化 ≥ `pinch_min_delta_mm`、质心漂移 ≤ 变化量×0.9 且 < `pinch_max_drift_mm`。触发后 owner 独占，本次触摸只发一个双指动作。
- 动作在单独的 worker 线程执行，不阻塞输入/UI；`ClipCursor` 冻结点在边缘/向内手势开始时取当前光标位置。
- `SystemGestureTakeover`：快照包含 7 个注册表原值（含不存在状态）与 SPI 读到的 zoom/pan/twofingertap 原布尔值；SPI 修改立即生效，三/四指标志写 0 后调用 Explorer 的 `IImmersiveSettingsCache.OnSettingChanged` 广播 0x00–0x5F；恢复时只还原仍处于写入状态的项，SPI 恢复后写回原 DWORD；`ProcessExit` 兜底恢复，启动时 `RecoverIfNeeded` 处理崩溃残留。
- 界面点阵图完全由配置里的 mm 数值绘制（`PadView`），按系统 DPI 显式缩放布局；展开的自定义行会按 DPI 自动重排。

## 第三方与许可

TouchCraft 自身以 MIT 许可发布。`TouchpadSource.cs`、部分 `Native.cs` 及三指捏合启发式来自 [EdgePad](https://github.com/lyfZhixing/edgepad)（MIT，© 2026 lyfZhixing）；边缘/角落状态机是 [touch](https://github.com/SumirSeth/touch) 的 `gestures.rs`（MIT）的 C# 移植；`System.Management` 来自 .NET 运行时（MIT）。详见 [`THIRD_PARTY_NOTICES.md`](THIRD_PARTY_NOTICES.md) 与 [`LICENSE`](LICENSE)。
