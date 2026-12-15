using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

// ============================================================================
// 文件：Changes.cs —— 记录 QQ 会话列表变化（尾消息快照对比），供扫描轮询去重
// ============================================================================
namespace Sideband;

internal sealed class Changes
{
	private struct Stamp
	{
		public int Preview;

		public int Unread;

		public bool PreviewAhead;

		public bool BadgeAhead;

		public bool Mine;

		public string TailId;

		public string AfterId;
	}

	private readonly Dictionary<string, Stamp> stamps = new Dictionary<string, Stamp>();

	private readonly HashSet<IntPtr> ready = new HashSet<IntPtr>();

	private readonly Queue<(string Key, string Id)> sent = new Queue<(string, string)>();

	public void NoteSent(string key, string id)
	{
		if (!string.IsNullOrEmpty(id) && !sent.Contains((key, id)))
		{
			sent.Enqueue((key, id));
			if (sent.Count > 64)
			{
				sent.Dequeue();
			}
		}
	}

	public Dictionary<string, (string Id, int Preview)> CurrentTails()
	{
		return stamps.Where((KeyValuePair<string, Stamp> x) => x.Value.TailId != null).ToDictionary((KeyValuePair<string, Stamp> x) => x.Key, (KeyValuePair<string, Stamp> x) => (TailId: x.Value.TailId, Preview: x.Value.Preview));
	}

	public void Reset()
	{
		stamps.Clear();
		ready.Clear();
		sent.Clear();
	}

	private bool UpdateBubble(Row row, bool known, Stamp last, bool baseline)
	{
		string key = row.Key;
		bool flag = known && row.TailId == last.TailId;
		if (!row.Incoming || sent.Contains((key, row.TailId)))
		{
			if (last.AfterId == row.TailId)
			{
				return false;
			}
			stamps[key] = new Stamp
			{
				TailId = row.TailId,
				Mine = true,
				Preview = (row.Preview?.GetHashCode() ?? 0),
				Unread = Number(row.Badge)
			};
			return false;
		}
		if (string.IsNullOrWhiteSpace(row.TailText))
		{
			return false;
		}
		int hashCode = row.TailText.GetHashCode();
		bool flag2 = !known || hashCode != last.Preview;
		if (flag && (last.Mine || !flag2 || row.TailText != row.Preview))
		{
			return false;
		}
		bool flag3 = !flag && (last.Mine || (last.TailId != null && row.PreviousId == last.TailId) || (last.TailId != null && row.BeforeReplyId == last.TailId) || (row.PreviousId != null && sent.Contains((key, row.PreviousId)) && last.AfterId != row.PreviousId));
		int num = Number(row.Badge);
		stamps[key] = new Stamp
		{
			TailId = row.TailId,
			AfterId = row.PreviousId,
			Preview = hashCode,
			Unread = num
		};
		if (baseline || !known || !row.FreshTime || !(flag2 || flag3))
		{
			return false;
		}
		if (num > last.Unread + 1 && !row.Badge.Contains("+"))
		{
			row.Unavailable = num - last.Unread - 1;
		}
		return true;
	}

	public List<Row> Update(List<Row> rows)
	{
		List<Row> list = new List<Row>();
		foreach (IGrouping<IntPtr, Row> item in from x in rows
			group x by x.Window)
		{
			bool flag = ready.Add(item.Key);
			foreach (IGrouping<string, Row> item2 in from r in item
				group r by r.Name)
			{
				if (item2.Count() != 1)
				{
					stamps.Remove(item2.First().Key);
					continue;
				}
				Row row = item2.First();
				Stamp value;
				bool flag2 = stamps.TryGetValue(row.Key, out value);
				if (row.HasBubble)
				{
					if (UpdateBubble(row, flag2, value, flag))
					{
						list.Add(row);
					}
				}
				else
				{
					if (flag2 && row.Selected && (value.TailId != null || string.IsNullOrEmpty(row.Badge) || sent.Any(((string Key, string Id) x) => x.Key == row.Key)))
					{
						continue;
					}
					bool flag3 = string.IsNullOrEmpty(row.Preview) || row.Preview.StartsWith("[草稿]");
					if (flag2 && flag3)
					{
						if (Number(row.Badge) > value.Unread)
						{
							value.BadgeAhead = true;
							stamps[row.Key] = value;
						}
						continue;
					}
					Stamp stamp = default(Stamp);
					stamp.Preview = row.Preview?.GetHashCode() ?? 0;
					stamp.Unread = Number(row.Badge);
					Stamp value2 = stamp;
					bool flag4 = !flag2 || value2.Preview != value.Preview;
					int num = (flag2 ? (value2.Unread - value.Unread) : 0);
					bool flag5 = value2.Unread > 0 && !row.Badge.Contains("+") && !row.Muted;
					if (flag2 && row.FreshTime)
					{
						value2.PreviewAhead = num == 0 && flag4 && flag5 && !row.Selected;
						if (flag5 && num == 1 && !flag4 && value.PreviewAhead)
						{
							stamps[row.Key] = value2;
							continue;
						}
						if (flag5 && (value.Unread > 0 || value.Mine) && num == 1 && !flag4 && !value.BadgeAhead)
						{
							value.BadgeAhead = true;
							stamps[row.Key] = value;
							continue;
						}
					}
					stamps[row.Key] = value2;
					if (flag || flag3 || !row.FreshTime)
					{
						continue;
					}
					row.Unavailable = ((num > 1 && !row.Badge.Contains("+")) ? (num - 1) : 0);
					if (row.Selected)
					{
						if (flag2 && num > 0)
						{
							list.Add(row);
						}
					}
					else if (!string.IsNullOrEmpty(row.Badge) && (flag4 || num > 0))
					{
						list.Add(row);
					}
					else if (row.Muted && flag2 && flag4 && row.Preview.Contains("："))
					{
						list.Add(row);
					}
				}
			}
		}
		return list;
	}

	private static int Number(string s)
	{
		if (string.IsNullOrEmpty(s) || !int.TryParse(Regex.Match(s, "\\d+").Value, out var result))
		{
			return 0;
		}
		return result;
	}
}
