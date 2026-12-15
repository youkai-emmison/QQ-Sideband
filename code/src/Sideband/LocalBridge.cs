using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

// ============================================================================
// 文件：LocalBridge.cs —— OneBot v11 本机正向 WebSocket 桥接（收发消息、事件分发）
// 启用方式：设置窗口填写端口/QQ 号/访问令牌，配置 DPAPI 加密存 local-v11.bin
// ============================================================================
namespace Sideband;

internal sealed class LocalBridge : IDisposable
{
	private sealed class Connection : IDisposable
	{
		private readonly ClientWebSocket socket = new ClientWebSocket();

		private readonly JavaScriptSerializer codec = new JavaScriptSerializer
		{
			MaxJsonLength = 524288,
			RecursionLimit = 32
		};

		private readonly Dictionary<string, TaskCompletionSource<Dictionary<string, object>>> pending = new Dictionary<string, TaskCompletionSource<Dictionary<string, object>>>();

		private readonly SemaphoreSlim writer = new SemaphoreSlim(1);

		public readonly Dictionary<long, Queue<Row>> WaitingForName = new Dictionary<long, Queue<Row>>();

		public bool Verified;

		public Task Connect(int port, string token, CancellationToken ct)
		{
			socket.Options.Proxy = new WebProxy();
			if (token.Length > 0)
			{
				socket.Options.SetRequestHeader("Authorization", "Bearer " + token);
			}
			return socket.ConnectAsync(new Uri($"ws://127.0.0.1:{port}/"), ct);
		}

		public async Task<Dictionary<string, object>> Call(string action, Dictionary<string, object> args, Action dispatched = null)
		{
			string id = Guid.NewGuid().ToString("N");
			byte[] body = Encoding.UTF8.GetBytes(codec.Serialize(new
			{
				action = action,
				@params = args,
				echo = id
			}));
			TaskCompletionSource<Dictionary<string, object>> reply = new TaskCompletionSource<Dictionary<string, object>>(TaskCreationOptions.RunContinuationsAsynchronously);
			using CancellationTokenSource timer = new CancellationTokenSource(4500);
			using (timer.Token.Register(delegate
			{
				reply.TrySetCanceled();
			}))
			{
				pending.Add(id, reply);
				try
				{
					await writer.WaitAsync(timer.Token);
					try
					{
						if (socket.State != WebSocketState.Open)
						{
							throw new IOException();
						}
						dispatched?.Invoke();
						await socket.SendAsync(new ArraySegment<byte>(body), WebSocketMessageType.Text, endOfMessage: true, timer.Token);
					}
					finally
					{
						writer.Release();
					}
					return await reply.Task;
				}
				finally
				{
					pending.Remove(id);
				}
			}
		}

		public async Task Read(Action<Dictionary<string, object>> onEvent, CancellationToken ct)
		{
			byte[] buf = new byte[8192];
			try
			{
				while (!ct.IsCancellationRequested)
				{
					using MemoryStream memory = new MemoryStream();
					WebSocketReceiveResult webSocketReceiveResult;
					do
					{
						webSocketReceiveResult = await socket.ReceiveAsync(new ArraySegment<byte>(buf), ct);
						if (webSocketReceiveResult.MessageType != 0 || memory.Length + webSocketReceiveResult.Count > 524288)
						{
							throw new IOException();
						}
						memory.Write(buf, 0, webSocketReceiveResult.Count);
					}
					while (!webSocketReceiveResult.EndOfMessage);
					if (codec.DeserializeObject(Encoding.UTF8.GetString(memory.ToArray())) is Dictionary<string, object> dictionary)
					{
						string text = Get(dictionary, "echo");
						if (text.Length > 0 && pending.TryGetValue(text, out var value))
						{
							value.TrySetResult(dictionary);
						}
						else if (Verified && Get(dictionary, "post_type") == "message")
						{
							onEvent(dictionary);
						}
					}
				}
			}
			catch (Exception)
			{
			}
			finally
			{
				Verified = false;
				foreach (TaskCompletionSource<Dictionary<string, object>> value2 in pending.Values)
				{
					value2.TrySetCanceled();
				}
			}
		}

		public void Dispose()
		{
			Verified = false;
			socket.Dispose();
		}
	}

	private readonly int port;

	private readonly long account;

	private readonly string token;

	private readonly Action<string> status;

	private readonly Action<Row> received;

	private readonly CancellationTokenSource stop = new CancellationTokenSource();

	private readonly HashSet<string> seen = new HashSet<string>();

	private readonly Queue<string> recent = new Queue<string>();

	private readonly Dictionary<long, string> groups = new Dictionary<long, string>();

	private Connection current;

	public LocalBridge(int port, long account, string token, Action<string> status, Action<Row> received)
	{
		this.port = port;
		this.account = account;
		this.token = token;
		this.status = status;
		this.received = received;
	}

	private static string Get(Dictionary<string, object> obj, string key)
	{
		if (obj == null || !obj.TryGetValue(key, out var value))
		{
			return "";
		}
		return Convert.ToString(value, CultureInfo.InvariantCulture);
	}

	private static long Number(Dictionary<string, object> obj, string key)
	{
		if (!long.TryParse(Get(obj, key), out var result))
		{
			return 0L;
		}
		return result;
	}

	private static Dictionary<string, object> Child(Dictionary<string, object> obj, string key)
	{
		if (obj == null || !obj.TryGetValue(key, out var value))
		{
			return null;
		}
		return value as Dictionary<string, object>;
	}

	private static bool Success(Dictionary<string, object> obj)
	{
		if (Get(obj, "status") == "ok")
		{
			return Get(obj, "retcode") == "0";
		}
		return false;
	}

	public async Task Run()
	{
		while (!stop.IsCancellationRequested)
		{
			string failure = "本机接口未连接 · 等待重连";
			Connection c = new Connection();
			try
			{
				current = c;
				try
				{
					status("正在核对本机接口…");
					using (CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(stop.Token))
					{
						timeout.CancelAfter(4000);
						await c.Connect(port, token, timeout.Token);
					}
					Task reading = c.Read(delegate(Dictionary<string, object> obj)
					{
						Accept(c, obj);
					}, stop.Token);
					Dictionary<string, object> obj2 = await c.Call("get_login_info", new Dictionary<string, object>());
					if (!Success(obj2) || Number(Child(obj2, "data"), "user_id") != account)
					{
						failure = "接口账号不匹配 · 已阻止收发";
					}
					else if (!reading.IsCompleted && !stop.IsCancellationRequested)
					{
						c.Verified = true;
						status("本机接口已连接 · 托盘收发");
						await reading;
					}
				}
				catch (Exception)
				{
				}
				finally
				{
					current = null;
				}
			}
			finally
			{
				if (c != null)
				{
					((IDisposable)c).Dispose();
				}
			}
			if (!stop.IsCancellationRequested)
			{
				status(failure);
				try
				{
					await Task.Delay(5000, stop.Token);
				}
				catch (OperationCanceledException)
				{
					break;
				}
				continue;
			}
			break;
		}
	}

	private static string Body(Dictionary<string, object> evt)
	{
		if (!evt.TryGetValue("message", out var value))
		{
			return "";
		}
		if (value is string result)
		{
			return result;
		}
		if (!(value is object[] source))
		{
			return "";
		}
		return string.Concat(from part in source.OfType<Dictionary<string, object>>()
			select Get(part, "type") switch
			{
				"text" => Get(Child(part, "data"), "text"),
				"image" => "[图片]",
				"face" => "[表情]",
				"at" => "@" + Get(Child(part, "data"), "qq") + " ",
				"reply" => "[回复] ",
				_ => "[消息]",
			});
	}

	private async void Accept(Connection c, Dictionary<string, object> evt)
	{
		try
		{
			string text = Get(evt, "message_type");
			bool flag = text == "group";
			long num = Number(evt, "user_id");
			long peer = (flag ? Number(evt, "group_id") : num);
			string text2 = Get(evt, "message_id");
			long num2 = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - Number(evt, "time");
			if (stop.IsCancellationRequested || current != c || Number(evt, "self_id") != account || (!flag && text != "private") || peer <= 0 || num <= 0 || num == account || text2.Length == 0 || num2 > 90 || num2 < -60)
			{
				return;
			}
			string item = text + "/" + peer + "/" + text2;
			if (!seen.Add(item))
			{
				return;
			}
			recent.Enqueue(item);
			if (recent.Count > 2048)
			{
				seen.Remove(recent.Dequeue());
			}
			Dictionary<string, object> obj = Child(evt, "sender");
			string name2 = Get(obj, flag ? "card" : "remark");
			if (string.IsNullOrWhiteSpace(name2))
			{
				name2 = Get(obj, "nickname");
			}
			if (string.IsNullOrWhiteSpace(name2))
			{
				name2 = num.ToString();
			}
			string text3 = Body(evt);
			if (string.IsNullOrWhiteSpace(text3))
			{
				return;
			}
			if (flag)
			{
				text3 = name2 + "：" + text3;
			}
			Row row = new Row
			{
				Account = account,
				Peer = peer,
				Group = flag,
				Name = name2,
				Id = text2,
				Incoming = true,
				Preview = ((text3.Length <= 1800) ? text3 : (text3.Substring(0, 1800) + "…"))
			};
			if (flag)
			{
				if (c.WaitingForName.TryGetValue(peer, out var queue))
				{
					if (queue.Count < 128)
					{
						queue.Enqueue(row);
					}
					return;
				}
				name2 = Get(evt, "group_name");
				if (name2.Length == 0 && !groups.TryGetValue(peer, out name2))
				{
					Dictionary<long, Queue<Row>> waitingForName = c.WaitingForName;
					long key = peer;
					Queue<Row> value;
					queue = (value = new Queue<Row>());
					waitingForName[key] = value;
					queue.Enqueue(row);
					try
					{
						Dictionary<string, object> obj2 = await c.Call("get_group_info", new Dictionary<string, object> { { "group_id", peer } });
						if (Success(obj2))
						{
							name2 = Get(Child(obj2, "data"), "group_name");
						}
					}
					catch (Exception)
					{
					}
					c.WaitingForName.Remove(peer);
				}
				if (stop.IsCancellationRequested || current != c || !c.Verified)
				{
					return;
				}
				if (string.IsNullOrEmpty(name2))
				{
					name2 = "群 " + peer;
				}
				else
				{
					groups[peer] = name2;
				}
				if (queue != null)
				{
					{
						foreach (Row item2 in queue)
						{
							item2.Name = name2;
							received(item2);
						}
						return;
					}
				}
				row.Name = name2;
			}
			received(row);
		}
		catch (Exception)
		{
		}
	}

	public async Task<Delivery> Send(Row row, string text)
	{
		Connection c = current;
		bool attempted = false;
		if (!QQ.ValidText(text) || row.Account != account || row.Peer <= 0 || c == null || !c.Verified)
		{
			return Delivery.Failed("接口未就绪，草稿已保留。");
		}
		try
		{
			Dictionary<string, object> obj = await c.Call("get_login_info", new Dictionary<string, object>());
			if (current != c || !c.Verified || !Success(obj) || Number(Child(obj, "data"), "user_id") != account)
			{
				c.Dispose();
				return Delivery.Failed("未能确认发送账号，草稿已保留。");
			}
			string key = (row.Group ? "group_id" : "user_id");
			Dictionary<string, object> obj2 = await c.Call(row.Group ? "send_group_msg" : "send_private_msg", new Dictionary<string, object>
			{
				{ key, row.Peer },
				{ "message", text },
				{ "auto_escape", true }
			}, delegate
			{
				attempted = true;
			});
			if (Success(obj2) && Get(Child(obj2, "data"), "message_id").Length > 0)
			{
				return Delivery.Accepted;
			}
			if (Get(obj2, "status") == "failed")
			{
				return Delivery.Failed("本机接口拒绝了消息，草稿已保留。");
			}
			return Delivery.Unconfirmed;
		}
		catch (Exception)
		{
			return attempted ? Delivery.Unconfirmed : Delivery.Failed("本机接口无法连接，草稿已保留。");
		}
	}

	public void Dispose()
	{
		stop.Cancel();
		current?.Dispose();
	}
}
