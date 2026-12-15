"""打包脚本 —— 生成可分发压缩包与源码包（运维发版入口）
用法（在项目根目录，先完成 dotnet build Release）：
    python tools/make_dist.py
产物：
  dist/Sideband-Arasaka.zip        分发给用户的运行版（荒坂Sideband/ 目录：exe + exe.config + 使用说明.txt）
  dist/Sideband-Arasaka-source.zip 源码 + tools 脚本快照
修改点：
  · 使用说明正文：下方 readme 三引号字符串（每次改功能记得同步更新）
  · 输出目录/文件名：dist、app_zip、src_zip 变量
  · 发版前先结束正在运行的 Sideband 进程，避免 exe 被占用
"""
import os
import zipfile

root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
dist = os.path.join(root, 'dist')
os.makedirs(dist, exist_ok=True)

readme = '''荒坂 Sideband（Sideband-compat-01-荒坂）使用说明
==============================================

这是什么
--------
基于原版 Sideband（QQ 侧边栏兼容版）重做的荒坂风格桌面助手：
· 荒坂红 HUD 侧边栏，开场“黑客入侵”载入动画，关闭也是入侵故障效果
· 按《赛博朋克：边缘行者 2》官网与 2077 游戏 UI 风格重做界面：官方角色卡切角
  边框、斜纹/扫描线、警示条、Blender Pro 官方字体、竖向「アラサカ」水印，
  面板/输入框/发送键/消息卡片均有 2077 式背板厚度、红色辉光、刃口高光与内凹阴影
· 设置窗口同步改为荒坂控制终端风格（无边框切角面板、红色警示条、定制复选框/滑条/输入框/按钮）
· 桌宠：魔蝎 Capri（《赛博朋克：边缘行者 2》），官网立绘 1:1，五种状态贴图
  - 待机 IDLE：官网原图，呼吸悬浮
  - 单击开心 SMILE：白色爱心眼 + 粉红瞳芯 + 腮红（嘴部保持官方原样），跳一下 + 随机台词
  - 双击入侵 HACK：X 形翠绿眼 + 故障切片/色散/乱码 + 旋转
  - 收到新消息警戒 ALERT：发光大眼 + 棋盘 X 瞳孔 + 警示碎片 + 抖动，气泡提示发件人
  - 长时间无操作休眠 SLEEP：闭眼弧线 + 低光淡色 + 飘 Zzz + 休眠台词，点一下唤醒
  - 按住拖动换位置（位置保存在本机）
  - 右键菜单：查看当前状态 / 和摩羯对话 · DeepSeek / 摩羯角色档案 / 互动 / 隐藏桌宠 / 打开荒坂终端设置
· 摩羯 AI 对话（DeepSeek API）：在“荒坂终端设置 → 摩羯 AI 对话”里勾选启用，填写
  接口地址（默认 https://api.deepseek.com，任意 OpenAI 兼容 /chat/completions 均可）、
  模型名（默认 deepseek-chat）和 API Key，可点“测试连接”自检；API Key 用 Windows
  DPAPI 加密保存在 %LOCALAPPDATA%\\QQ-Sideband\\ai-key.dat，其余设置存 ai.json，
  对话记录只留在本次运行内存中
· 摩羯角色档案：按《赛博朋克：边缘行者 2》官网角色卡与公开剧集资料整理，右键桌宠
  “摩羯角色档案”查看；AI 系统提示词同样按官方设定人格（灵魂杀手分支 / 摩羯宫计划意识体）编写
· 接入 Claude Code（可选，默认关闭）：设置里勾选“改用本机 Claude Code CLI”并保存后，
  摩羯的对话改由本机 Claude Code（claude.exe）处理，拥有与 Claude Code 相同的电脑控制
  权限（以 --dangerously-skip-permissions 运行，可直接读写文件、执行命令），并通过
  --resume 自动接续同一会话；可填写 claude.exe 完整路径，留空则自动检测 PATH 中的安装。
  注意：该模式不会逐条确认操作，请只在信任的电脑上、自行安装并配置好 Claude Code 后启用。
· 设置里可开关桌宠，或点“删除桌宠”立即移除并保存（随时可重新勾选恢复）
· 快捷回复、桌面通知 / 未读标记、关键词自动回复（默认关闭，仅私聊）
· 设置保存到 %LOCALAPPDATA%\\QQ-Sideband\\automation.json（AI 设置另存 ai.json / ai-key.dat）

运行环境
--------
· Windows 10 / 11（64 位系统也可运行这个 32 位程序）
· 需要 .NET Framework 4.8（Win10 1903+ / Win11 一般已自带）
· 需要本机已安装原版 QQ（通过 UI 自动化读取侧边栏），也可在设置里填 OneBot v11 接口

怎么用
------
1. 把 Sideband-compat-01-荒坂.exe 和 Sideband-compat-01-荒坂.exe.config 放在同一个文件夹
2. 双击运行；如果 Windows 提示“已保护你的电脑”，点“更多信息 → 仍要运行”
3. 启动后自动出现侧边栏和右下角桌宠；原版 QQ 停在消息页，点 × 收到托盘
4. 顶栏按钮：切换会话 / 常用语（Ctrl+Q）/ 设置 / 结束本轮
5. 关闭侧边栏后，可从托盘图标或再次运行 exe 打开

文件说明
--------
· Sideband-compat-01-荒坂.exe         主程序（图标为荒坂公司标志）
· Sideband-compat-01-荒坂.exe.config  运行配置，需与 exe 放一起
· 使用说明.txt                        本文件

声明
----
· 仅用于学习交流与个人桌面美化，请勿用于商业用途或骚扰他人
· 自动回复默认关闭，开启前请确认不会向真实联系人误发消息
· 角色“魔蝎 Capri”及立绘版权归 CD PROJEKT RED / Studio Trigger 所有，
  立绘取自《Cyberpunk: Edgerunners 2》官网角色页，仅作粉丝个人使用
'''
bom_readme = ('\ufeff' + readme).encode('utf-8')

exe = os.path.join(root, 'src', 'bin', 'Release', 'net48', 'Sideband.exe')
cfg = os.path.join(root, 'src', 'bin', 'Release', 'net48', 'Sideband.exe.config')

app_zip = os.path.join(dist, 'Sideband-Arasaka.zip')
with zipfile.ZipFile(app_zip, 'w', zipfile.ZIP_DEFLATED) as z:
    base = '荒坂Sideband/'
    z.write(exe, base + 'Sideband-compat-01-荒坂.exe')
    z.write(cfg, base + 'Sideband-compat-01-荒坂.exe.config')
    zi = zipfile.ZipInfo(base + '使用说明.txt')
    zi.compress_type = zipfile.ZIP_DEFLATED
    z.writestr(zi, bom_readme)

src_zip = os.path.join(dist, 'Sideband-Arasaka-source.zip')
with zipfile.ZipFile(src_zip, 'w', zipfile.ZIP_DEFLATED) as z:
    base = 'Sideband-Arasaka-source/'
    skip_dirs = {'bin', 'obj'}
    for dirpath, dirnames, filenames in os.walk(os.path.join(root, 'src')):
        dirnames[:] = [d for d in dirnames if d not in skip_dirs]
        for fn in filenames:
            full = os.path.join(dirpath, fn)
            rel = os.path.relpath(full, root).replace(os.sep, '/')
            z.write(full, base + rel)
    z.write(os.path.join(root, 'tools', 'make-assets.py'), base + 'tools/make-assets.py')
    z.write(os.path.join(root, 'tools', 'make_capri_states.py'), base + 'tools/make_capri_states.py')
    z.write(os.path.join(root, 'tools', 'make_dist.py'), base + 'tools/make_dist.py')
    z.writestr(base + '使用说明.txt', bom_readme)

for p in (app_zip, src_zip):
    with zipfile.ZipFile(p) as z:
        print(p, len(z.namelist()), 'files', os.path.getsize(p), 'bytes')
        for n in z.namelist()[:8]:
            print('  ', n)
