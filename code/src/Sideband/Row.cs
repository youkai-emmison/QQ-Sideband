using System;
using System.Collections.Generic;
using System.Windows.Automation;

// 文件：Row.cs —— QQ 侧边会话列表一行的数据模型（会话名、未读、预览、尾消息等）
namespace Sideband;

internal class Row
{
	public IntPtr Window;

	public string Name;

	public string Time;

	public string Preview;

	public string Badge;

	public string Id;

	public bool Selected;

	public bool Muted;

	public bool Incoming;

	public bool InTray;

	public string TailId;

	public string PreviousId;

	public string BeforeReplyId;

	public string TailText;

	public int Unavailable;

	public long Account;

	public long Peer;

	public bool Group;

	public AutomationElement Element;

	public bool HasBubble
	{
		get
		{
			if (Selected)
			{
				return TailId != null;
			}
			return false;
		}
	}

	public string Message
	{
		get
		{
			if (!HasBubble)
			{
				return Preview;
			}
			return TailText;
		}
	}

	public string Key
	{
		get
		{
			if (Peer <= 0)
			{
				return Window + "/" + Name;
			}
			return string.Format("bot/{0}/{1}/{2}", Account, Group ? "g" : "p", Peer);
		}
	}

	public bool FreshTime
	{
		get
		{
			if (!(Time == DateTime.Now.ToString("HH:mm")) && !(Time == DateTime.Now.ToString("H:mm")) && !(Time == DateTime.Now.AddMinutes(-1.0).ToString("HH:mm")))
			{
				return Time == "刚刚";
			}
			return true;
		}
	}

	public bool Matches(HashSet<string> names)
	{
		if (names.Count != 0 && !names.Contains(Name))
		{
			if (Peer > 0)
			{
				return names.Contains(Peer.ToString());
			}
			return false;
		}
		return true;
	}
}
