# 构建、打包与运维指南（BUILD_OPS_GUIDE）

## 1. 环境要求

- Windows 10/11；.NET SDK（含 .NET Framework 4.8 targeting pack；当前机器可用 `dotnet`）。
- Python 3 + `Pillow` + `numpy`（仅重新生成贴图时需要）。
- 运行环境：Windows 自带 .NET Framework 4.8（Win10 1903+/Win11 默认已有），不需要额外安装。

## 2. 仓库目录

- `code/src/` 包含 WPF 项目和运行所需资源。
- `code/tools/` 包含打包脚本和美术工具。打包脚本相对自身所在目录定位工程。
- `docs/` 包含开发交接文档及原始使用说明。

## 3. 修改后构建

在仓库根目录执行。工程内另有历史项目文件 `original.csproj`，编译时请指定 `Sideband.csproj`。

```powershell
# 仅在重新制作桌宠状态图时需要 Python、Pillow 和 NumPy
# python .\code\tools\make_capri_states.py

dotnet build .\code\src\Sideband.csproj -c Release --nologo
python .\code\tools\make_dist.py
```

若要重新裁剪标志，请自行准备参考图并使用 `python .\code\tools\make-assets.py <参考图路径>`。原始参考图不在仓库中。下文中的 `src/`、`tools/`、`dist/` 均相对于 `code/`。

- 产物：`src/bin/Release/net48/Sideband.exe`、`Sideband.exe.config`。
- `tools/make_dist.py` 生成：
  - `dist/Sideband-Arasaka.zip`：分发运行版，内部目录 `荒坂Sideband/`，含 `Sideband-compat-01-荒坂.exe`、`Sideband-compat-01-荒坂.exe.config`、`使用说明.txt`（UTF-8 BOM）。
  - `dist/Sideband-Arasaka-source.zip`：源码+工具快照。
- 发布前先结束正在运行的 `Sideband.exe` 或 `Sideband-compat-01-荒坂.exe`，否则 exe 被占用导致复制/覆盖失败。
- 给用户交付时桌面放单个压缩包 `荒坂Sideband.zip`（由 `dist/Sideband-Arasaka.zip` 复制改名）；解压后双击 exe。`.exe.config` 必须与 exe 同目录。
- 进程/单实例：单实例互斥 `Local\QQ-Sideband-tray`；再次运行会唤起设置窗口（`Local\QQ-Sideband-Show`）。开发版进程名 `Sideband`，部署版进程名为 exe 文件名（`Sideband-compat-01-荒坂`）。

## 4. 运行时数据（不随包分发）

目录：`%LOCALAPPDATA%\QQ-Sideband\`

| 文件 | 说明 |
|---|---|
| `automation.json` | 自动化设置（通知/自动回复/桌宠开关/快捷语/规则） |
| `include.txt` | 侧边栏允许显示的会话白名单 |
| `transparency.txt` | 面板背景透明度 |
| `local-v11.bin` | OneBot 桥接配置（DPAPI 加密：端口/QQ号/token） |
| `ai.json` | 摩羯 AI 配置（enabled/baseUrl/model/useClaude/claudePath/claudeSession） |
| `ai-key.dat` | DeepSeek API Key（DPAPI 当前用户加密） |
| `pet.txt` | 桌宠位置（WPF DIP 坐标） |
| `position.txt` | 侧边栏位置 |

分发时不要包含本机配置、密钥或会话标识。新的 Windows 用户默认关闭 Claude Code 模式，已有用户请核对本机设置。

## 5. 发版流程建议（运维）

1. 确认基线快照未改动；从 `code/` 或工作目录另开迭代。
2. 修改完成后：`dotnet build` 零 error → `python tools/make_capri_states.py`（仅改贴图时）→ `python tools/make_dist.py`。
3. 冒烟测试：
   - 运行 `src/bin/Release/net48/Sideband.exe` 或解压 zip 到临时目录运行；
   - 检查四个窗口：侧边栏、设置（滚到 AI 分栏）、对话窗口、角色档案；
   - 桌宠单击/双击/新消息警戒/休眠四态与右键菜单；
   - 拖动窗口是否流畅（无 Effect 回归）；
   - 若本机开启 Claude：对话窗口发一句确认走 Claude Code（状态行显示“本机 Claude Code”）。
4. 归档新版本：复制 zip 与 SHA256 到 `releases/vX.Y-YYYYMMDD/` 并写 `VERSION.txt`；勿覆盖旧快照。
5. 更新 `tools/make_dist.py` 里的使用说明 `readme` 文本与 `docs/` 对应章节。

## 6. 常见问题 / 踩坑记录

- **设置窗口打开只剩标题栏/高度 102 DIP**：`SizeToContent=Height` 时根布局不能是 DockPanel 套星号行，必须用根 Grid 三行（Auto 头部 / `*` 滚动 / Auto 底部）。已固定，后续别改回。
- **拖动窗口卡顿**：`App.Main` 强制 `SoftwareOnly`；不要加 `BlurEffect`/`DropShadowEffect` 到大区域或动态消息行。用多层描边模拟辉光。
- **设置保存了但重启失效（useClaude 被重置）**：JSON 带 BOM 导致 `JavaScriptSerializer` 解析失败。`AiSettings` 已用无 BOM 写入并兼容 BOM 读取；新增配置文件请勿用带 BOM 的 `Encoding.UTF8` 写。
- **找不到 Claude Code** 时，请检查安装路径和环境变量，或在设置窗口填写完整路径。
- **WPF 窗口尺寸陷阱**：`Path Stretch="Fill"` 放 Canvas 并绑定宿主 `ActualWidth/ActualHeight`，否则会把窗口撑大；`Panel.xaml` 中已按此实现。
- **PowerShell 截图/窗口坐标**：本机 2560×1440 @150% DPI，脚本先调用 `SetThreadDpiAwarenessContext(-4)` 才能拿到物理像素坐标。
- **测试时勿依赖模拟鼠标点击**：用户可能在用鼠标，光标漂移会让点击不稳；优先用程序内回调/截图验证。
- **新增 C# 文件**：SDK 风格自动包含；新增图片/字体必须在 `Sideband.csproj` 加 `<Resource>`，否则 pack URI 读取返回 null。
- **对话框取消/超时**：Claude Code 子进程超过 5 分钟会被终止并提示；单轮最多 25 turns。
