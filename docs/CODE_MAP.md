# 代码地图（CODE_MAP）

> 行号以 handoff/code 为准（加了注释后的行号；函数名是稳定锚点，行号可能随改动漂移）。
> 所有 `.cs` 文件头都有职责说明与修改入口注释。

## 1. 工程总览

- 语言/框架：C# 11 / WPF / .NET Framework 4.8（SDK 风格 csproj，`TargetFramework=net48`，`PlatformTarget=x86`）。
- 程序集名：`Sideband`；入口 `App.Main()`（`src/Sideband/App.cs:628`）。
- 命名空间统一 `Sideband`；SDK 风格工程自动编译 `src/Sideband/*.cs`，新增 `.cs` 直接放进该目录即可（新增图片/字体须在 `src/Sideband.csproj` 的 `<Resource>` 中登记）。
- 主程序有两种运行形态：开发版 `Sideband.exe`、分发版改名 `Sideband-compat-01-荒坂.exe`（依赖同目录 `.exe.config`）。

### 数据流简图

```
QQ 桌面端 (UIA)  ──▶ QQ.cs Scan/Read ──▶ Changes.cs 去重 ──▶ App.ProcessRows/Receive
OneBot v11 WS    ──▶ LocalBridge.cs ───────────────────────▶ App.Receive
                                                               │
                      ┌────────────────────────────────────────┼─────────────────────────┐
                      ▼                                        ▼                         ▼
              侧边栏面板 Panel.xaml                      桌宠 Pet.cs                托盘/设置 App.Options
              (App.FloatingRow/Session/...)        (DesktopPet.Alert/Say/...)     (automation.json / ai.json)
                                                               ▲
                                 摩羯对话窗口 CapriChatWindow ─┘  AiReply 把回复显示到气泡
                                   ├─ DeepSeekClient (Ai.cs)   ── HTTPS ─▶ api.deepseek.com
                                   └─ ClaudeCodeClient (Ai.cs) ── 子进程 ─▶ 本机 claude.exe（全权限）
```

## 2. 文件清单与职责

| 文件 | 行数约 | 职责 | 美术/产品常改点 |
|---|---|---|---|
| `src/Panel.xaml` | ~370 | 侧边栏主窗口完整布局与视觉资源 | 颜色、渐变、切角边框、水印、扫描线、输入框、发送键、消息卡片样式 |
| `src/Sideband/App.cs` | ~4195 | 入口、面板逻辑、动画、设置窗口、托盘 | `Options()` 设置窗口主题与布局；`FloatingRow` 消息卡片；`UpdateHud` 顶栏文字 |
| `src/Sideband/Pet.cs` | ~955 | 桌宠 Capri 窗口、贴图、动画、气泡、右键菜单、台词 | 贴图映射 `LoadSprites()`、气泡样式 `BuildVisual()`、台词数组、状态动作 |
| `src/Sideband/CapriChat.cs` | ~1050 | 对话窗口、角色档案窗口、独立窗口主题 | `CapriTheme` 样式字典、`CapriWindowChrome` 窗口壳、角色档案文案 |
| `src/Sideband/Ai.cs` | ~650 | AI 配置读写、DeepSeek 客户端、Claude Code 客户端、人格提示词 | `CapriProfile.SystemPrompt` / `ClaudePrompt` 人设提示词 |
| `src/Sideband/Automation.cs` | ~345 | 自动化设置/规则持久化、关键词自动回复引擎 | 默认快捷语 `DefaultQuickReplies()`、默认规则 `DefaultRules()` |
| `src/Sideband/QQ.cs` | ~1350 | 原版 QQ 的 UI Automation 扫描/读消息/发送 | 一般不动；QQ 改版才需适配 |
| `src/Sideband/Changes.cs` | ~205 | 会话列表尾消息快照对比 | 一般不动 |
| `src/Sideband/LocalBridge.cs` | ~465 | OneBot v11 正向 WebSocket 桥接 | 一般不动 |
| `src/Sideband/Session.cs` | ~130 | 侧边栏单个会话状态 | — |
| `src/Sideband/Row.cs` | ~110 | 会话列表行数据模型 | — |
| `src/Sideband/ChatLine.cs` | ~28 | 单条消息数据模型 | — |
| `src/Sideband/Delivery.cs` | ~31 | 发送结果模型 | — |
| `src/Assets/*.png` | — | 角色立绘 5 张、荒坂 Logo 2 张、图标 | 见 `CHARACTER_ART_GUIDE.md` |
| `src/Assets/Fonts/*.ttf` | — | Blender Pro Book / Bold 官方风格字体 | 见 `UI_THEME_GUIDE.md` |
| `tools/make_capri_states.py` | ~385 | 由 `capri-official.png` 生成 happy/glitch/sleep/alert 贴图 | 表情、光效、故障花纹、碎片坐标 |
| `tools/make-assets.py` | ~80 | 生成/处理荒坂 UI 图像资源 | Logo、HUD 素材 |
| `tools/make_dist.py` | ~115 | 打运行包与源码包、写使用说明 | 发布说明文字、包内目录名 |

## 3. App.cs 关键锚点（`src/Sideband/App.cs`）

| 位置/行 | 成员 | 说明 |
|---|---|---|
| `Main()` ~628 | 程序入口 | 单实例互斥 `Local\QQ-Sideband-tray`；**强制 `RenderMode.SoftwareOnly`**（性能约束，见 UI 指南） |
| `Init()` ~668 / `Start()` ~809 | 初始化与启动 | 读取配置、初始化托盘（预览侧边窗/设置/暂停/退出）、新建 `DesktopPet`、定时扫描 QQ |
| `SyncPet()` ~941 | 桌宠开关同步 | `automation.PetEnabled` 控制 `DesktopPet` 创建/销毁 |
| `ProcessRows()` ~1020 / `Receive()` ~1050 | 消息流入 | 新消息触发通知、未读、自动回复；调用 `pet?.Alert(row.Name)` 让摩羯警戒 |
| `Select()`/`Send()` ~1298/`DeliverCore()` | 会话与发送 | 侧边栏选中会话、发送消息（QQ 或 OneBot） |
| `Options()` ~1468 | 设置窗口 | 内嵌 XAML 样式字典 `optRes`；分栏构造；底部“保存设置”按钮回调集中保存所有设置 |
| `AddAiSettings()` ~2512 | 摩羯 AI 分栏 | 启用开关、接口地址、模型、API Key、Claude Code 开关与路径、测试连接、查看角色档案 |
| `AddBridgeSettings()` ~2725 | OneBot 分栏 | 端口/QQ 号/访问令牌 |
| `InitMotion()` ~3114 / `MotionFrame()` ~3290 | 动画 | 开场入侵、关闭故障、面板动画帧 |
| `UpdateHud()` ~3603 | HUD | 顶栏标题、模式、联系人、计数等文字更新 |
| `FloatingRow` ~130 | 消息卡片 | 侧边栏消息的发送方/正文/渐变边框/偏移阴影 |
| `Palette`/`Color()`/`DisplayBold`/`DisplayBook` | 主题基础 | 颜色缓存与 Blender Pro 字体加载 |

## 4. Pet.cs 关键锚点（`src/Sideband/Pet.cs`）

| 位置/行 | 成员 | 说明 |
|---|---|---|
| 顶部数组 | `ClickLines` / `DoubleLines` / `IdleLines` / `SleepLines` / `AlertLines` | 桌宠各状态随机台词，直接改字符串即可 |
| `PetState` ~36 | 枚举 | `Idle / Happy / Hack / Sleep / Alert` |
| `StateCode()`/`StateName()` ~227 | 状态英文码/中文名 | 气泡、菜单、档案显示用（IDLE/SMILE/HACK/SLEEP/ALERT） |
| `LoadSprites()` ~270 | 贴图映射 | 五个状态 → `Assets/capri-*.png` |
| `SetState()` ~279 | 状态切换 | 切换 `sprite.Source`、更新气泡右上状态码与菜单状态文字 |
| `BuildVisual()` ~301 | 视觉树 | 立绘 Image 144×236.16、气泡（CAPRI//カプリ 标题 + 切角边框）、阴影、Zzz、故障条 |
| `BuildMenu()` ~474 | 右键菜单 | 和摩羯对话 / 摩羯角色档案 / 互动一下 / 隐藏桌宠 / 打开荒坂终端设置 |
| `OpenMenu()` ~535 | 菜单弹出 | `menuWidth=222`、`menuHeight` 需与菜单项数量同步 |
| `BuildWindow()` ~557 | 鼠标交互 | 左键拖动/单击 `React()`/双击 `DoubleReact()`，右键弹菜单；窗口 196×300 Topmost |
| `React()` ~687 | 单击开心 | Happy 状态 2.3s + 小跳 + 随机 `ClickLines` |
| `DoubleReact()` ~700 | 双击入侵 | Hack 状态 2.6s + 大跳 + 旋转 + 故障条 |
| `AiReply()` ~712 | AI 回复展示 | 对话窗口收到回复后调用：Happy + 跳 + 气泡显示（超过 72 字截断） |
| `Alert()` ~742 | 新消息警戒 | Alert 状态 2.5s + 跳 + 气泡提示发件人 |
| `Frame()` ~773 | 33ms 逐帧动画 | 状态到期、休眠计时、跳跃物理、旋转、呼吸/摇摆、故障条衰减 |
| `Dispose()` ~937 | 释放 | 关闭窗口、停定时器、释放托盘资源 |

## 5. CapriChat.cs 关键锚点（`src/Sideband/CapriChat.cs`）

| 位置/行 | 成员 | 说明 |
|---|---|---|
| `CapriTheme` ~28 | 窗口资源字典 | 颜色工具 `B(hex)`；XAML 内样式：TextBox、ScrollBar、`CTGhost`、`CTPrimary`、`CTClose` |
| `CapriWindowChrome` ~232 | 窗口外壳工具 | `GlowBack()` 外发光描边、`MainFrame()` 渐变主边框与暗底、`HazardLine()` 红黑警示条、`BuildHeader()` 可拖动标题栏、`SectionBar()` 分节标题、`CreateWindow()`/`RootShell()` |
| `CapriChatWindow` ~440 | 对话窗口 | 430×570；静态 `History` 保存最近 40 轮，气泡渲染 `AppendBubble`，状态栏 `RefreshStatus` |
| `CapriChatWindow.Send()` ~724 | 发送主流程 | Enter/按钮触发：校验配置 → Claude 分支（`ClaudeCodeClient.RunAsync` + 保存 session）或 DeepSeek 分支（带最近 12 轮）→ 追加回复 → `pet?.AiReply(reply)` |
| `CapriProfileWindow.Show()` ~829 | 角色档案窗口 | 470×660，内容：官方角色卡原文+译文、基础档案、剧集解读、五状态说明、AI 接入状态、版权声明 |

## 6. Ai.cs 关键锚点（`src/Sideband/Ai.cs`）

| 位置/行 | 成员 | 说明 |
|---|---|---|
| `AiSettings` ~27 | 配置模型 | 字段：Enabled/BaseUrl/Model/ApiKey/**UseClaude/ClaudePath/ClaudeSession**；`Load()`/`Save()` 读写 `ai.json` 与 DPAPI `ai-key.dat`；**写入无 BOM，读取 `TrimStart('﻿')`** |
| `DeepSeekClient` ~171 | DeepSeek/OpenAI 兼容 | `Endpoint()` 拼接 `/chat/completions`；`ChatAsync()` 组装 messages（system + 历史），temperature 0.9 / max_tokens 400；`FriendlyError()` 中文错误 |
| `ClaudeCodeClient` ~343 | 本机 Claude Code | `Discover()` 定位 claude.exe；`RunAsync()` 首轮 `--session-id`、后续 `--resume`；参数 `-p --output-format json --dangerously-skip-permissions --max-turns 25 --append-system-prompt`；5 分钟超时、可取消；解析 JSON 的 `result/session_id/is_error` |
| `CapriProfile` ~620 | 人格提示词 | `SystemPrompt`（DeepSeek）与 `ClaudePrompt`（Claude Code：强调拥有 Claude Code 工具权限、可控制电脑） |

## 7. 常见改动配方

- **加一个设置项**：在 `App.Options()` 的分栏方法（如 `AddAiSettings`）里加控件；在对应 `save*` 委托里校验/持久化；如需新配置字段，改 `AutomationSettings`（automation.json）或 `AiSettings`（ai.json）。注意顶部标题 TextBlock（FontSize 16 + Bold）会被自动包装成带红条的分节标题。
- **加一条桌宠台词**：在 `Pet.cs` 顶部对应 `*Lines` 数组追加一行；若要新增动作/状态，同步改 `PetState`、`StateCode`、`StateName`、`LoadSprites`、`SetState`、`Frame`。
- **加一个右键菜单项**：`Pet.BuildMenu()` 里 `AddMenuItem(panel, "标题", 回调)`，并把 `OpenMenu()` 的 `menuHeight` 增加约 28~30。
- **换/加 AI 供应商**：仿 `DeepSeekClient` 写客户端（OpenAI 兼容可直接改 BaseUrl/Model），在 `CapriChatWindow.Send()` 的 `RefreshStatus()` 与分支处扩展；新配置字段加进 `AiSettings`。
- **改角色档案文字**：`CapriProfileWindow.Show()` 里 `AddRow`/`AddPara` 的文本；状态说明在「状态 / 表情档案」小节。
- **改消息卡片外观**：`App.FloatingRow`（构造与 `SignalMotion`）控制边框、渐变、偏移阴影、信号条动画。
