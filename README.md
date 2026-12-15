# QQ Sideband 二代 · 荒坂 Sideband × 摩羯 Capri

**[下载 Windows 便携预发布版 v1.0](https://github.com/youkai-emmison/QQ-Sideband/releases/download/arasaka-v1.0/Sideband-Arasaka-v1.0-win-x86.zip)** · [版本说明与校验值](https://github.com/youkai-emmison/QQ-Sideband/releases/tag/arasaka-v1.0) · [使用说明](docs/使用说明.txt) · [返回一代主分支](https://github.com/youkai-emmison/QQ-Sideband/tree/main)

这是二代独立分支 `gen2-arasaka`，基于 2026-12-15 提交的荒坂版 v1.0。运行包来自提交包的「使用版」。以下代码和文档来自「开发交接包」，已调整开发路径和打包脚本。原始目录说明见[提交说明](docs/README-提交说明.txt)。

请先保存草稿、退出旧版，再完整解压运行包。请将 EXE 和同名配置文件放在一起。程序面向 Windows 10/11 和 .NET Framework 4.8。

> **使用前请检查设置。** 此版本和一代共用 `%LOCALAPPDATA%\QQ-Sideband`。首次使用时，关键词自动回复和 Claude Code 模式默认关闭，升级时可能沿用本机设置。Claude Code 模式可以直接执行命令、读写文件，不会逐项确认。请仅在了解风险的情况下自行启用。请勿上传本人的 API 密钥或运行配置。

## 从源码构建

在仓库根目录使用安装了 .NET SDK 和 .NET Framework 4.8 开发包的 Windows 环境运行以下命令。

```powershell
dotnet build .\code\src\Sideband.csproj -c Release
```

输出目录是 `code/src/bin/Release/net48/`。资源已经随源码提交，正常编译无需重新生成贴图。详见[构建与打包指南](docs/BUILD_OPS_GUIDE.md)。

## 这个项目是什么

Windows 桌面程序（C# WPF / .NET Framework 4.8 / x86）：

- **荒坂风格侧边栏聊天面板**：QQ 侧边栏兼容版（原版 Sideband 改造），带开场/关闭故障动画、官方角色卡切角边框、Blender Pro 字体、竖排「アラサカ」水印等 2077 风格细节。
- **荒坂控制终端设置窗口**：通知、快捷回复、关键词自动回复、桌宠、OneBot 桥接、摩羯 AI（DeepSeek / Claude Code）。
- **桌宠 Capri（魔蝎 / 摩羯）**：《赛博朋克：边缘行者 2》官网角色，五种状态贴图 + 交互 + 右键菜单。
- **摩羯 AI 对话与角色档案**：DeepSeek/OpenAI 兼容 API，或本机 Claude Code CLI（可控制电脑，全权限）；角色档案窗口按官网角色卡与剧集资料整理。

## 目录结构

```
./
├─ README.md                     ← 本文件：交付总览
├─ docs/
│  ├─ CODE_MAP.md                代码地图：每个文件/类/关键函数在哪、改什么去哪里
│  ├─ CHARACTER_ART_GUIDE.md     角色形象与贴图迭代指南（美术重点看）
│  ├─ UI_THEME_GUIDE.md          界面主题与配色/边框/字体（美术重点看）
│  ├─ AI_AND_CLAUDE_GUIDE.md     摩羯 AI 后端、人格提示词、Claude Code 接入（运维/开发重点看）
│  └─ BUILD_OPS_GUIDE.md         构建、打包、发布、配置路径与排障（运维重点看）
└─ code/
   ├─ src/                       完整源码（已加中文注释，不含 bin/obj 构建产物）
   │  ├─ Panel.xaml              侧边栏主界面 XAML
   │  ├─ Sideband.csproj         WPF 工程文件（新增图片/字体需在此登记 Resource）
   │  ├─ Assets/                 角色立绘 PNG、荒坂 Logo、字体 TTF
   │  └─ Sideband/               全部 C# 源码（12 个 .cs 文件，文件头有各文件职责与修改入口）
   └─ tools/
      ├─ make_capri_states.py    从官网原图生成四张状态贴图（美术改表情/贴图入口）
      ├─ make-assets.py          生成荒坂 Logo 等资源
      └─ make_dist.py            构建分发包与源码包（运维发版入口）
```

## 最快上手

- **只想改角色形象/表情**：看 `docs/CHARACTER_ART_GUIDE.md`，贴图在 `code/src/Assets/`，脚本 `code/tools/make_capri_states.py`。
- **只想改界面配色/布局**：看 `docs/UI_THEME_GUIDE.md`，主界面 `code/src/Panel.xaml`，设置窗口在 `code/src/Sideband/App.cs` 的 `Options()`，对话/档案窗口在 `code/src/Sideband/CapriChat.cs`。
- **只想改人设/台词/接哪个 AI**：看 `docs/AI_AND_CLAUDE_GUIDE.md`，提示词在 `code/src/Sideband/Ai.cs` 的 `CapriProfile`，台词在 `code/src/Sideband/Pet.cs` 顶部数组。
- **要编译/打包/发给别人**：看 `docs/BUILD_OPS_GUIDE.md`。

## 已标注的代码

所有 `.cs` 文件开头都有 `// ===== 文件：xxx —— 职责 / 修改入口 =====` 注释块；关键函数上方有 `【...】` 中文标记，写明“美术改这里 / 运维改这里”。`Panel.xaml` 顶部有 XML 注释索引，`tools/*.py` 顶部有中文使用说明。

## 交流给美术/运维的边界

- 本次预发布标签为 `arasaka-v1.0`。后续迭代请使用新标签，保留已有版本。
- 角色“魔蝎 Capri”及立绘版权归 CD PROJEKT RED / Studio Trigger 所有，仅作粉丝个人非商业使用。
- 本机 Claude Code 全权限模式（`--dangerously-skip-permissions`）仅在用户本人确认后启用；分享版默认关闭。
