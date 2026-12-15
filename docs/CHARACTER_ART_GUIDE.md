# 角色形象与贴图迭代指南（CHARACTER_ART_GUIDE）

美术同学主要看这一份。目标：修改摩羯 Capri 的立绘、五种状态表情，或者延伸新状态时，知道改哪些文件、遵守哪些规格。

## 1. 角色档案（官方设定，改文案/画新图时别跑偏）

| 项目 | 内容 |
|---|---|
| 代号 | **CAPRI**（日语 **カプリ**）；中文俗称 魔蝎 / 摩羯 |
| 出处 | 《赛博朋克：边缘行者 2》（Cyberpunk: Edgerunners 2，CD PROJEKT RED × Studio Trigger，2026 年 10 集 ONA，设定在 2078 年夜之城） |
| 所属 | 荒坂公司「摩羯宫」计划（Project Capricorn / カプリコーン計画） |
| 本质 | 意识体（Engram）——由被“灵魂杀手”数字化的人类意识、被拼合的网行者灵魂构成 |
| 技术来源 | “灵魂杀手”（Soulkiller）技术的分支 |
| 创造者 | KYOKO（隐居的前荒坂工程师，“意识复制”研究核心人物） |
| 生日 / 血型 | ERROR NO DATA（官方角色卡即如此） |
| 声优 | 日语：古賀葵（Aoi Koga）；英语：Brittany Lauda |
| 官网简介原文 | “Born from Arasaka's 'Capricorn' project — an offshoot of Soulkiller — Capri is an engram pieced together from soul-killed netrunners.” |
| 剧集资料 | 计划出事后被冻结封存；生物芯片被偷出荒坂工业园，经 KYOKO 之手到宿主 D 身边；需要兼容宿主、可覆盖宿主意识，也会与 D 建立联结；具网行者级入侵能力（被拿来与黑墙级威胁相提并论），能逆转神经退化、可被宿主提取 |
| 性格关键词 | 爱调侃、肆意、精力旺盛、带操纵欲、真实目的暧昧；嘴上不饶人但护短 |
| 视觉母题 | 高饱和洋红/粉红 `#FF2B5A`、血红 `#FF1438`、翠绿 `#2BFF7A`、紫色，故障切片/拼贴感、黑色剪影、像素爱心/星屑 |

> 注：官网角色卡为“生日/血型 ERROR NO DATA”；上面的“剧集资料”属于动画公开剧情资料，不是官网角色卡字段。新增文案时请标明来源，不要编造“官方设定”。

## 2. 贴图文件与程序映射

路径：`code/src/Assets/`（在工作目录即 `G:\code\sideband-arasaka\src\Assets\`）

| 状态 | 英文码 | 文件 | 触发方式 | 当前视觉 |
|---|---|---|---|---|
| 待机 | `IDLE` | `capri-official.png` | 默认 / 久无操作后 | 官网原图（**不要覆盖**，是生成脚本的底图） |
| 开心 | `SMILE` | `capri-happy.png` | 单击桌宠、AI 回复（`AiReply`） | 白色像素爱心眼 + 粉红瞳芯 + 腮红 + 星屑 + 漂浮小爱心；**嘴部保持官方原样** |
| 入侵 | `HACK` | `capri-glitch.png` | 双击桌宠 | X 形翠绿眼、RGB 色散、横向切片撕裂、乱码条、噪点块、反转带、碎片 |
| 警戒 | `ALERT` | `capri-alert.png` | 收到新消息（`DesktopPet.Alert`） | 翠绿轮廓发光、亮绿眼框 + 棋盘 X 瞳孔、警示碎片、星点、脚底扫描条 |
| 休眠 | `SLEEP` | `capri-sleep.png` | 长时间无操作（`Frame` 计时） | 整体压暗偏冷紫、闭眼弧线、数据微粒；程序在窗外叠 Zzz |

- 规格：**250×410 RGBA 透明 PNG**（程序显示尺寸 144×236.16，等比缩放）。
- 程序映射：`src/Sideband/Pet.cs` → `LoadSprites()`（约 270 行），`LoadBitmap()` 用 `pack://application:,,,/Sideband;component/Assets/<file>` 读取。
- 工程登记：`src/Sideband.csproj` 的 `<ItemGroup>` 中每个 PNG 都有一行 `<Resource Include="Assets\xxx.png" />`。**新增贴图必须在此加一行**，否则运行时读不到。
- 状态机：`PetState` 枚举（Pet.cs ~36）、`StateCode()`/`StateName()`、`SetState()`、`Frame()`；气泡/档案里显示状态码与中文名。

## 3. 用户明确偏好（必须遵守）

1. 表情要“可爱但保留官方感觉”；此前多个重构版本被否，最终保留最早一版脚本的直接像素绘制方案（`heart_points` 等）。
2. **所有“坏笑”都已去掉**：开心状态嘴部保持官方原图，不再画咧嘴白线、獠牙和粉色下唇线；入侵状态嘴部的绿色碎片也已移除。后续改图不要再加咧嘴/坏笑。
3. 待机必须是官网原图 1:1，不要整体重绘或改色。

## 4. 用脚本改表情（首选）

脚本：`code/tools/make_capri_states.py`（依赖 Python 3 + Pillow + numpy）。在项目根目录运行：

```bash
python tools/make_capri_states.py
```

会重新生成 `capri-happy/glitch/sleep/alert.png`，不会改 `capri-official.png`。脚本内坐标（x 0..249，y 0..409）：

- 眼部大致 `(121..142, 156..167)`；嘴部大致 `(124..136, 171..176)`。
- `make_happy()`（约 95 行）：爱心眼位置 `[(121,162),(135,157)]`；腮红 `[(116..118,168..169), (139..141,164..165)]`；星屑列表、漂浮小爱心列表都可调色/调位置；`ImageEnhance.Color 1.16 / Brightness 1.06` 控制整体鲜艳度。
- `make_alert()`（约 134 行）：X 瞳矩形中心 `[(124,164),(138,159)]`；`shards` 多边形、`sparks` 星点、脚底扫描条；轮廓光 `MaxFilter(5)+GaussianBlur(1.3)`、alpha 0.42。
- `make_sleep()`（约 179 行）：遮眼矩形 `(122,162,127,167)` 与 `(135,156,142,163)`、左右闭合眼弧像素表；RGB/alpha 压暗参数（0.58/0.56/0.72 等）。
- `make_glitch()`（约 243 行）：固定随机种子 `20261215`；`channel_split(dx=2)`；切片带高 6..26、错位 ±16、ghost 回声概率 0.35（有嘴部区域随机性时可改条件 `60<y<330`）；18 条故障条、7 条逃逸信号线、70 个噪声块、y 300..318 反转带；X 眼和 `shards` 多边形坐标。

改完运行脚本后重新构建即可（PNG 变更会触发资源重新嵌入），务必在真实桌宠上看五种状态（单击 / 双击 / 模拟来信 / 等到休眠或观察截图）。

## 5. 整张换立绘 / 新增状态

**整张替换**：
1. 新图导出 250×410 透明 PNG，覆盖 `src/Assets/capri-official.png`。
2. 按下节坐标核对脸部位置，调整 `make_capri_states.py` 各函数坐标后重跑脚本。
3. 重新构建 + 截图检查气泡遮挡与边缘裁切。

**新增第六种状态**（示例）：
1. `tools/make_capri_states.py` 加 `make_xxx()` 与 `main()` 注册，输出新 PNG。
2. `src/Sideband.csproj` 加 `<Resource Include="Assets\capri-xxx.png" />`。
3. `Pet.cs`：`PetState` 加枚举值；`LoadSprites()` 加映射；`StateCode()`/`StateName()` 加显示名；`Frame()` 按需加动画与自动恢复时间；写一个触发方法（参考 `React()`/`DoubleReact()`/`Alert()`/`AiReply()`）。
4. 如有新台词，在文件顶部加数组并在触发方法里 `Say(...)`。
5. 右键菜单需要手动触发的话，在 `BuildMenu()` 加一项并调整 `OpenMenu()` 的 `menuHeight`。
6. 角色档案 `CapriProfileWindow`（CapriChat.cs）「状态 / 表情档案」补充说明。

## 6. 其它视觉资源

| 文件 | 用途 | 生成/修改 |
|---|---|---|
| `src/app.ico`（及 `app.original.ico`） | exe 与窗口图标（荒坂 Logo） | 用图像工具导出多尺寸 ico；或改 `tools/make-assets.py` |
| `src/Assets/arasaka-lockup.png` | 荒坂锁标（侧边栏/界面局部） | 改图后保持路径与尺寸比例，或改 `make-assets.py` |
| `src/Assets/arasaka-mark.png` | 荒坂标志 | 同上 |
| `src/Assets/Fonts/BlenderPro-Book.ttf`、`BlenderPro-Bold.ttf` | 官方风格 Blender Pro 字体 | 替换同名 TTF 即可，`App.ApplyFonts()` / `Pet.LoadDisplayFont()` 会加载 |
| `src/Panel.xaml` 内的 Geometry / DrawingBrush | 切角卡片、斜纹 hatch、扫描线 | 见 `UI_THEME_GUIDE.md` |

> 版权提示：Capri 角色及官网立绘版权归 CD PROJEKT RED / Studio Trigger 所有，仅作非商业粉丝个人使用；不要把官方立绘用于商业分发。
