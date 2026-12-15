# AI 与 Claude Code 接入指南（AI_AND_CLAUDE_GUIDE）

适用：运维/开发调整摩羯大模型后端、人设提示词、API Key 存储、Claude Code 权限行为。

## 1. 两种后端

| 后端 | 触发条件（`ai.json`） | 实现 | 说明 |
|---|---|---|---|
| DeepSeek / OpenAI 兼容 API | `useClaude = false` | `Ai.cs → DeepSeekClient` | 需要 `apiKey`（存 `ai-key.dat`）。默认 `baseUrl=https://api.deepseek.com`、`model=deepseek-chat`。也支持任何兼容 `/chat/completions` 的服务 |
| 本机 Claude Code CLI | `useClaude = true` | `Ai.cs → ClaudeCodeClient` | 调用本机 `claude.exe`，带 `--dangerously-skip-permissions`，**可控制电脑**（读写文件、执行命令），会话自动续接 |

入口都在右键桌宠菜单「**和摩羯对话 · Claude / DeepSeek**」打开 `CapriChatWindow`；`Send()` 根据 `AiSettings.UseClaude` 分流。回复都会通过 `pet.AiReply(reply)` 显示到桌宠气泡并触发开心状态。

## 2. 配置文件与密钥

目录：`%LOCALAPPDATA%\QQ-Sideband\`

| 文件 | 内容 | 安全说明 |
|---|---|---|
| `ai.json` | `{"enabled":true,"baseUrl":"...","model":"...","useClaude":false,"claudePath":"","claudeSession":""}` | 不含密钥。**必须无 BOM**（`AiSettings.Save` 用 `new UTF8Encoding(false)`）；读取已做 `TrimStart('\uFEFF')` 兼容 |
| `ai-key.dat` | DeepSeek API Key，经 `ProtectedData.Protect(..., CurrentUser)`（Windows DPAPI）加密 | 仅当前 Windows 用户可解密；取消 Key 保存时会删除此文件 |
| `automation.json` | 侧边栏通知/快捷语/自动回复/桌宠开关等设置 | 与 AI 配置独立 |
| `ai.json → claudeSession` | 最近一次 Claude Code 会话 UUID，用于下次 `--resume` | 想重置对话上下文时删除该字段或点击设置重新保存前手动清空 |

> 坑：`.NET File.WriteAllText(path, text, Encoding.UTF8)` 会写 BOM，而 `JavaScriptSerializer` 遇 BOM 解析失败并静默回退默认值，导致 `useClaude` 每次都被重置为 false。已修复；后续新增 JSON 配置请沿用同样做法。

## 3. 设置窗口里的配置项

「荒坂终端设置」→ **摩羯 AI 对话（DeepSeek API）** 小节（`App.Options()` → `AddAiSettings()`，App.cs ~2512）：

- 启用摩羯 AI 对话（总开关 `enabled`）
- 改用本机 Claude Code CLI（`useClaude`，默认关闭）
- Claude Code 可执行文件路径（`claudePath`，留空自动检测）
- 接口地址 `baseUrl`、模型名称 `model`
- API Key（PasswordBox）
- 按钮：**测试连接**（按当前勾选的后端发一条“你好，用一句话介绍你自己”；Claude 分支用 `testOnly=true`，不跳过权限、`--max-turns 1`，不写入会话）、**查看角色档案**

保存时：校验 URL 格式；若勾选 Claude 但找不到可执行文件会弹窗阻止保存；保存 `ai.json`/`ai-key.dat` 后再保存其他设置。

## 4. Claude Code 客户端细节（`Ai.cs → ClaudeCodeClient`）

```text
claude.exe -p "<用户消息>"
  --output-format json
  --append-system-prompt "<CapriProfile.ClaudePrompt>"
  --dangerously-skip-permissions
  --max-turns 25
  [--resume <上次 session_id> | --session-id <新 GUID>]   # testOnly 模式不带这些
```

- 进程以 `UseShellExecute=false, CreateNoWindow=true, RedirectStandard*` 启动，工作目录为用户主目录（`UserProfile`）。stdout/stderr UTF-8。
- 超时 5 分钟，超时或取消会 `Kill()`；单轮 `--max-turns 25`。
- 输出解析：找最后一个 `\n{` 之后的 JSON，读取 `result`（回复文本）、`session_id`（写回 `ai.json` 的 `claudeSession`）、`is_error`；失败时回退 stderr。
- `--resume` 失败（会话不存在等）时会自动用新会话重试一次。
- `Discover(configured)` 查找顺序：设置里的 `claudePath` → 环境变量 `PATH` 各目录下 `node_modules\@anthropic-ai\claude-code\bin\claude.exe` 与 `claude.exe` → `%APPDATA%\npm\...` → `%LOCALAPPDATA%\Programs\claude\claude.exe`。
- CLI 使用其本机配置指定的模型和网关。请确认该服务可以接收你提交的内容。

### 权限与分发策略

- 此模式可在本机执行命令并更改文件，不会逐项征得同意。每位使用者都应独立决定是否启用。
- 分发的运行包默认 `useClaude=false`（新机器没有 `ai.json` 时回落到默认值），接收者须自己安装并配置 Claude Code 后在设置中手动勾选，并自行承担全权限风险。请勿在公开分发时预置开启全权限的 `ai.json`。
- 如需更保守的迭代方向：可增加“每条命令先确认”的审批层，或改用白名单 `--allowedTools`，但当前基线为全权限直通。

## 5. 人设提示词（`Ai.cs → CapriProfile`）

- `SystemPrompt`（~629 行）：DeepSeek 后端系统提示词，规定 CAPRI 身份（摩羯宫计划/灵魂杀手分支/创造者 KYOKO/生日血型 ERROR NO DATA 等）、爱调侃、嘴硬心软、回答 1~2 句不超过 60 字、不用 Markdown、不编造官方设定、不指导现实危险操作。
- `ClaudePrompt`（~643 行）：Claude Code 后端追加提示词，强调它拥有 Claude Code 的全部工具与权限、可以真正操作电脑、执行任务后以 CAPRI 口吻简短汇报、危险/不可逆操作先确认。
- 改人设/台词风格：只改这两个字符串常量即可（不要删掉“简短、气泡友好”的约束，否则桌宠气泡会截断过长回复；`AiReply` 超过 72 字会截成 71 字 + `…`）。
- 官方角色卡与档案文案另见 `CapriChat.cs → CapriProfileWindow.Show()`，两者保持一致。

## 6. DeepSeek 客户端细节（`DeepSeekClient`）

- 端点：`baseUrl` 若已以 `/chat/completions` 结尾则原样使用，否则补 `/chat/completions`；支持 http/https。
- 请求体：`model`、`messages`（system + 最近 12 轮历史）、`temperature=0.9`、`max_tokens=400`、`stream=false`。
- 认证：`Authorization: Bearer <apiKey>`；`HttpClient` 超时 60 秒；强制启用 TLS 1.2。
- 中文错误映射：401 Key 无效、402 余额不足、404 地址/模型不存在、429 频率/额度受限，其他显示 HTTP 状态与接口 message。
- 对话历史 `CapriChatWindow.History` 仅保存在内存（最多 40 轮，发送时取最近 12 轮），重启清空；Claude 后端历史由 Claude Code 会话负责。

## 7. 修改后端时的自检

1. 设置窗口分别以两种后端点「测试连接」，应显示“连接成功：CAPRI / …”或明确中文错误。
2. 打开对话窗口，顶部状态行应显示 `● 已就绪 · 本机 Claude Code（全权限 · 可控制电脑）` 或 `● 已就绪 · deepseek-chat @ …`。
3. 发“你好”，桌宠气泡应弹出 CAPRI 回复并开心跳一下。
4. 验证会话续接：Claude 模式下连发两条相关消息，第二条应记得第一条；`ai.json` 的 `claudeSession` 非空且不变。
5. `git` 不适用（本项目非 git 仓库），改动前请对照冻结快照 `releases/v1.0-20261215/`。
