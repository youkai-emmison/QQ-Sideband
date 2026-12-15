# 界面主题与视觉迭代指南（UI_THEME_GUIDE）

适用：修改侧边栏主面板、设置窗口、摩羯对话窗口、角色档案窗口的配色、边框、字体与布局。

## 0. 全局注意（性能红线）

`App.Main()` 强制 `RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;`（本机环境 WPF 硬件渲染异常）。因此：

- **不要给大区域或每条消息/每个动态行添加 `BlurEffect` / `DropShadowEffect`**，否则拖动窗口明显卡顿（此前踩过坑）。
- 辉光/阴影用**多层半透明描边**或**偏移的实体 Border / 渐变**模拟：如 `Panel.xaml` 的 3 层红色外发光描边、`CapriWindowChrome.MainFrame` 与 `GlowBack`、`FloatingRow` 的便宜偏移阴影。
- 小的静态文字（如发送键标签）上的 `Contrast` 效果可以保留。

## 1. 视觉体系速查

| 名称 | 色值 | 用途 |
|---|---|---|
| 荒坂红 | `#FF1438` / `#E4002B` | 主描边、辉光、警示条、主按钮 |
| 摩羯粉 | `#FF2B5A` | 桌宠气泡边框、档案标题、角色强调 |
| 信号绿 | `#2BFF7A` | 桌宠状态/就绪状态、聊天窗口状态文字 |
| 高光粉 | `#FF6C7C` / `#FF6E7D` | 标题文字、分节标题 |
| 正文亮 | `#F5ECEA` / `#FFE6EC` | 消息正文、输入文字 |
| 次级文字 | `#B49A94` / `#A8928C` / `#D2B8BB` | 说明文字、状态说明 |
| 暗底 | `#050103` ~ `#1F050A` | 窗口/卡片/输入框背景 |

字体：
- 显示/标题：Blender Pro Bold（`DisplayBold` / `Pet.LoadDisplayFont("Blender Pro Bold","Bahnschrift")`）或 `Bahnschrift` 兜底。
- 正文：`Microsoft YaHei UI`。
- 字体文件内嵌在 `src/Assets/Fonts/`；加载逻辑在 `App.ApplyFonts()`（~658 行）与 `Pet.LoadDisplayFont()`。

官方角色卡切角路径（多处复用，改形状时同步多处）：
`M238.933 0.5L249.5 10.9951V17.0322H238.638V20.7363H249.5V409.5H11.0586L0.5 398.996V382.958H11.3525V379.264H0.5V0.5H238.933Z`
位置：`Panel.xaml` 资源 `CardShape`、`Pet.cs` 的 `CardFrameData`、`CapriChat.cs` 的 `CapriWindowChrome`（目前窗口用直角渐变边框）。

## 2. 侧边栏主面板 `src/Panel.xaml`

- 文件头部有 XML 注释索引；布局自上而下：`CardFrame`（切角外框与 3 层辉光）→ `Backdrop/BackdropLayer`（渐变底、斜纹、竖向「アラサカ」水印、扫描线、顶光）→ `Header`（Logo、标题、状态、模式、联系人、会话切换、快捷语、设置、结束）→ `Scroll`/`Feed`（消息区）→ `ScrollNav`（Earlier/MessageCount/Later）→ `Composer`（InputPlate 输入背板、Input、Send 发送键）→ `Footer`（进度条与计数）。
- **所有 `x:Name` 元素被 `App.cs` 用 `Get<T>(key)` 绑定，改名/删除会导致启动崩溃**。保留命名。
- 调色：`Window.Resources` 里 `Aqua/Bone/Muted/Asaka/CapriPink/CapriGreen`，渐变 `FrameStroke/SendFill/SendFillHover/InputFill`，以及被注释说明的立体层次（约 69~215 行）。
- 水印：竖排「アラサカ」（FontSize 48, LineHeight 50, Foreground `#FF3040`, StackPanel Opacity 0.26）。
- 斜纹/扫描线：`DrawingBrush`（TileMode Tile），见文件内注释“官方角色卡式斜向暗纹”“扫描线”。
- 消息卡片不在此文件：由 `App.FloatingRow`（App.cs ~130 行起）代码构建；改卡片边框、背景渐变、头像/信号条动画去那里。`SignalMotion`/`Initialize` 控制信号条。

## 3. 设置窗口（荒坂控制终端）

全部在 `App.Options()`（App.cs ~1468 行）内以代码 + 内嵌 XAML 构建：

- `optRes`（`XamlReader.Parse` 的 ResourceDictionary，约 1475~1745 行）定义：`OptWindowBg`、`OptFrame`、`OptHead`、`OptRedFill/Hover`、`OptInputBg`、`OptSliderFill`、`OptCardBg`、`OptAccentV`、`OptHazard`，隐式 `TextBox`、`PasswordBox`、`CheckBox`、`Slider`、`ScrollBar` 样式，以及按钮样式键 `OptGhost`、`OptPrimary`、`OptClose`。
- 窗口：无边框、`AllowsTransparency=True`、`SizeToContent=Height`、`MaxHeight=WorkArea.Height-4`；外壳 `shell` 带两层无模糊红边（-3 margin 6px `#38FF1438`、-1 margin 3px `#59FF1438`）+ 主框 `OptWindowBg/OptFrame`。
- 结构：`optionsRoot` 根 Grid 三行（Auto 头部 64px 可拖动标题栏 + 危险条纹；`*` Scroller；Auto 底部危险条 + “模拟来信/保存设置”）。**不要改成 DockPanel 套星号行**（会塌缩，之前故障）。
- 分节标题：向 `stackPanel` 添加 `TextBlock { FontSize=16, FontWeight=Bold }`，方法末尾会统一包进带 `OptAccentV` 竖条 + 左边距的 `headingGrid`。
- 新增分栏：仿 `AddAiSettings()` / `AddBridgeSettings()`。控件直接使用隐式样式或 `options.FindResource("OptGhost")`。
- 底栏按钮：`模拟来信`(OptGhost 108×36)、`保存设置`(OptPrimary 114×36)，保存逻辑都在 `button3.Click` 内。

## 4. 摩羯对话窗口与角色档案窗口（`src/Sideband/CapriChat.cs`）

- `CapriTheme`（~28 行）：新窗口独立主题资源字典（XAML 字符串）。改输入框/滚动条/`CTGhost`/`CTPrimary`/`CTClose` 样式在这里；颜色十六进制用 `CapriTheme.B("#RRGGBB")`。**创建窗口时会把 `CapriTheme.Resources` 赋给 `window.Resources`，隐式样式才生效**（新增窗口别漏）。
- `CapriWindowChrome`（~232 行）：`GlowBack`（外发光描边）、`MainFrame`（红粉渐变 1.3px 框 + 深色渐变底）、`HazardLine`（红黑斜纹条）、`BuildHeader`（60px 标题栏，含标题/副标题/状态徽章/✕按钮，可拖动 `DragMove`）、`SectionBar`（红竖条 + 标题）、`CreateWindow(w,h)`、`RootShell(win, main)`（12px 外边距 + 两层辉光 + 主框）。
- 对话窗口 `CapriChatWindow`（~440 行，430×570）：顶部 `LINK` 绿标，状态行 `status`；消息气泡 `AppendBubble(mine,text)`：CAPRI 气泡靠左、红粉左边 2px 边；用户气泡靠右、红边；系统提示 `AppendNotice`；底部输入框高 56 + 发送键 `发送 ▸`。
- 角色档案 `CapriProfileWindow`（~824 行，470×660）：`ScrollViewer` 包裹 `StackPanel`；大字 CAPRI（40px 粉）、副题 カプリ · 魔蝎 / 摩羯；分节：官方角色卡、基础档案（`AddRow` 两列键值）、档案解读 · 剧集资料（`AddPara`）、状态 / 表情档案、AI 接入状态、来源版权声明。
- 改窗口尺寸/高度上限：`CreateWindow(宽,高)` 参数与 `MaxHeight`。

## 5. 桌宠气泡与小部件（`Pet.cs BuildVisual`）

- 窗口 196×300；立绘显示 144×236.16（原图 250×410）；气泡 `bubbleRoot` 放在最上层，宽 196，内容：标题行 “CAPRI // カプリ” + 状态码 “/ IDLE”；分隔线；正文 `bubbleText`（12.5px / LineHeight 17.5 / `#FFE6EC`）；页脚 “ENGRAM ID // CAPRI · ERROR NO DATA”；边框为 `CardFrameData` 切角粉线。
- 休眠 Zzz 三个 TextBlock（12/16/10px 绿/粉）；故障条 `glitchA/glitchB` 两个 Rectangle。
- 气泡持续时间 `speech` 定时器 2600ms；`Say(text)` 触发。
- 桌宠右键菜单 `BuildMenu()` 使用 `CardFrameData` 粉色切角边框、暗底 `#F40A000A`、悬停 `#33FF2B5A`。

## 6. 美术改动后的验收清单

1. `dotnet build` 通过；启动后侧边栏、设置、对话、档案四个窗口都能打开。
2. 拖动侧边栏和设置窗口流畅（无模糊/阴影 Effect 回归）。
3. 桌宠五种状态贴图清晰、无裁切；气泡不挡脸；右键菜单所有项可点。
4. 截图对照冻结版 `releases/v1.0-20261215/荒坂Sideband-v1.0.zip` 的视觉基线。
