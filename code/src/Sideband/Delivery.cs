// 文件：Delivery.cs —— 消息发送结果模型（成功/失败原因），供 UI 与自动回复判断
namespace Sideband;

internal sealed class Delivery
{
	public readonly string Error;

	public readonly string BubbleId;

	public static readonly Delivery Accepted = new Delivery("");

	public static readonly Delivery Unconfirmed = new Delivery("发送结果未知，已保留草稿并锁定本轮相同内容。请先核对 QQ。");

	private Delivery(string error, string bubbleId = null)
	{
		Error = error;
		BubbleId = bubbleId;
	}

	public static Delivery Confirmed(string bubbleId)
	{
		return new Delivery("", bubbleId);
	}

	public static Delivery Failed(string cause)
	{
		return new Delivery(cause);
	}
}
