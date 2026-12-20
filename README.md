# TouchCraft

**Windows 精准触摸板手势自定义工具（0.2.4）**

左缘上下滑调音量、右缘上下滑调亮度、上缘左右滑视频进度、四角长按、**四向 + 四对角向内滑**、**三指捏合**、**双指轻点 / 长按 / 滑动 / 捏合**——每一条都能在界面里改。运行期间自动接管冲突的 Windows 系统手势，退出时自动恢复。

> TouchCraft 不是内核驱动：它用 Raw Input（`RIDEV_INPUTSINK`）旁听 Precision Touchpad 的 HID 报告。Windows 自带的精准触摸板驱动继续负责光标、滚动和点击；不替换驱动、不需要管理员、不改系统文件。系统手势接管只改当前用户的触摸板设置，并保存快照用于恢复。

## 功能

- **4 条边缘（沿边滑）**：单指从边缘带内起手、沿边滑动 → 连续调节（音量 / 亮度 / 视频进度 / 窗口贴边 / 自定义按键对）。`step_mm` 是每档需要的滑动距离，`amount` 是每档幅度。
- **4 条边缘（向内滑）**：从一条边的中段（宽 6mm 的边缘带内，且不在相邻边的带内）起手，垂直于边向内滑 ≥ `inward_threshold_mm`（默认 8mm）→ 触发一次。方向：左缘→右、右缘→左、上缘→下、下缘→上。
- **4 个角落（长按）**：单指落在角落 12mm 见方内、按住基本不动到 `corner_hold_ms`（默认 450ms）→ 触发绑定动作。角落同时也是边缘的起点：沿边滑走会走边缘手势，不会触发长按。
- **4 个角落（对角向内滑）**：单指从角落 12mm 见方内起手，朝中心方向斜滑；两轴位移都 ≥ `drag_threshold_mm`、长短轴比 ≤ 2:1、斜向距离 ≥ `diagonal_threshold_mm`（默认 10mm）→ 触发一次。轴向占优的斜滑仍按原「沿边滑」处理。
- **三指捏合**：三指向内收拢 / 向外张开 → 各绑一个动作（默认向内 = 截屏）。
- **双指手势**：双指轻点、双指长按、双指上/下/左/右滑、双指捏合内/外，共 8 个触发 id。默认：轻点 = 右键、长按 = 剪贴板历史、捏合 = 缩小 / 放大；**双指上下左右滑默认留空，原生双指滚动保持可用**（双指捏合不会关闭原生滚动）。只有手动绑定 `swipe2_*` 才会接管原生双指滚动。
- **自动接管系统手势**：运行时关闭冲突的 Windows 内置触摸板手势（三/四指手势、双指缩放、双指轻点；绑定了双指滑动/捏合时还会接管双指滚动），退出时恢复原值；崩溃/强杀后下次启动先恢复再重新接管。详见下文。
- **界面里改完即存**：实时触点、区域高亮、事件列表、动作下拉框、步进/幅度微调。右侧绑定列表共 26 项，可滚动；右下角有接管开关与实时状态、**「开机自启」与「启动时最小化到托盘」选项**。**自定义动作也在界面里直接改**：自定义快捷键、运行程序/打开文件（命令 + 参数两行）、连续自定义按键对（上/右滑键、下/左滑键两个输入框）。**滚轮防误触**：在已收起的下拉框或步进/幅度数字框上滚轮只滚动列表，不会改变已选动作或数值（下拉列表展开时仍可滚轮选项目）。
- **托盘常驻**：左键打开设置；右键菜单有 暂停手势 / 开机自启 / 打开配置文件夹 / 打开 Windows 触摸板设置 / 退出。关闭窗口只是隐藏到托盘。
- **动作**：系统音量键（带 Windows 原生 OSD）、WMI 调亮度（自己的右下角亮度条）、←/→ 调进度、Win+Shift+S 截屏、Win+Tab 任务视图、Win+D 显示桌面、Win+Ctrl+←/→ 切换虚拟桌面、Win+L 锁屏、鼠标右键；**新增 36 个常用系统/高级预设**：文件资源管理器、Windows 设置、任务管理器、运行对话框、终端、计算器、记事本、Windows 搜索、快速设置、通知中心、剪贴板历史、表情符号、切换窗口（Alt+Tab）、最小化所有窗口、最大化/最小化当前窗口、窗口贴左/贴右、关闭标签页、新建窗口、剪切、全选、重做、保存、查找、打印、刷新、全屏；**分屏布局（Win+Z）、投影/投屏（Win+P）、Xbox Game Bar、录屏（Win+Alt+R）、语音输入（Win+H）、屏幕键盘（Win+Ctrl+O）、放大镜（Win++）、连接（Win+K）**；以及任意自定义快捷键、运行程序/打开文件或 URL。
- **低权限自动提权 + 降级**：以 Low 完整性启动且接管开启时，自动请求 UAC 以管理员身份重启（取消则继续低权限运行，界面提示并给出「以管理员重启」链接）；新启动的 Medium/High 实例会接管并让旧的（含低权限）实例优雅退出，管理员运行不再被旧实例拦住。

## 默认手势（共 26 项）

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
| 右下角长按 450ms | `corner_bottom_right` | 未设置（唯一留空的默认项，防手掌误触） |
| 三指捏合 · 向内 | `pinch3_in` | 截屏（Win+Shift+S） |
| 三指捏合 · 向外 | `pinch3_out` | 文件资源管理器（Win+E） |
| 双指轻点 | `tap2` | 鼠标右键点击（替代被接管的系统双指轻点右键） |
| 双指长按 | `hold2` | 剪贴板历史（Win+V） |
| 双指上滑 | `swipe2_up` | 未设置（保留原生双指滚动） |
| 双指下滑 | `swipe2_down` | 未设置（保留原生双指滚动） |
| 双指左滑 | `swipe2_left` | 未设置（保留原生双指滚动） |
| 双指右滑 | `swipe2_right` | 未设置（保留原生双指滚动） |
| 双指捏合 · 向内 | `pinch2_in` | 缩小（Ctrl+-） |
| 双指捏合 · 向外 | `pinch2_out` | 放大（Ctrl++） |

> 除右下角长按（防手掌误触）和双指上下左右滑（保留原生双指滚动）外，所有手势都有默认动作。已有旧配置里**未设置**的项会自动补上新默认（已经手动选过的动作保留），缺失的新触发键也按默认补齐。边缘带默认 6mm 宽：**手指要先落在带内再滑**；从中间滑到边缘不算。沿边滑、向内滑、对角内滑在第一次识别后都会独占本次触摸，只触发一个。向内滑（四向和对角）识别时会冻结光标直到抬手。双指手势的默认阈值：滑动 12mm、轻点 300ms、长按 500ms、容差 4mm；捏合复用 `pinch_*` 阈值。

## 安装与运行

**推荐用安装好的副本：双击桌面快捷方式 `TouchCraft`**，或运行：

```
%LOCALAPPDATA%\Programs\TouchCraft\TouchCraft.exe
```

- 安装位置：`%LOCALAPPDATA%\Programs\TouchCraft\`，桌面和开始菜单各有一个 `TouchCraft.lnk`。`install.ps1` 负责复制文件并建快捷方式；重新运行 `build.ps1` 会自动调用它。
- **不要直接运行工作区 `dist\TouchCraft\TouchCraft.exe` 作为日常使用**：这个工作区目录及其子文件带有 Windows 的 **Low 完整性标签**（`icacls` 可见 `Mandatory Label\Low Mandatory Level`），从那里启动的任何 EXE 都会以 Low 完整性运行。后果：写 `%APPDATA%` 被拒（配置/日志退回 EXE 同目录的 `TouchCraftData\`）、WMI 调亮度被拒（“拒绝访问”）、HKCU 系统手势接管被拒。之前 0.1.0 的日志里亮度一直报错就是这个原因，不是亮度代码坏了。
- 已安装副本在普通目录下继承正常的 Medium 完整性；`install.ps1` 会检查 exe 不再带 Low 标签。若你从别处启动却看到界面底部红字「低权限运行…」，请改用桌面快捷方式。
- 本机已装 .NET 10 Desktop Runtime；其他机器需要安装 .NET 10 Desktop Runtime（或自行发布自包含版本）。
- 若弹出“打开文件 - 安全警告”：点「运行」。这是未签名程序的常规提示。
- 关闭设置窗口后它留在托盘继续工作；退出用托盘右键 → **退出 TouchCraft**（会自动恢复系统手势）。

调试参数：`TouchCraft.exe --probe 8 --probe-out report.txt --config probe.json` 只监听 8 秒、不执行动作、也不改系统手势，把设备信息和帧写到报告里；`--config <path>` 用指定配置文件；`--tray` 启动时不显示窗口；`--auto-exit <秒>` 到时自动走正常退出流程（自动化验证用）。

## 系统手势自动接管（0.2.0 新增）

设置窗口右下角勾选框「运行时接管冲突的系统手势（退出后自动恢复）」（JSON：`takeover_system_gestures`，默认 `true`）。**接管是按当前绑定动态计算的**：

| 何时接管 | 关闭的系统手势 | 生效方式 |
|---|---|---|
| 接管开关打开 | Windows 三指/四指点按与滑动（`ThreeFingerTapEnabled`、`ThreeFingerSlideEnabled`、`FourFingerTapEnabled`、`FourFingerSlideEnabled` → 0） | 写 HKCU `…\PrecisionTouchPad` + 通过 `IImmersiveSettingsCache.OnSettingChanged` 通知 Explorer 重新读取设置缓存 |
| 绑定了 `pinch3_in/out` 或 `pinch2_in/out` 任意一项 | 双指捏合缩放（`ZoomEnabled` → 0） | 文档化 API `SystemParametersInfo(SPI_SETTOUCHPADPARAMETERS)`（Win11 24H2+，立即生效） |
| 绑定了 `swipe2_up/down/left/right` 或 `pinch2_in/out` 任意一项 | 双指滚动 / 平移（`PanEnabled` → 0） | 同上；**注意这会关闭原生双指滚动** |
| 绑定了 `tap2`（默认绑定右键） | Windows 双指轻点（`TwoFingerTapEnabled` → 0），由 TouchCraft 的 `tap2` 发送右键 | 同上 |

默认绑定下：三/四指手势、双指缩放、系统双指轻点被接管；**双指滚动（PanEnabled）保持系统原生**（因为 `swipe2_*` 默认留空；`pinch2_*` 捏合不会关闭滚动）。界面底部状态会显示「已接管：三/四指手势、双指缩放、双指轻点（退出后自动恢复）」。

- **退出即恢复**：`Apply` 前把原值（含原 DWORD、是否存在）写入配置文件同目录的 `takeover-backup.json`。正常退出（托盘退出、`--auto-exit`）恢复原值并删除备份。若上次被强杀/崩溃，下次启动先读取备份恢复，再重新接管。
- **只恢复仍是自己改过的值**：恢复时若某个开关仍处于我们写入的“关闭”状态才还原；如果你在运行期间手动到 Windows 设置里改过某项，会尊重你的新选择。`tap2` 的右键由 TouchCraft 用 `SendInput` 发送，所以关闭系统双指轻点后右键仍可用。
- **接管范围是整套功能开关**：只要接管打开，三/四指手势一定被关闭（因为有三指捏合等）；双指缩放/滚动/轻点则取决于对应绑定是否存在。修改绑定时会重新计算并切换接管计划。想完全不用接管：取消勾选即可，恢复原先保存的系统设置。
- **技术要求**：`SPI_SETTOUCHPADPARAMETERS` 需要 Win11 24H2+（本机 Insider 26340 实测可用；旧系统会退回只写注册表并提示需要重新登录）。三/四指手势没有公开 Setter，使用注册表 + Explorer 的 `IImmersiveSettingsCache` COM 通知（未文档化、setting id 随版本变动，所以广播 0x00–0x5F 一段 id 让 Explorer 重读注册表）；若 COM 通知不可用，注册表改动仍保留，但需要重启资源管理器/重新登录才生效，状态栏会显示原因。
- **绑定双指滑动会关闭系统双指滚动**：若你绑定了 `swipe2_*`，运行时原生滚动被接管（`PanEnabled=0`），双指滑动只触发你的动作；退出后自动恢复。**`pinch2_*` 双指捏合不再关闭滚动**（0.2.4 起），默认只绑定捏合缩放/长按/轻点，因此原生双指滚动保持可用；若想恢复系统原生双指缩放，解绑 `pinch2_*` 与 `pinch3_*`，或关闭接管开关。

## 配置位置

- 优先：`%APPDATA%\TouchCraft\config.json`，日志 `touchcraft.log` 与 `takeover-backup.json` 同目录。
- 如果该目录当前不可写（低权限/受限终端），自动退到 EXE 同目录 `TouchCraftData\config.json`（此模式下无法接管系统手势，界面会提示低权限）。
- 界面按钮：打开配置文件、重新加载、恢复默认。手动改完 JSON 后点「重新加载」。
- 示例：`config.example.json`（即默认配置）。

### 顶层字段

| 字段 | 默认 | 含义 |
|---|---|---|
| `enabled` | `true` | 总开关 |
| `freeze_cursor` | `true` | 边缘滑动/向内滑期间用 ClipCursor 把光标钉在 1×1 px，避免手势时指针乱跑 |
| `edge_width_mm` | `6` | 边缘带宽度（mm）；也是四向向内滑的起手带宽度 |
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
| `start_minimized` | `true` | 开机自启时只启动到托盘（不显示设置窗口）；在界面右下角勾选「启动时最小化到托盘」即可切换 |
| `pad_width_mm` / `pad_height_mm` | `120` / `75` | 触控板实际尺寸，用于把 HID 坐标乘以系数换算成 mm；可按你的板子微调 |
| `pinch_in_ratio` / `pinch_out_ratio` | `0.78` / `1.24` | 三指/双指捏合：平均间距缩小到 78% / 放大到 124% 时触发 |
| `pinch_min_delta_mm` | `2.5` | 捏合平均间距至少变化这么多 mm |
| `pinch_max_drift_mm` | `4.5` | 捏合时质心漂移上限；超过则锁定为滑动，本触摸周期不再判捏合 |
| `bindings` | — | 触发 id → 动作，见下 |

### 动作（`bindings.<id>` 里的 `type`）

| `type` | 字段 | 说明 |
|---|---|---|
| `none` | — | 不绑定 |
| `adjust` | `target`, `step_mm`, `amount`, `reverse`；`target=custom` 时用 `up`/`down` | 连续调节。`target`: `volume`（每档按 amount 次音量键）、`brightness`（每档 amount 个百分点）、`seek`（每档 amount 次方向键）、`custom`（每档发送 `up` 或 `down` 快捷键）。`reverse` 反转方向。 |
| `preset` | `name` | 内置动作，见下 |
| `keys` | `keys` | 任意快捷键，例如 `ctrl+alt+t`、`win+e`、`f5`、`ctrl+plus` |
| `run` | `command`, `args` | 启动程序 / 打开文件或 URL。也可写成 `command: "notepad.exe|C:\\note.txt"`，冒号后是参数；支持 `%VAR%` 环境变量 |

触发 id：`edge_left`、`edge_right`、`edge_top`、`edge_bottom`、`corner_top_left`、`corner_top_right`、`corner_bottom_left`、`corner_bottom_right`、`pinch3_in`、`pinch3_out`、`inward_left`、`inward_right`、`inward_top`、`inward_bottom`、`inward_top_left`、`inward_top_right`、`inward_bottom_left`、`inward_bottom_right`、`tap2`、`hold2`、`swipe2_up`、`swipe2_down`、`swipe2_left`、`swipe2_right`、`pinch2_in`、`pinch2_out`。

内置 `preset`：`play_pause`、`mute`、`volume_up`、`volume_down`、`prev_track`、`next_track`、`prev_desktop`、`next_desktop`、`screenshot`、`task_view`、`show_desktop`、`lock`、`touchpad_settings`、`right_click`、`copy`、`paste`、`undo`、`new_tab`、`reopen_tab`、`close_window`、`next_tab`、`prev_tab`、`browser_back`、`browser_forward`、`zoom_in`、`zoom_out`；28 个系统/窗口/编辑预设：`file_explorer`、`settings`、`task_manager`、`run_dialog`、`terminal`、`calculator`、`notepad`、`windows_search`、`quick_settings`、`notifications`、`clipboard`、`emoji`、`alt_tab`、`minimize_all`、`maximize_window`、`minimize_window`、`window_left`、`window_right`、`close_tab`、`new_window`、`cut`、`select_all`、`redo`、`save`、`find`、`print`、`refresh`、`fullscreen`；8 个高级预设：`snap_layouts`（分屏布局 Win+Z）、`project`（投影 Win+P）、`game_bar`（Win+G）、`screen_record`（Win+Alt+R）、`voice_typing`（Win+H）、`touch_keyboard`（Win+Ctrl+O）、`magnifier`（Win++）、`connect`（Win+K）。

### 在界面里直接自定义

每个手势行的动作下拉框最前面是「未设置」「自定义快捷键…」「运行程序 / 打开文件…」（连续手势是「未设置」「自定义按键对…」…）：

- **自定义快捷键**：选中后出现输入框，直接填如 `ctrl+alt+t`、`win+e`、`f5`。
- **运行程序 / 打开文件**：第一行填程序/文件/URL（如 `notepad.exe`），第二行「参数」单独填（如 `C:\note.txt`）；两行都可直接改。
- **自定义按键对（连续手势）**：选中后行会自动变高，出现「上滑 / 右滑按键」和「下滑 / 左滑按键」两个输入框，以及步进 mm/档；例如 `volume_up` / `volume_down`，或 `win+right` / `win+left`。
- 修改即时保存；列表按 DPI 正确缩放并自动重排展开的行。手动编辑 JSON 后点「重新加载」。

快捷键写法：`ctrl` / `shift` / `alt` / `win` 加 `+`；支持 `a-z`、`0-9`、`f1-f24`、`enter`、`esc`、`tab`、`space`、`backspace`、`delete`、`insert`、`home`、`end`、`pageup`、`pagedown`、四个方向键、`plus`、`minus`、`comma`、`period`、`slash`、`backtick`、`lbracket`、`rbracket`、媒体/音量键名（`volume_up`、`mute`、`next_track` 等）。

## 冲突与限制（重要）

- **仍只是旁听 Raw Input，不能阻止 Windows 自己的手势识别**；所以 0.2.0 用「接管开关」把冲突的系统手势暂时关掉。若关闭接管，三/四指手势、双指缩放/滚动会与你的绑定同时触发。接管后仍可能有个别系统行为（如单指点击、惯性滚动）不受 TouchCraft 控制。
- **双指滑动与系统双指滚动重叠，双指捏合不会**：绑定任意 `swipe2_*` 会触发双指滚动接管（`PanEnabled=0`），原生双指滚动在该模式下不可用，退出 TouchCraft 后恢复；0.2.4 默认留空 `swipe2_*`，原生双指滚动保持可用。`pinch2_*` 不再关闭原生滚动。
- **四向向内滑 vs 沿边滑**：只有从边的中段起手（不在相邻边 6mm 带内）才判向内滑；从角上沿边滑仍是原沿边连续手势。**对角内滑 vs 沿边滑**：对角滑要求长短轴比 ≤ 2:1；轴向明显占优（如左上角主要向右滑）仍走沿边滑。**对角内滑 vs 角落长按**：移动超过 1.5mm 就取消长按；未达对角阈值不会误触发长按。
- **双指轻点的实现**：两指落下并在 `two_tap_ms` 内抬起且移动/间距变化 ≤ 容差时触发 `tap2`（默认发送鼠标右键）。系统 `TwoFingerTapEnabled` 被接管关闭，所以不会双右键；若关闭接管则会双触发。
- 只支持 **Precision Touchpad**（设备管理器显示 “HID-compliant touch pad”）。老式 PS/2 或纯厂商驱动触控板不行。
- 亮度只走 WMI（`root\WMI` → `WmiMonitorBrightnessMethods`）：内屏没问题，外接显示器/部分远程桌面不行；失败时提示“亮度调节失败：WMI 拒绝访问或屏幕不支持”，经典 WMI 不行时自动改用 PowerShell `Invoke-CimMethod` 重试。**低权限运行时直接提示“当前以低权限运行，无法调亮度：请从桌面快捷方式启动 TouchCraft”，不再反复尝试和刷错误。**
- 本机的触摸板只上报 **4 个触点槽**，没有五指手势；三指捏合与双指手势可用。
- 引擎支持“物理按键取消当前触摸”，但当前没有把触摸板集成物理按键的点击接进取消逻辑（状态里的 `Button` 恒为 false）。
- 视频进度是发送方向键，不是直接 seek 播放器；若播放器不响应 ←/→，可把 `edge_top` 改成 `keys` 绑定或 `run` 调用播放器命令行。截图动作依赖 Snipping Tool 的 Win+Shift+S 热键。
- 三/四指系统手势的即时生效依赖未文档化的 `IImmersiveSettingsCache` 通知（见上）；不同 Windows 版本若改了接口/ID，可能退回「写注册表但需重新登录生效」。`SPI_SETTOUCHPADPARAMETERS` 需要 Win11 24H2+。
- 触控板尺寸/边缘宽度/各阈值都是估算值，若你的实际触控板尺寸不同，请调 `pad_width_mm` / `pad_height_mm`；阈值都在界面或 JSON 里可改。

## 已验证 / 待上手确认（2026-12-20）

已验证：

- 验证环境：Windows 11 Pro Insider Preview 26340（x64）；HID 精准触摸板 `HID\UNIW0001&COL02`（VID_093A），逻辑范围 1416×856，4 个手指槽（ReportId 1），29 字节输入报告，带 ScanTime、无 ContactCount（按整包=整帧处理）。`RegisterRawInputDevices(usage 0x0D/0x05, RIDEV_INPUTSINK)` 成功。
- **合成帧自测 140 项全部通过**（`TouchCraft.Tests`）：边缘、角落、三指捏合与防误判、物理键取消、配置/JSON 容错、四向/对角向内滑阈值与一次性、双指轻点/长按/四向滑动/捏合/仅平移不误判捏合、手指数变化不重启双指手势、默认绑定、系统与高级预设/快捷键解析、缺失触发键自动补默认等。
- **真实动作冒烟 8 项全部通过**（从 `%LOCALAPPDATA%\Programs` 的普通目录运行，Medium 完整性）：WMI 亮度 +4% 与恢复、音量加减、无效输入报错。说明之前的亮度失败确由 Low 完整性导致；安装后的副本亮度正常。
- **系统手势接管集成测试 17 项全部通过**（`TouchCraft.TakeoverTest`，真实 HKCU + SPI + Explorer COM）：Apply 后 7 个注册表值全为 0、SPI 的 zoom/pan/twoFingerTap 位清零、快照文件生成；Restore 后注册表逐项（含“原本不存在”）与 SPI 标志全部回到基线；模拟崩溃（Apply 不 Restore）后新实例 `RecoverIfNeeded` 完整恢复；只接管三/四指时不动缩放/滚动/轻点。
- **安装副本端到端**：从 `%LOCALAPPDATA%\Programs\TouchCraft\TouchCraft.exe` 启动，日志 `integrity: Medium (0x2000)`、接管 `active=True`；运行期间注册表 `ThreeFingerTap/Slide`、`FourFingerTap/Slide`、`ZoomEnabled`、`TwoFingerTapEnabled` 为 0；自动正常退出后全部恢复为原值，`takeover-backup.json` 删除。
- **管理员运行接管旧实例**：实测在低权限/普通实例运行时，以管理员身份启动的新实例日志 `integrity: High (0x3000)`，通过 `ExitForHandover` 让旧实例优雅退出并恢复系统手势，然后自己接管（`active=True`）；用户随后实测右缘亮度手势成功（日志 `ACTION edge_right: 亮度 …%`）。低权限启动时的自动提权入口与「以管理员重启」链接已实现。
- **界面自定义**：隔离预览（独立实例、不接管系统、不改用户配置）截图确认「自定义按键对」展开为两行输入框（上滑/右滑键、下滑/左滑键）、「运行程序 / 打开文件」展开为命令 + 参数两行；行高随 DPI 正确缩放并自动重排。

**还需要你上手确认的：**

1. 真实手指触摸 → HID 报文 → 新老手势 → 动作的完整链路（我无法替你按触摸板）：重点试 8 个向内滑（四向+对角）、双指轻点右键、双指长按/滑动/捏合，以及三指捏合截屏。
2. **系统三/四指手势是否确实被即时接管**：注册表写入、Explorer COM 通知（0x00–0x5F 共 96 个 id 返回 S_OK）与退出恢复已自动验证；但“关闭后手指做三指上滑/下滑是否真的不再触发任务视图/桌面切换”需要你实际比划确认。若仍触发，说明该 Windows 版本改了未文档化接口，请告诉我（可临时关闭接管开关或改用「设置 → 触摸板」手动关）。双指缩放/滚动/轻点走的是文档化 SPI API，已读回验证。
3. 各手势阈值是否顺手（`inward_threshold_mm`、`diagonal_threshold_mm`、`two_swipe_distance_mm`、`two_tap_ms`、`two_hold_ms` 等）。
4. 0.2.4 已恢复默认原生双指滚动：`swipe2_*` 默认留空，`pinch2_*` 捏合不再关闭滚动；如果你重新绑定任意 `swipe2_*`，运行时仍会关闭原生滚动（退出恢复）。

## 目录

| 路径 | 内容 |
|---|---|
| `%LOCALAPPDATA%\Programs\TouchCraft\` | **已安装、可直接运行**的副本（`TouchCraft.exe` + 依赖 + 文档） |
| 桌面 / 开始菜单 `TouchCraft.lnk` | 指向已安装副本的快捷方式 |
| `dist\TouchCraft\` | 工作区里的发布构建（带 Low 完整性标签，不建议日常直接运行） |
| `TouchCraft\` | 主程序（C# .NET 10 WinForms） |
| `TouchCraft\TouchpadSource.cs`、`Native.cs` | PTP HID 枚举/报文解析/Raw Input（基于 EdgePad 的 MIT 代码改写） |
| `TouchCraft\GestureEngine.cs` | 纯手势状态机：边缘滑 / 角落长按 / 向内滑 / 对角内滑 / 三指捏合 / 双指手势（合成帧可测，不含 Win32） |
| `TouchCraft\SystemGestureTakeover.cs` | 系统手势接管：SPI 标志、注册表快照/恢复、Explorer 缓存通知、崩溃恢复 |
| `TouchCraft\IntegrityLevel.cs` | 当前进程完整性级别检测（低权限降级提示） |
| `TouchCraft\ActionExecutor.cs`、`Hotkeys.cs` | 动作执行、快捷键解析与 SendInput、亮度 WMI + CIM 回退、鼠标右键 |
| `TouchCraft\SettingsForm.cs`、`BindingRow.cs`、`PadView.cs`、`ToastForm.cs`、`TrayApp.cs` | 设置界面、区域预览、托盘、提示条、后台服务、接管开关状态 |
| `TouchCraft.Tests\` | 140 项无硬件合成帧自测 |
| `TouchCraft.Smoke\` | 真实动作冒烟测试（会发音量键、±4% 亮度，最终回到原值） |
| `TouchCraft.TakeoverTest\` | 真实系统手势接管/恢复/崩溃恢复集成测试（临时改设置并恢复） |
| `install.ps1` | 复制到 `%LOCALAPPDATA%\Programs\TouchCraft` 并创建桌面/开始菜单快捷方式 |
| `tools\` | `dotnet-install.ps1`、窗口截图脚本 |
| `probes\` | SPI/COM 诊断脚本（开发用） |
| `refs\` | 参考项目源码（touch、EdgePad 等，只读对照用） |
| `build.ps1` | 一键构建 + 测试 + 冒烟 + 接管集成测试 + 发布 + 安装 |
| `NuGet.Config` | 指向 nuget.org 的还原源 |
| `dotnet\` | 本地 .NET SDK 10.0.405（不污染系统） |

## 构建 / 测试

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

脚本会设置工作区内的 `DOTNET_CLI_HOME` / `NUGET_PACKAGES` / `TMP`，构建主程序、跑 `TouchCraft.Tests`；然后**把 `TouchCraft.Smoke` 和 `TouchCraft.TakeoverTest` 复制到 `%LOCALAPPDATA%\Programs\…` 再运行**（因为工作区里的 exe 带 Low 标签，直接跑会被拒绝 WMI/注册表；复制到普通目录才等同于已安装应用），最后发布到 `dist\TouchCraft` 并调用 `install.ps1` 安装到 `%LOCALAPPDATA%\Programs\TouchCraft`。不想安装可加 `-SkipInstall`，不想跑冒烟/接管测试可加 `-SkipSmoke`。

单独运行合成帧测试：

```powershell
& .\TouchCraft.Tests\bin\Release\net10.0\TouchCraft.Tests.exe
```

## 实现要点

- `TouchpadSource`：SetupAPI 枚举 HID 接口，用 `HidP_GetCaps/GetValueCaps/GetUsageValue/GetUsages` 解析 PTP 集合（支持多 ReportId、多 LinkCollection 槽位、Hybrid 分帧拼包）；丢弃 (0,0)/(max,max) 伪触点；只注册 Usage Page 0x0D / Usage 0x05。
- `GestureEngine` 每次触摸只允许一个 owner。边缘滑动：起手 3mm、2:1 轴向偏置、6mm 未起手则本次触摸不再判边缘；滑出边缘带或手指数变化立即结束并解冻。角落长按：1.5mm 容差内静止到 `corner_hold_ms`。三指捏合：间距变化 ≥ `pinch_min_delta_mm`、质心漂移 < `pinch_max_drift_mm` 且漂移 ≤ 0.9×间距变化，明显平移后锁定。
- **四向向内滑**：起手点必须在该边缘 6mm 带内、且不在相邻边缘的 6mm 带内；内向位移 ≥ `inward_threshold_mm` 且 > 1.5×侧向位移；触发后 owner 独占、本次触摸不再响应其他手势；`freeze_cursor` 时从识别起冻结光标到抬手。在沿边滑候选已经起手时会先走沿边滑，不会再触发向内滑。
- **对角向内滑**：起手在 12mm 角落区；两轴都朝内、各 ≥ `drag_threshold_mm`、长短轴比 ≤ 2:1、斜距 ≥ `diagonal_threshold_mm`；owner 独占并冻结光标到抬手。移动超过 1.5mm 即取消角落长按候选，但不会阻止之后达到阈值的对角内滑；若先满足沿边滑（轴向 >2:1）则走沿边滑。
- **双指手势**：当恰有两指按下（可以是一指先落、第二指随后落）开始跟踪，本次触摸内手指数一旦离开 2 或曾出现 3 指就不再重启双指手势。记录质心、两指平均间距与按下时间；轻点在第一次抬手（n<2）时且 ≤ `two_tap_ms`、位移与间距变化在 `two_tap_slop_mm` 内触发；长按需静止到 `two_hold_ms`；滑动看质心位移 ≥ `two_swipe_distance_mm` 且主轴 >1.4×副轴；捏合看间距比例 ≤0.78 / ≥1.24、变化 ≥ `pinch_min_delta_mm`、质心漂移 ≤ 变化量×0.9 且 < `pinch_max_drift_mm`。触发后 owner 独占，本次触摸只发一个双指动作。
- 动作在单独的 worker 线程执行，不阻塞输入/UI；`ClipCursor` 冻结点在边缘/向内手势开始时取当前光标位置。
- `SystemGestureTakeover`：快照包含 7 个注册表原值（含不存在状态）与 SPI 读到的 zoom/pan/twofingertap 原布尔值；SPI 修改立即生效，三/四指标志写 0 后调用 Explorer 的 `IImmersiveSettingsCache.OnSettingChanged` 广播 0x00–0x5F；恢复时只还原仍处于我们写入状态的项，SPI 恢复后写回原 DWORD；`ProcessExit` 兜底恢复，启动时 `RecoverIfNeeded` 处理崩溃残留。
- 界面点阵图完全由配置里的 mm 数值绘制（`PadView`），可在 144 DPI 下正确缩放（显式缩放布局；字体用点单位跟随系统 DPI）。新触发高亮：向内滑映射到对应边缘/角落，双指手势映射到中心光晕。

## 第三方与许可

TouchCraft 自身以 MIT 许可发布。`TouchpadSource.cs`、部分 `Native.cs` 及三指捏合启发式来自 [EdgePad](https://github.com/lyfZhixing/edgepad)（MIT，© 2026 lyfZhixing）；边缘/角落状态机是 [touch](https://github.com/SumirSeth/touch) 的 `gestures.rs`（MIT）的 C# 移植；`System.Management` 来自 .NET 运行时（MIT）。详见 `THIRD_PARTY_NOTICES.md` 与 `LICENSE`。
