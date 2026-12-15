using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

// 文件：Session.cs —— 侧边栏一个聊天会话的状态（消息列表、草稿、倒计时、Demo 标记等）
namespace Sideband;

internal sealed class Session
{
	public Row Row;

	public bool Demo;

	public bool Busy;

	public int Pending;

	public int Unavailable;

	public string Draft = "";

	public string Error = "";

	private readonly HashSet<string> uncertain = new HashSet<string>();

	public DateTime Activity = DateTime.UtcNow;

	public readonly List<ChatLine> Lines = new List<ChatLine>();

	public bool CanSubmit
	{
		get
		{
			if (!Busy && !string.IsNullOrWhiteSpace(Draft))
			{
				return !Blocked;
			}
			return false;
		}
	}

	public bool Blocked
	{
		get
		{
			if (uncertain.Count != 0)
			{
				return uncertain.Contains(Fingerprint(Draft));
			}
			return false;
		}
	}

	public double Left => 60.0 - (DateTime.UtcNow - Activity).TotalSeconds;

	public bool Keep
	{
		get
		{
			if (!Busy)
			{
				return Draft.Length > 0;
			}
			return true;
		}
	}

	public bool Expired
	{
		get
		{
			if (!Keep)
			{
				return Left <= 0.0;
			}
			return false;
		}
	}

	private static string Fingerprint(string text)
	{
		using SHA256 sHA = SHA256.Create();
		return Convert.ToBase64String(sHA.ComputeHash(Encoding.UTF8.GetBytes(text.Trim())));
	}

	public void Complete(string text, Delivery outcome, bool auto = false)
	{
		Busy = false;
		Error = outcome.Error;
		if (outcome == Delivery.Accepted || outcome.BubbleId != null)
		{
			int num = ((outcome.BubbleId == null) ? (-1) : Lines.FindLastIndex((ChatLine x) => x.PreviousId == outcome.BubbleId));
			if (num < 0)
			{
				Add(text, mine: true, null, null, auto);
			}
			else
			{
				Lines.Insert(num, new ChatLine(text, mine: true, Lines[num].Time, null, auto));
				if (Lines.Count > 30)
				{
					Lines.RemoveAt(0);
				}
			}
			Draft = "";
		}
		if (outcome == Delivery.Unconfirmed)
		{
			uncertain.Add(Fingerprint(text));
		}
		Touch();
	}

	public void Add(string text, bool mine = false, string time = null, string previousId = null, bool auto = false)
	{
		Lines.Add(new ChatLine(text, mine, time, previousId, auto));
		if (Lines.Count > 30)
		{
			Lines.RemoveAt(0);
		}
		Touch();
	}

	public void Touch()
	{
		Activity = DateTime.UtcNow;
	}
}
