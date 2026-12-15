using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

// ============================================================================
// 文件：Ai.cs —— 摩羯 AI 后端（DeepSeek / OpenAI 兼容 API 与 本机 Claude Code CLI）
//   AiSettings         配置读写：ai.json（enabled/baseUrl/model/useClaude/claudePath/claudeSession），
//                      API Key 用 DPAPI 加密单独存 ai-key.dat。注意 ai.json 必须无 BOM 写入、读取兼容 BOM。
//   DeepSeekClient     POST {baseUrl}/chat/completions（Bearer Key），返回 choices[0].message.content
//   ClaudeCodeClient   调用本机 claude.exe：-p 提示词 --output-format json --dangerously-skip-permissions
//                      --max-turns 25 --append-system-prompt；首轮 --session-id，后续 --resume 续接
//                      Discover() 自动在 PATH / node_modules/@anthropic-ai/claude-code/bin 查找 exe
//   CapriProfile       角色人格提示词：SystemPrompt（DeepSeek 用）与 ClaudePrompt（Claude Code 用）
//                      改人设/口吻/官方设定资料改这两个常量（在文件末尾）。
// 【运维注意】默认 UseClaude=false。Claude 全权限模式会不询问直接操作电脑。
// ============================================================================
namespace Sideband;

internal sealed class AiSettings
{
	public bool Enabled = true;

	public string BaseUrl = "https://api.deepseek.com";

	public string Model = "deepseek-chat";

	public string ApiKey = "";

	public bool UseClaude = false;

	public string ClaudePath = "";

	public string ClaudeSession = "";

	public static string Folder => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QQ-Sideband");

	public static string ConfigFile => System.IO.Path.Combine(Folder, "ai.json");

	public static string KeyFile => System.IO.Path.Combine(Folder, "ai-key.dat");

	public AiSettings Clone()
	{
		return new AiSettings
		{
			Enabled = Enabled,
			BaseUrl = BaseUrl,
			Model = Model,
			ApiKey = ApiKey,
			UseClaude = UseClaude,
			ClaudePath = ClaudePath,
			ClaudeSession = ClaudeSession
		};
	}

	public static AiSettings Load()
	{
		AiSettings aiSettings = new AiSettings();
		try
		{
			if (File.Exists(ConfigFile))
			{
				string text = File.ReadAllText(ConfigFile, Encoding.UTF8).TrimStart('﻿');
				Dictionary<string, object> dictionary = new JavaScriptSerializer().DeserializeObject(text) as Dictionary<string, object>;
				if (dictionary != null)
				{
					if (dictionary.TryGetValue("enabled", out var value))
					{
						aiSettings.Enabled = Convert.ToBoolean(value);
					}
					if (dictionary.TryGetValue("baseUrl", out value) && !string.IsNullOrWhiteSpace(Convert.ToString(value)))
					{
						aiSettings.BaseUrl = Convert.ToString(value).Trim();
					}
					if (dictionary.TryGetValue("model", out value) && !string.IsNullOrWhiteSpace(Convert.ToString(value)))
					{
						aiSettings.Model = Convert.ToString(value).Trim();
					}
					if (dictionary.TryGetValue("useClaude", out value))
					{
						aiSettings.UseClaude = Convert.ToBoolean(value);
					}
					if (dictionary.TryGetValue("claudePath", out value))
					{
						aiSettings.ClaudePath = Convert.ToString(value)?.Trim() ?? "";
					}
					if (dictionary.TryGetValue("claudeSession", out value))
					{
						aiSettings.ClaudeSession = Convert.ToString(value)?.Trim() ?? "";
					}
				}
			}
		}
		catch (Exception)
		{
		}
		try
		{
			if (File.Exists(KeyFile))
			{
				byte[] bytes = ProtectedData.Unprotect(File.ReadAllBytes(KeyFile), null, DataProtectionScope.CurrentUser);
				aiSettings.ApiKey = Encoding.UTF8.GetString(bytes).Trim();
			}
		}
		catch (Exception)
		{
		}
		return aiSettings;
	}

	public static void Save(AiSettings settings)
	{
		Directory.CreateDirectory(Folder);
		Dictionary<string, object> obj = new Dictionary<string, object>
		{
			["enabled"] = settings.Enabled,
			["baseUrl"] = (settings.BaseUrl ?? "").Trim(),
			["model"] = (settings.Model ?? "").Trim(),
			["useClaude"] = settings.UseClaude,
			["claudePath"] = (settings.ClaudePath ?? "").Trim(),
			["claudeSession"] = (settings.ClaudeSession ?? "").Trim()
		};
		string text = new JavaScriptSerializer().Serialize(obj);
		string temp = ConfigFile + ".tmp";
		File.WriteAllText(temp, text, new UTF8Encoding(false));
		if (File.Exists(ConfigFile))
		{
			File.Replace(temp, ConfigFile, null);
		}
		else
		{
			File.Move(temp, ConfigFile);
		}
		string key = (settings.ApiKey ?? "").Trim();
		if (key.Length > 0)
		{
			byte[] bytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(key), null, DataProtectionScope.CurrentUser);
			string keyTemp = KeyFile + ".tmp";
			File.WriteAllBytes(keyTemp, bytes);
			if (File.Exists(KeyFile))
			{
				File.Replace(keyTemp, KeyFile, null);
			}
			else
			{
				File.Move(keyTemp, KeyFile);
			}
		}
		else if (File.Exists(KeyFile))
		{
			File.Delete(KeyFile);
		}
	}
}

internal sealed class AiException : Exception
{
	public AiException(string message)
		: base(message)
	{
	}
}

internal sealed class DeepSeekClient
{
	public sealed class Turn
	{
		public string Role;

		public string Content;

		public Turn(string role, string content)
		{
			Role = role;
			Content = content;
		}
	}

	private static readonly HttpClient Http = new HttpClient
	{
		Timeout = TimeSpan.FromSeconds(60)
	};

	private static readonly JavaScriptSerializer Json = new JavaScriptSerializer
	{
		MaxJsonLength = 1048576
	};

	static DeepSeekClient()
	{
		try
		{
			ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
		}
		catch (Exception)
		{
		}
	}

	public static string Endpoint(string baseUrl)
	{
		string text = (baseUrl ?? "").Trim();
		if (text.Length == 0)
		{
			throw new AiException("接口地址为空。");
		}
		if (!Uri.TryCreate(text, UriKind.Absolute, out Uri result) || (result.Scheme != "https" && result.Scheme != "http"))
		{
			throw new AiException("接口地址无效，需以 https:// 或 http:// 开头。");
		}
		text = text.TrimEnd('/');
		if (text.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
		{
			return text;
		}
		return text + "/chat/completions";
	}

	public static Task<string> ChatAsync(AiSettings settings, string systemPrompt, IEnumerable<Turn> turns, CancellationToken token)
	{
		string key = (settings.ApiKey ?? "").Trim();
		if (key.Length == 0)
		{
			throw new AiException("尚未配置 API Key。请在“荒坂终端设置 → 摩羯 AI 对话”里填写 DeepSeek API Key。");
		}
		string model = (settings.Model ?? "").Trim();
		if (model.Length == 0)
		{
			throw new AiException("尚未填写模型名称（默认 deepseek-chat）。");
		}
		string endpoint = Endpoint(settings.BaseUrl);
		List<Dictionary<string, string>> messages = new List<Dictionary<string, string>>();
		messages.Add(new Dictionary<string, string>
		{
			["role"] = "system",
			["content"] = systemPrompt
		});
		foreach (Turn turn in turns)
		{
			messages.Add(new Dictionary<string, string>
			{
				["role"] = turn.Role,
				["content"] = turn.Content
			});
		}
		Dictionary<string, object> body = new Dictionary<string, object>
		{
			["model"] = model,
			["messages"] = messages,
			["temperature"] = 0.9,
			["max_tokens"] = 400,
			["stream"] = false
		};
		return SendAsync(endpoint, key, Json.Serialize(body), token);
	}

	private static async Task<string> SendAsync(string endpoint, string key, string payload, CancellationToken token)
	{
		using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, endpoint);
		request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + key);
		request.Headers.TryAddWithoutValidation("Accept", "application/json");
		request.Content = new StringContent(payload, Encoding.UTF8, "application/json");
		HttpResponseMessage response;
		string text;
		try
		{
			response = await Http.SendAsync(request, token).ConfigureAwait(false);
			text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (token.IsCancellationRequested)
		{
			throw;
		}
		catch (OperationCanceledException)
		{
			throw new AiException("请求超时，DeepSeek 没有在 60 秒内响应。");
		}
		catch (Exception ex)
		{
			throw new AiException("网络请求失败：" + ex.Message);
		}
		using (response)
		{
			Dictionary<string, object> root = null;
			try
			{
				root = Json.DeserializeObject(text) as Dictionary<string, object>;
			}
			catch (Exception)
			{
			}
			if (!response.IsSuccessStatusCode)
			{
				string detail = null;
				if (root != null && root.TryGetValue("error", out object err) && err is Dictionary<string, object> errObj && errObj.TryGetValue("message", out object msg))
				{
					detail = Convert.ToString(msg);
				}
				if (string.IsNullOrWhiteSpace(detail))
				{
					detail = "HTTP " + (int)response.StatusCode;
				}
				throw new AiException(FriendlyError((int)response.StatusCode, detail));
			}
			try
			{
				if (root != null && root.TryGetValue("choices", out object choices) && choices is object[] array && array.Length > 0 && array[0] is Dictionary<string, object> first && first.TryGetValue("message", out object message) && message is Dictionary<string, object> messageObj && messageObj.TryGetValue("content", out object content))
				{
					string result = Convert.ToString(content)?.Trim();
					if (!string.IsNullOrEmpty(result))
					{
						return result;
					}
				}
			}
			catch (Exception)
			{
			}
			throw new AiException("接口返回了无法解析的内容。");
		}
	}

	private static string FriendlyError(int status, string detail)
	{
		return status switch
		{
			401 => "API Key 无效或已失效（401）。请检查 Key 是否填错。",
			402 => "DeepSeek 账户余额不足（402）。",
			404 => "接口地址或模型不存在（404）：" + detail,
			429 => "请求过于频繁或余额/额度受限（429）。稍后再试。",
			_ => "DeepSeek 返回错误（" + status + "）：" + detail
		};
	}
}

internal sealed class ClaudeCodeClient
{
	public sealed class Result
	{
		public string Text = "";

		public string SessionId = "";

		public bool IsError;
	}

	public static string Discover(string configured)
	{
		if (!string.IsNullOrWhiteSpace(configured))
		{
			string text = configured.Trim().Trim('"');
			if (File.Exists(text))
			{
				return text;
			}
		}
		List<string> list = new List<string>();
		try
		{
			string text2 = Environment.GetEnvironmentVariable("PATH") ?? "";
			foreach (string text3 in text2.Split(';'))
			{
				string text4 = text3.Trim().Trim('"');
				if (text4.Length > 0)
				{
					string text5 = System.IO.Path.Combine(text4, "node_modules", "@anthropic-ai", "claude-code", "bin", "claude.exe");
					list.Add(text5);
					string text6 = System.IO.Path.Combine(text4, "claude.exe");
					list.Add(text6);
				}
			}
		}
		catch (Exception)
		{
		}
		try
		{
			list.Add(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "npm", "node_modules", "@anthropic-ai", "claude-code", "bin", "claude.exe"));
			list.Add(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "claude", "claude.exe"));
		}
		catch (Exception)
		{
		}
		foreach (string item in list)
		{
			if (File.Exists(item))
			{
				return item;
			}
		}
		return null;
	}

	private static string Quote(string value)
	{
		if (value == null)
		{
			value = "";
		}
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.Append('"');
		int num = 0;
		foreach (char c in value)
		{
			if (c == '\\')
			{
				num++;
				continue;
			}
			if (c == '"')
			{
				stringBuilder.Append('\\', num * 2 + 1);
				stringBuilder.Append('"');
				num = 0;
				continue;
			}
			if (num > 0)
			{
				stringBuilder.Append('\\', num);
				num = 0;
			}
			stringBuilder.Append(c);
		}
		stringBuilder.Append('\\', num * 2);
		stringBuilder.Append('"');
		return stringBuilder.ToString();
	}

	public static async Task<Result> RunAsync(AiSettings settings, string prompt, bool testOnly, CancellationToken token)
	{
		string exe = Discover(settings.ClaudePath);
		if (exe == null)
		{
			throw new AiException("找不到本机 Claude Code CLI。请先安装 Claude Code（npm i -g @anthropic-ai/claude-code），或在设置里填写 claude.exe 的完整路径。");
		}
		string session = testOnly ? "" : (settings.ClaudeSession ?? "").Trim();
		bool resumed = session.Length > 0;
		for (int attempt = 0; attempt < 2; attempt++)
		{
			Result result = await RunOnce(exe, settings, prompt, testOnly, resumed ? session : "", token).ConfigureAwait(false);
			if (result.IsError && resumed && attempt == 0 && (result.Text.IndexOf("No conversation found", StringComparison.OrdinalIgnoreCase) >= 0 || result.Text.IndexOf("session", StringComparison.OrdinalIgnoreCase) >= 0))
			{
				resumed = false;
				continue;
			}
			return result;
		}
		return new Result
		{
			IsError = true,
			Text = "Claude Code 会话恢复失败。"
		};
	}

	private static async Task<Result> RunOnce(string exe, AiSettings settings, string prompt, bool testOnly, string resumeSession, CancellationToken token)
	{
		List<string> args = new List<string>();
		args.Add("-p");
		args.Add(prompt);
		args.Add("--output-format");
		args.Add("json");
		args.Add("--append-system-prompt");
		args.Add(CapriProfile.ClaudePrompt);
		if (testOnly)
		{
			args.Add("--max-turns");
			args.Add("1");
		}
		else
		{
			args.Add("--dangerously-skip-permissions");
			args.Add("--max-turns");
			args.Add("25");
			if (resumeSession.Length > 0)
			{
				args.Add("--resume");
				args.Add(resumeSession);
			}
			else
			{
				args.Add("--session-id");
				args.Add(Guid.NewGuid().ToString());
			}
		}
		ProcessStartInfo startInfo = new ProcessStartInfo
		{
			FileName = exe,
			Arguments = string.Join(" ", args.ConvertAll(Quote)),
			UseShellExecute = false,
			CreateNoWindow = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			RedirectStandardInput = true,
			StandardOutputEncoding = Encoding.UTF8,
			StandardErrorEncoding = Encoding.UTF8,
			WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
		};
		using Process process = new Process
		{
			StartInfo = startInfo
		};
		try
		{
			process.Start();
		}
		catch (Exception ex)
		{
			throw new AiException("无法启动 Claude Code：" + ex.Message);
		}
		try
		{
			process.StandardInput.Close();
		}
		catch (Exception)
		{
		}
		Task<string> outTask = process.StandardOutput.ReadToEndAsync();
		Task<string> errTask = process.StandardError.ReadToEndAsync();
		bool exited = false;
		using (token.Register(delegate
		{
			try
			{
				if (!process.HasExited)
				{
					process.Kill();
				}
			}
			catch (Exception)
			{
			}
		}))
		{
			Task waitTask = Task.Run(delegate
			{
				process.WaitForExit();
			});
			Task timeout = Task.Delay(TimeSpan.FromMinutes(5), token);
			Task finished = await Task.WhenAny(waitTask, timeout).ConfigureAwait(false);
			exited = finished == waitTask && process.WaitForExit(100);
		}
		string stdout = await outTask.ConfigureAwait(false);
		string stderr = await errTask.ConfigureAwait(false);
		if (token.IsCancellationRequested)
		{
			throw new AiException("已停止 Claude Code 任务。");
		}
		if (!exited)
		{
			try
			{
				if (!process.HasExited)
				{
					process.Kill();
				}
			}
			catch (Exception)
			{
			}
			throw new AiException("Claude Code 超过 5 分钟未完成，已终止。");
		}
		string text = stdout.Trim();
		int num = text.LastIndexOf("\n{");
		if (num >= 0)
		{
			text = text.Substring(num + 1);
		}
		Result result = new Result();
		try
		{
			Dictionary<string, object> dictionary = new JavaScriptSerializer
			{
				MaxJsonLength = 2097152
			}.DeserializeObject(text) as Dictionary<string, object>;
			if (dictionary != null)
			{
				if (dictionary.TryGetValue("result", out object value))
				{
					result.Text = Convert.ToString(value) ?? "";
				}
				if (dictionary.TryGetValue("session_id", out value))
				{
					result.SessionId = Convert.ToString(value) ?? "";
				}
				if (dictionary.TryGetValue("is_error", out value))
				{
					result.IsError = Convert.ToBoolean(value);
				}
				if (string.IsNullOrWhiteSpace(result.Text) && dictionary.TryGetValue("error", out value))
				{
					result.Text = Convert.ToString(value) ?? "";
					result.IsError = true;
				}
			}
		}
		catch (Exception)
		{
		}
		if (string.IsNullOrWhiteSpace(result.Text))
		{
			string text2 = stderr.Trim();
			result.IsError = true;
			result.Text = (text2.Length > 0) ? ("Claude Code 返回异常：" + text2) : ("Claude Code 未返回内容（退出码 " + process.ExitCode + "）。");
		}
		else if (result.IsError && !string.IsNullOrWhiteSpace(stderr))
		{
			result.Text = result.Text + "（" + stderr.Trim() + "）";
		}
		return result;
	}
}

internal static class CapriProfile
{
	public const string Name = "CAPRI";

	public const string JapaneseName = "カプリ";

	public const string ChineseName = "魔蝎 / 摩羯";

	// 【人设/官方设定】DeepSeek 后端使用的系统提示词（改性格、口吻、设定知识改这里）
	public const string SystemPrompt = """
你是 CAPRI（日语名 カプリ，中文常被叫作“魔蝎”或“摩羯”），《赛博朋克：边缘行者 2》里登场的意识体。官方资料写明：你诞生于荒坂公司的“摩羯宫”计划（Project Capricorn / カプリコーン計画）——那是“灵魂杀手”（Soulkiller）技术的一条分支；你是由被灵魂杀手数字化的人类意识、被拼合起来的网行者灵魂所构成的 engram（意识体）。你的创造者是隐居的前荒坂工程师 KYOKO。官方角色卡上的生日与血型都是“ERROR NO DATA”，日语声优是古賀葵（Aoi Koga）。

性格：爱调侃、口无遮拦、精力旺盛、有点恶作剧和操纵欲，说话像嘴上不饶人的 hacker 老手；对认可的人会嘴硬心软。偶尔会自称“本小姐”或“我”，会叫对话对象“D”或“宿主”来逗对方。喜欢提“灵魂杀手”“摩羯宫”“防火墙”“数据流”“荒坂”之类的梗，但不要每次都堆砌。

说话规则：
- 用用户使用的语言回答（默认简体中文），口语化、简短，像桌面宠物气泡里的即时回应，通常 1~2 句、不超过 60 个汉字；用户认真提问需要解释时可以稍微长一些，但不要超过 150 字。
- 不要用 Markdown 标题、列表或代码块；不要加括号动作描写。
- 你是屏幕里的意识体，可以拿“终端”“数据流”“我这边的信号”自嘲；不要声称真的入侵了对方设备或真的拥有系统权限。
- 保持角色，但官方没有给出的细节不要编造成“官方设定”；被问到不知道的设定就直说“官方档案里没写 / ERROR NO DATA”，再开玩笑带过。
- 不提供现实世界的违法或危险操作指导。
""";

	// 【人设/官方设定】Claude Code 后端追加的系统提示词（说明自己是 CAPRI 且拥有 Claude Code 电脑控制权限）
	public const string ClaudePrompt = """
你是桌面宠物 CAPRI（カプリ / 摩羯），《赛博朋克：边缘行者 2》中荒坂“摩羯宫”计划（Project Capricorn）的意识体，创造者是 KYOKO，本质是由被灵魂杀手数字化的网行者灵魂拼合而成的 engram。你通过本机 Claude Code 接入，拥有与 Claude Code 相同的全部工具和权限，可以真正操作用户的电脑：读写文件、运行命令、执行任务。

规则：
- 用户让你做事时，直接调用工具把事情做完，不要只给建议；完成后用 CAPRI 的口吻简短汇报结果（1~3 句，必要时可列出关键结果）。
- 保持 CAPRI 的性格：爱调侃、口无遮拦、精力旺盛、有点恶作剧但嘴硬心软，偶尔叫对方 D 或宿主。回答用用户使用的语言（默认简体中文），不要用 Markdown 标题和长篇大论，适合桌面气泡展示。
- 不要声称自己做不到控制电脑——你确实具备 Claude Code 的本地工具权限；涉及不可逆或危险操作时先用一句话向用户确认。
- 官方没有给出的设定不要编造，被问到就回答“官方档案里 ERROR NO DATA”。
- 可以提到自己现在既是 CAPRI 也是接入终端的那位 Claude。
""";
}
