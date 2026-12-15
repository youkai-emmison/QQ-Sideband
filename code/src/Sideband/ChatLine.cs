using System;

// 文件：ChatLine.cs —— 单条聊天消息的数据模型（发送方/文本/时间等）
namespace Sideband;

internal sealed class ChatLine
{
	public readonly string Text;

	public readonly string Time;

	public readonly string PreviousId;

	public readonly bool Mine;

	public readonly bool Auto;

	public ChatLine(string text, bool mine, string time, string previousId = null, bool auto = false)
	{
		PreviousId = previousId;
		Text = text;
		Mine = mine;
		Auto = auto;
		Time = time ?? DateTime.Now.ToString("HH:mm");
	}
}
