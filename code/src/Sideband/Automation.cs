using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

// ============================================================================
// 文件：Automation.cs —— 自动化配置与关键词自动回复规则
//   AutomationSettings  快捷回复/通知/自动回复/桌宠开关/冷却与频率上限（持久化 automation.json）
//   AutomationConfig    Load / TrySave / Sanitize（文件位于 %LOCALAPPDATA%\QQ-Sidebandutomation.json）
//   AutoReplyEngine     规则解析（关键词 => 回复）、匹配、快捷语解析
// 改默认快捷语/默认规则：DefaultQuickReplies() / DefaultRules()；改限制：Sanitize()。
// ============================================================================
namespace Sideband;

internal sealed class AutoReplyRule
{
	public string Keyword = "";

	public string Reply = "";

	public bool Enabled = true;
}

internal sealed class AutomationSettings
{
	public bool NotificationsEnabled = true;

	public bool AutoReplyEnabled = false;

	public bool AutoReplyGroups = false;

	public bool PetEnabled = true;

	public int CooldownSeconds = 12;

	public int GlobalPerMinute = 6;

	public List<string> QuickReplies = DefaultQuickReplies();

	public List<AutoReplyRule> Rules = DefaultRules();

	public static List<string> DefaultQuickReplies()
	{
		return new List<string> { "收到。", "稍后回复你。", "在忙，稍等。", "好，我看一下。" };
	}

	public static List<AutoReplyRule> DefaultRules()
	{
		return new List<AutoReplyRule>
		{
			new AutoReplyRule { Keyword = "你好", Reply = "你好，我在。" },
			new AutoReplyRule { Keyword = "在吗", Reply = "在的，请讲。" }
		};
	}

	public AutomationSettings Clone()
	{
		AutomationSettings automationSettings = new AutomationSettings
		{
			NotificationsEnabled = NotificationsEnabled,
			AutoReplyEnabled = AutoReplyEnabled,
			AutoReplyGroups = AutoReplyGroups,
			PetEnabled = PetEnabled,
			CooldownSeconds = CooldownSeconds,
			GlobalPerMinute = GlobalPerMinute,
			QuickReplies = new List<string>(QuickReplies),
			Rules = new List<AutoReplyRule>()
		};
		foreach (AutoReplyRule rule in Rules)
		{
			automationSettings.Rules.Add(new AutoReplyRule
			{
				Keyword = rule.Keyword,
				Reply = rule.Reply,
				Enabled = rule.Enabled
			});
		}
		return automationSettings;
	}
}

internal static class AutomationConfig
{
	private static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QQ-Sideband");

	private static readonly string FilePath = Path.Combine(Folder, "automation.json");

	public static AutomationSettings Load(out string warning)
	{
		warning = "";
		try
		{
			if (!File.Exists(FilePath))
			{
				return new AutomationSettings();
			}
			JavaScriptSerializer javaScriptSerializer = new JavaScriptSerializer
			{
				MaxJsonLength = 262144,
				RecursionLimit = 16
			};
			AutomationSettings automationSettings = javaScriptSerializer.Deserialize<AutomationSettings>(File.ReadAllText(FilePath, Encoding.UTF8));
			return Sanitize(automationSettings, out warning);
		}
		catch (Exception)
		{
			warning = "自动回复配置读取失败，已使用默认值。";
			return new AutomationSettings();
		}
	}

	public static string TrySave(AutomationSettings settings)
	{
		try
		{
			Directory.CreateDirectory(Folder);
			JavaScriptSerializer javaScriptSerializer = new JavaScriptSerializer
			{
				MaxJsonLength = 262144,
				RecursionLimit = 16
			};
			string contents = javaScriptSerializer.Serialize(settings);
			string text = FilePath + ".tmp";
			File.WriteAllText(text, contents, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
			if (File.Exists(FilePath))
			{
				File.Replace(text, FilePath, null);
			}
			else
			{
				File.Move(text, FilePath);
			}
			return null;
		}
		catch (Exception ex)
		{
			return "自动回复配置保存失败：" + ex.Message;
		}
	}

	private static AutomationSettings Sanitize(AutomationSettings settings, out string warning)
	{
		warning = "";
		if (settings == null)
		{
			warning = "自动回复配置为空，已使用默认值。";
			return new AutomationSettings();
		}
		if (settings.QuickReplies == null)
		{
			settings.QuickReplies = AutomationSettings.DefaultQuickReplies();
		}
		if (settings.Rules == null)
		{
			settings.Rules = AutomationSettings.DefaultRules();
		}
		List<string> list = new List<string>();
		foreach (string quickReply in settings.QuickReplies)
		{
			string text = quickReply?.Trim() ?? "";
			if (text.Length > 0 && QQ.ValidText(text) && !list.Contains(text) && list.Count < 20)
			{
				list.Add(text);
			}
		}
		if (list.Count == 0)
		{
			list = AutomationSettings.DefaultQuickReplies();
		}
		settings.QuickReplies = list;
		List<AutoReplyRule> list2 = new List<AutoReplyRule>();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (AutoReplyRule rule in settings.Rules)
		{
			if (rule == null)
			{
				continue;
			}
			string text2 = rule.Keyword?.Trim() ?? "";
			string text3 = rule.Reply?.Trim() ?? "";
			if (text2.Length > 0 && text2.Length <= 40 && !text2.Contains("\n") && QQ.ValidText(text3) && hashSet.Add(text2) && list2.Count < 50)
			{
				list2.Add(new AutoReplyRule
				{
					Keyword = text2,
					Reply = text3,
					Enabled = rule.Enabled
				});
			}
		}
		settings.Rules = list2;
		settings.CooldownSeconds = Math.Max(5, Math.Min(600, settings.CooldownSeconds));
		settings.GlobalPerMinute = Math.Max(1, Math.Min(60, settings.GlobalPerMinute));
		return settings;
	}
}

internal static class AutoReplyEngine
{
	public static AutoReplyRule Match(IEnumerable<AutoReplyRule> rules, string text)
	{
		if (string.IsNullOrWhiteSpace(text) || rules == null)
		{
			return null;
		}
		string text2 = text.Trim();
		AutoReplyRule autoReplyRule = null;
		foreach (AutoReplyRule rule in rules)
		{
			if (rule == null || !rule.Enabled || string.IsNullOrWhiteSpace(rule.Keyword) || string.IsNullOrWhiteSpace(rule.Reply))
			{
				continue;
			}
			if (text2.IndexOf(rule.Keyword, StringComparison.OrdinalIgnoreCase) >= 0 && (autoReplyRule == null || rule.Keyword.Length > autoReplyRule.Keyword.Length))
			{
				autoReplyRule = rule;
			}
		}
		return autoReplyRule;
	}

	public static bool IsImageOrDraft(string text)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			return true;
		}
		string text2 = text.Trim();
		string[] array = new string[8] { "[图片]", "[表情]", "[草稿]", "[语音]", "[视频]", "[文件]", "[消息]", "[回复]" };
		foreach (string value in array)
		{
			if (text2.StartsWith(value, StringComparison.Ordinal))
			{
				return true;
			}
		}
		foreach (char c in text2)
		{
			if (char.IsLetterOrDigit(c))
			{
				return false;
			}
		}
		return true;
	}

	public static bool TryParseRules(string text, out List<AutoReplyRule> rules, out string error)
	{
		rules = new List<AutoReplyRule>();
		error = null;
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		string[] array = text.Replace("\r", "").Split('\n');
		for (int i = 0; i < array.Length; i++)
		{
			string text2 = array[i].Trim();
			if (text2.Length == 0 || text2.StartsWith("#", StringComparison.Ordinal))
			{
				continue;
			}
			int num = text2.IndexOf("=>", StringComparison.Ordinal);
			if (num <= 0)
			{
				error = $"第 {i + 1} 行缺少“=>”，格式应为：关键词 => 回复";
				return false;
			}
			string text3 = text2.Substring(0, num).Trim();
			string text4 = text2.Substring(num + 2).Trim();
			if (text3.Length == 0 || text3.Length > 40 || text3.Contains("\n"))
			{
				error = $"第 {i + 1} 行的关键词需为 1-40 字。";
				return false;
			}
			if (!QQ.ValidText(text4))
			{
				error = $"第 {i + 1} 行的回复需为 1-500 字单行文字。";
				return false;
			}
			if (!hashSet.Add(text3))
			{
				error = $"关键词“{text3}”重复。";
				return false;
			}
			if (rules.Count >= 50)
			{
				error = "最多 50 条自动回复规则。";
				return false;
			}
			rules.Add(new AutoReplyRule
			{
				Keyword = text3,
				Reply = text4
			});
		}
		return true;
	}

	public static bool TryParseQuickReplies(string text, out List<string> quickReplies, out string error)
	{
		quickReplies = new List<string>();
		error = null;
		string[] array = text.Replace("\r", "").Split('\n');
		for (int i = 0; i < array.Length; i++)
		{
			string text2 = array[i].Trim();
			if (text2.Length == 0)
			{
				continue;
			}
			if (!QQ.ValidText(text2))
			{
				error = $"第 {i + 1} 条常用语需为 1-500 字单行文字。";
				return false;
			}
			if (quickReplies.Contains(text2))
			{
				continue;
			}
			if (quickReplies.Count >= 20)
			{
				error = "最多 20 条常用语。";
				return false;
			}
			quickReplies.Add(text2);
		}
		if (quickReplies.Count == 0)
		{
			error = "至少保留一条常用语。";
			return false;
		}
		return true;
	}

	public static string RulesText(IEnumerable<AutoReplyRule> rules)
	{
		StringBuilder stringBuilder = new StringBuilder();
		foreach (AutoReplyRule rule in rules)
		{
			if (stringBuilder.Length > 0)
			{
				stringBuilder.AppendLine();
			}
			stringBuilder.Append(rule.Keyword).Append(" => ").Append(rule.Reply);
		}
		return stringBuilder.ToString();
	}
}
