using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using Microsoft.Win32.SafeHandles;

// ============================================================================
// 文件：QQ.cs —— 原版 QQ 侧边栏的 UI Automation 读取与消息发送
//   Scan()/Read()/ReadTail() 读取会话列表与消息；Reply()/Client 模拟输入并发送（含校验）
// 【运维注意】依赖 Windows UIA 与 QQ 界面结构，QQ 改版可能导致失效；改这里需在真实 QQ 上回归测试。
// ============================================================================
namespace Sideband;

internal static class QQ
{
	private struct Point
	{
		public int X;

		public int Y;
	}

	private struct Rect
	{
		public int Left;

		public int Top;

		public int Right;

		public int Bottom;
	}

	private sealed class Client : IDisposable
	{
		private readonly IntPtr handle;

		private readonly IntPtr owner;

		private readonly int pid;

		private readonly bool visible;

		private bool active;

		public bool SameSource
		{
			get
			{
				GetWindowThreadProcessId(handle, out var num);
				if (num == pid && visible == IsWindowVisible(handle))
				{
					return !IsMinimized(handle);
				}
				return false;
			}
		}

		public Client(IntPtr h, IntPtr sidebar)
		{
			handle = h;
			owner = sidebar;
			GetWindowThreadProcessId(h, out pid);
			visible = IsWindowVisible(h);
			Require(pid != 0 && (Windows().Contains(h) || Windows(alternate: true).Contains(h)), "原来的 QQ 窗口已关闭。");
			Require(!IsMinimized(h), "QQ 已最小化，请恢复后点 × 收到托盘。");
		}

		public void Check()
		{
			Require(owner != IntPtr.Zero && GetForegroundWindow() == owner, "侧边栏失去焦点，已停止。");
			Require(SameSource && GetForegroundWindow() != handle, "QQ 窗口状态变化，已停止。");
		}

		private void Guard(Action action)
		{
			Check();
			Require(LockSetForegroundWindow(1u), "无法保留侧边栏焦点，已停止。");
			try
			{
				action();
			}
			finally
			{
				LockSetForegroundWindow(2u);
			}
		}

		private void Message(uint type, int key = 0, int data = 0)
		{
			Check();
			Require(Dispatch(handle, type, (IntPtr)key, (IntPtr)data, 34u, 600u, out var _) != IntPtr.Zero, "QQ 没有响应，请检查草稿。");
		}

		public void Begin()
		{
			Guard(delegate
			{
				active = true;
				Message(134u, 1);
				Message(6u, 1);
				Message(7u);
			});
			if (!visible)
			{
				Thread.Sleep(120);
			}
			Check();
		}

		public void EndInput()
		{
			if (!active)
			{
				return;
			}
			active = false;
			uint[] array = new uint[3] { 8u, 6u, 134u };
			foreach (uint message in array)
			{
				if (SameSource && !(GetForegroundWindow() == handle))
				{
					Dispatch(handle, message, IntPtr.Zero, IntPtr.Zero, 34u, 250u, out var _);
					continue;
				}
				break;
			}
		}

		public void Dispose()
		{
			EndInput();
		}

		public void ActivateControl(AutomationElement item, string expected, Action commit = null)
		{
			AutomationElement.AutomationElementInformation current = item.Current;
			Require(current.ProcessId == pid && current.IsEnabled && Has(item, expected), "后台控件已变化，已停止。");
			if (visible || !item.TryGetCurrentPattern(InvokePattern.Pattern, out var action))
			{
				Click(item, commit);
				return;
			}
			Guard(delegate
			{
				commit?.Invoke();
				((InvokePattern)action).Invoke();
			});
			Check();
		}

		public void Click(AutomationElement item, Action commit = null)
		{
			AutomationElement.AutomationElementInformation current = item.Current;
			System.Windows.Rect boundingRectangle = current.BoundingRectangle;
			Require(current.ProcessId == pid && current.IsEnabled && !boundingRectangle.IsEmpty && boundingRectangle.Width > 2.0 && boundingRectangle.Height > 2.0, "后台控件不可用，请检查 QQ 会话。");
			Point point = default(Point);
			point.X = (int)(boundingRectangle.X + boundingRectangle.Width / 2.0);
			point.Y = (int)(boundingRectangle.Y + boundingRectangle.Height / 2.0);
			Point p = point;
			Require(ScreenToClient(handle, ref p) && GetClientRect(handle, out var rect) && p.X >= 0 && p.Y >= 0 && p.X < rect.Right && p.Y < rect.Bottom && p.X <= 32767 && p.Y <= 32767, "QQ 未提供可用的后台控件位置。");
			int at = p.X | (p.Y << 16);
			Guard(delegate
			{
				Message(512u, 0, at);
				Check();
				commit?.Invoke();
				Message(513u, 1, at);
				Message(514u, 0, at);
			});
		}

		public void Type(string text)
		{
			foreach (char key in text)
			{
				Message(256u, 231, 1);
				Message(258u, key, 1);
				Message(257u, 231, -1073741823);
			}
		}
	}

	private delegate bool EnumProc(IntPtr window, IntPtr data);

	internal sealed class ScanResult
	{
		internal readonly List<Row> Rows = new List<Row>();

		internal bool Window;

		internal bool Minimized;

		internal bool Document;

		internal bool List;

		internal bool Denied;

		internal bool Failed;

		internal int Items;

		internal string Status
		{
			get
			{
				if (Rows.Count != 0)
				{
					if (Minimized && !Rows.Any((Row r) => r.InTray))
					{
						return "QQ 已最小化，请恢复后点 × 收到托盘";
					}
					return (Rows.Any((Row r) => r.InTray) ? "托盘监听" : "窗口监听") + $" · {Rows.Count} 个会话";
				}
				if (!Window)
				{
					return "Q01 未找到 QQ 主窗口，请打开电脑版 QQ";
				}
				if (Minimized)
				{
					return "QQ 已最小化，请恢复后点 × 收到托盘";
				}
				if (Items > 0)
				{
					return $"Q05 找到 {Items} 项，未读到名称和时间，请拉宽消息列表";
				}
				if (List)
				{
					return "Q04 找到列表，未识别到会话项";
				}
				if (Denied)
				{
					return "Q06 访问被拒绝，请让两个程序都以普通权限运行";
				}
				if (Document)
				{
					return "Q03 已读取 QQ 界面，未识别到消息列表";
				}
				if (Failed)
				{
					return "Q07 QQ 控件读取失败，正在重试";
				}
				return "Q02 找到 QQ 窗口，未读到消息页控件";
			}
		}
	}

	[CompilerGenerated]
	private sealed class _003CDescendants_003Ed__45<T> : IEnumerable<T>, IEnumerable, IEnumerator<T>, IDisposable, IEnumerator
	{
		private int _003C_003E1__state;

		private T _003C_003E2__current;

		private int _003C_003El__initialThreadId;

		private Func<T, IEnumerable<T>> children;

		public Func<T, IEnumerable<T>> _003C_003E3__children;

		private T parent;

		public T _003C_003E3__parent;

		private Func<T, bool> skip;

		public Func<T, bool> _003C_003E3__skip;

		private IEnumerator<T> _003C_003E7__wrap1;

		private T _003Cchild_003E5__3;

		private IEnumerator<T> _003C_003E7__wrap3;

		T IEnumerator<T>.Current
		{
			[DebuggerHidden]
			get
			{
				return _003C_003E2__current;
			}
		}

		object IEnumerator.Current
		{
			[DebuggerHidden]
			get
			{
				return _003C_003E2__current;
			}
		}

		[DebuggerHidden]
		public _003CDescendants_003Ed__45(int _003C_003E1__state)
		{
			this._003C_003E1__state = _003C_003E1__state;
			_003C_003El__initialThreadId = Environment.CurrentManagedThreadId;
		}

		[DebuggerHidden]
		void IDisposable.Dispose()
		{
			int num = _003C_003E1__state;
			if ((uint)(num - -4) <= 1u || (uint)(num - 1) <= 1u)
			{
				try
				{
					if (num == -4 || num == 2)
					{
						try
						{
						}
						finally
						{
							_003C_003Em__Finally2();
						}
					}
				}
				finally
				{
					_003C_003Em__Finally1();
				}
			}
			_003C_003E7__wrap1 = null;
			_003Cchild_003E5__3 = default(T);
			_003C_003E7__wrap3 = null;
			_003C_003E1__state = -2;
		}

		private bool MoveNext()
		{
			try
			{
				switch (_003C_003E1__state)
				{
				default:
					return false;
				case 0:
					_003C_003E1__state = -1;
					_003C_003E7__wrap1 = children(parent).GetEnumerator();
					_003C_003E1__state = -3;
					break;
				case 1:
					_003C_003E1__state = -3;
					_003C_003E7__wrap3 = Descendants(_003Cchild_003E5__3, children, skip).GetEnumerator();
					_003C_003E1__state = -4;
					goto IL_00f3;
				case 2:
					{
						_003C_003E1__state = -4;
						goto IL_00f3;
					}
					IL_00f3:
					if (_003C_003E7__wrap3.MoveNext())
					{
						T current = _003C_003E7__wrap3.Current;
						_003C_003E2__current = current;
						_003C_003E1__state = 2;
						return true;
					}
					_003C_003Em__Finally2();
					_003C_003E7__wrap3 = null;
					_003Cchild_003E5__3 = default(T);
					break;
				}
				while (_003C_003E7__wrap1.MoveNext())
				{
					_003Cchild_003E5__3 = _003C_003E7__wrap1.Current;
					if (skip == null || !skip(_003Cchild_003E5__3))
					{
						_003C_003E2__current = _003Cchild_003E5__3;
						_003C_003E1__state = 1;
						return true;
					}
				}
				_003C_003Em__Finally1();
				_003C_003E7__wrap1 = null;
				return false;
			}
			catch
			{
				//try-fault
				((IDisposable)this).Dispose();
				throw;
			}
		}

		bool IEnumerator.MoveNext()
		{
			//ILSpy generated this explicit interface implementation from .override directive in MoveNext
			return this.MoveNext();
		}

		private void _003C_003Em__Finally1()
		{
			_003C_003E1__state = -1;
			if (_003C_003E7__wrap1 != null)
			{
				_003C_003E7__wrap1.Dispose();
			}
		}

		private void _003C_003Em__Finally2()
		{
			_003C_003E1__state = -3;
			if (_003C_003E7__wrap3 != null)
			{
				_003C_003E7__wrap3.Dispose();
			}
		}

		[DebuggerHidden]
		void IEnumerator.Reset()
		{
			throw new NotSupportedException();
		}

		[DebuggerHidden]
		IEnumerator<T> IEnumerable<T>.GetEnumerator()
		{
			_003CDescendants_003Ed__45<T> _003CDescendants_003Ed__;
			if (_003C_003E1__state == -2 && _003C_003El__initialThreadId == Environment.CurrentManagedThreadId)
			{
				_003C_003E1__state = 0;
				_003CDescendants_003Ed__ = this;
			}
			else
			{
				_003CDescendants_003Ed__ = new _003CDescendants_003Ed__45<T>(0);
			}
			_003CDescendants_003Ed__.parent = _003C_003E3__parent;
			_003CDescendants_003Ed__.children = _003C_003E3__children;
			_003CDescendants_003Ed__.skip = _003C_003E3__skip;
			return _003CDescendants_003Ed__;
		}

		[DebuggerHidden]
		IEnumerator IEnumerable.GetEnumerator()
		{
			return ((IEnumerable<T>)this).GetEnumerator();
		}
	}

	[CompilerGenerated]
	private sealed class _003CItemRoots_003Ed__48<T> : IEnumerable<T>, IEnumerable, IEnumerator<T>, IDisposable, IEnumerator
	{
		private int _003C_003E1__state;

		private T _003C_003E2__current;

		private int _003C_003El__initialThreadId;

		private IEnumerable<T> nodes;

		public IEnumerable<T> _003C_003E3__nodes;

		private Func<T, bool> match;

		public Func<T, bool> _003C_003E3__match;

		private Func<T, IEnumerable<T>> children;

		public Func<T, IEnumerable<T>> _003C_003E3__children;

		private IEnumerator<T> _003C_003E7__wrap1;

		private IEnumerator<T> _003C_003E7__wrap2;

		T IEnumerator<T>.Current
		{
			[DebuggerHidden]
			get
			{
				return _003C_003E2__current;
			}
		}

		object IEnumerator.Current
		{
			[DebuggerHidden]
			get
			{
				return _003C_003E2__current;
			}
		}

		[DebuggerHidden]
		public _003CItemRoots_003Ed__48(int _003C_003E1__state)
		{
			this._003C_003E1__state = _003C_003E1__state;
			_003C_003El__initialThreadId = Environment.CurrentManagedThreadId;
		}

		[DebuggerHidden]
		void IDisposable.Dispose()
		{
			int num = _003C_003E1__state;
			if ((uint)(num - -4) <= 1u || (uint)(num - 1) <= 1u)
			{
				try
				{
					if (num == -4 || num == 2)
					{
						try
						{
						}
						finally
						{
							_003C_003Em__Finally2();
						}
					}
				}
				finally
				{
					_003C_003Em__Finally1();
				}
			}
			_003C_003E7__wrap1 = null;
			_003C_003E7__wrap2 = null;
			_003C_003E1__state = -2;
		}

		private bool MoveNext()
		{
			try
			{
				switch (_003C_003E1__state)
				{
				default:
					return false;
				case 0:
					_003C_003E1__state = -1;
					_003C_003E7__wrap1 = nodes.GetEnumerator();
					_003C_003E1__state = -3;
					goto IL_00f0;
				case 1:
					_003C_003E1__state = -3;
					goto IL_00f0;
				case 2:
					{
						_003C_003E1__state = -4;
						goto IL_00d6;
					}
					IL_00f0:
					if (_003C_003E7__wrap1.MoveNext())
					{
						T current = _003C_003E7__wrap1.Current;
						if (match(current))
						{
							_003C_003E2__current = current;
							_003C_003E1__state = 1;
							return true;
						}
						_003C_003E7__wrap2 = ItemRoots(children(current), children, match).GetEnumerator();
						_003C_003E1__state = -4;
						goto IL_00d6;
					}
					_003C_003Em__Finally1();
					_003C_003E7__wrap1 = null;
					return false;
					IL_00d6:
					if (_003C_003E7__wrap2.MoveNext())
					{
						T current2 = _003C_003E7__wrap2.Current;
						_003C_003E2__current = current2;
						_003C_003E1__state = 2;
						return true;
					}
					_003C_003Em__Finally2();
					_003C_003E7__wrap2 = null;
					goto IL_00f0;
				}
			}
			catch
			{
				//try-fault
				((IDisposable)this).Dispose();
				throw;
			}
		}

		bool IEnumerator.MoveNext()
		{
			//ILSpy generated this explicit interface implementation from .override directive in MoveNext
			return this.MoveNext();
		}

		private void _003C_003Em__Finally1()
		{
			_003C_003E1__state = -1;
			if (_003C_003E7__wrap1 != null)
			{
				_003C_003E7__wrap1.Dispose();
			}
		}

		private void _003C_003Em__Finally2()
		{
			_003C_003E1__state = -3;
			if (_003C_003E7__wrap2 != null)
			{
				_003C_003E7__wrap2.Dispose();
			}
		}

		[DebuggerHidden]
		void IEnumerator.Reset()
		{
			throw new NotSupportedException();
		}

		[DebuggerHidden]
		IEnumerator<T> IEnumerable<T>.GetEnumerator()
		{
			_003CItemRoots_003Ed__48<T> _003CItemRoots_003Ed__;
			if (_003C_003E1__state == -2 && _003C_003El__initialThreadId == Environment.CurrentManagedThreadId)
			{
				_003C_003E1__state = 0;
				_003CItemRoots_003Ed__ = this;
			}
			else
			{
				_003CItemRoots_003Ed__ = new _003CItemRoots_003Ed__48<T>(0);
			}
			_003CItemRoots_003Ed__.nodes = _003C_003E3__nodes;
			_003CItemRoots_003Ed__.children = _003C_003E3__children;
			_003CItemRoots_003Ed__.match = _003C_003E3__match;
			return _003CItemRoots_003Ed__;
		}

		[DebuggerHidden]
		IEnumerator IEnumerable.GetEnumerator()
		{
			return ((IEnumerable<T>)this).GetEnumerator();
		}
	}

	private const uint Activate = 6u;

	private const uint SetFocusMessage = 7u;

	private const uint KillFocusMessage = 8u;

	private const uint NonClientActivate = 134u;

	private const uint KeyDown = 256u;

	private const uint KeyUp = 257u;

	private const uint Character = 258u;

	private const uint Move = 512u;

	private const uint LeftDown = 513u;

	private const uint LeftUp = 514u;

	private const int Packet = 231;

	private static readonly Regex UnreadLabel = new Regex("^\\d+\\+?\\s*条未读(消息)?$");

	[DllImport("user32.dll")]
	private static extern IntPtr GetForegroundWindow();

	[DllImport("user32.dll")]
	private static extern bool LockSetForegroundWindow(uint mode);

	[DllImport("user32.dll")]
	private static extern bool IsWindowVisible(IntPtr h);

	[DllImport("user32.dll", EntryPoint = "IsIconic")]
	internal static extern bool IsMinimized(IntPtr h);

	[DllImport("user32.dll")]
	private static extern bool ScreenToClient(IntPtr h, ref Point p);

	[DllImport("user32.dll")]
	private static extern bool GetClientRect(IntPtr h, out Rect rect);

	[DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")]
	private static extern IntPtr Dispatch(IntPtr h, uint message, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);

	private static AutomationElement[] Bubbles(IntPtr window)
	{
		CacheRequest cacheRequest = new CacheRequest();
		cacheRequest.Add(AutomationElement.ClassNameProperty);
		cacheRequest.Add(AutomationElement.RuntimeIdProperty);
		using (cacheRequest.Activate())
		{
			return (from AutomationElement x in AutomationElement.FromHandle(window).FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Group))
				where Has(x, "msg-content-container")
				select x).ToArray();
		}
	}

	private static string BubbleId(AutomationElement bubble)
	{
		return string.Join(".", (int[])bubble.GetCachedPropertyValue(AutomationElement.RuntimeIdProperty));
	}

	internal static string ReplyId(string tail, string[] ids, bool sameRow, bool previewChangedToDraft, Func<int, bool> mine, Func<int, string> body, string text)
	{
		if (ids.Length == 0)
		{
			return null;
		}
		int num = ((tail == null) ? (-1) : Array.LastIndexOf(ids, tail));
		int num2 = ids.Length - 1;
		if (num < 0)
		{
			if (!(sameRow && previewChangedToDraft) || !mine(num2) || !(body(num2) == text))
			{
				return null;
			}
			return ids[num2];
		}
		for (int num3 = num2; num3 > num; num3--)
		{
			if (mine(num3))
			{
				string text2 = body(num3);
				if (text2 == text || (string.IsNullOrEmpty(text2) && num3 == num2 && previewChangedToDraft))
				{
					return ids[num3];
				}
			}
		}
		return null;
	}

	internal static bool ValidText(string text)
	{
		if (!string.IsNullOrWhiteSpace(text) && text.Length <= 500)
		{
			return !text.Any((char c) => char.IsControl(c) || c == '\u2028' || c == '\u2029');
		}
		return false;
	}

	private static string SubmissionId(Row row, string text, string tail, string oldPreview)
	{
		Row row2 = Read(row.Window).SingleOrDefault((Row x) => x.Name == row.Name);
		if (row2 == null || !row2.Selected)
		{
			return null;
		}
		AutomationElement[] bubbles = Bubbles(row.Window);
		string text2 = ReplyId(tail, bubbles.Select(BubbleId).ToArray(), row2.Id == row.Id, oldPreview != text && row2.Preview == text, (int i) => Has(bubbles[i], "container--self"), (int i) => EditorText(bubbles[i]), text);
		if (text2 == null)
		{
			return null;
		}
		AutomationElement automationElement = Controls(row2, requireSend: false)[0];
		if (!Has(automationElement, "is-empty") || !string.IsNullOrWhiteSpace(EditorText(automationElement)))
		{
			return null;
		}
		return text2;
	}

	internal static Delivery VerifySubmission(Func<bool> sameSource, Func<bool> matches, Action wait)
	{
		for (int i = 0; i < 15; i++)
		{
			wait();
			if (!sameSource())
			{
				break;
			}
			try
			{
				if (matches() && sameSource())
				{
					return Delivery.Accepted;
				}
			}
			catch (ElementNotAvailableException)
			{
			}
			catch (COMException)
			{
			}
			catch (InvalidOperationException)
			{
			}
		}
		return Delivery.Unconfirmed;
	}

	public static Delivery Reply(Row row, string text, IntPtr sidebar)
	{
		bool attempted = false;
		try
		{
			Require(ValidText(text), "仅支持 1 至 500 字单行文字。");
			Client client = new Client(row.Window, sidebar);
			try
			{
				client.Check();
				client.Begin();
				Row row2 = Target(row);
				if (!row2.Selected)
				{
					client.ActivateControl(row2.Element, "recent-contact-item");
					bool ok = false;
					for (int i = 0; i < 10; i++)
					{
						Thread.Sleep(120);
						client.Check();
						if (Target(row).Selected)
						{
							ok = true;
							break;
						}
					}
					Require(ok, "QQ 没有响应会话切换，草稿已保留。");
					Thread.Sleep(100);
				}
				AutomationElement[] array = Controls(row);
				AutomationElement automationElement = array[0];
				Require(Has(automationElement, "is-empty") && string.IsNullOrWhiteSpace(EditorText(automationElement)), "QQ 里已有草稿，已保留。");
				if (!automationElement.Current.HasKeyboardFocus)
				{
					client.Click(automationElement);
					for (int j = 0; j < 10; j++)
					{
						Thread.Sleep(80);
						client.Check();
						if (automationElement.Current.HasKeyboardFocus)
						{
							break;
						}
					}
				}
				AutomationElement[] array2 = Controls(row);
				Require(object.Equals(automationElement, array2[0]) && object.Equals(array[1], array2[1]), "QQ 输入框或发送按钮已变化，未输入。");
				Require(Has(array2[0], "is-empty") && string.IsNullOrWhiteSpace(EditorText(automationElement)), "QQ 输入框已有内容，未覆盖草稿。");
				Require(automationElement.Current.HasKeyboardFocus, "QQ 输入框未获得焦点，未输入。");
				client.Check();
				client.Type(text);
				for (int k = 0; k < 10; k++)
				{
					Thread.Sleep(85);
					if (EditorText(automationElement) == text && array[1].Current.IsEnabled)
					{
						break;
					}
				}
				AutomationElement automationElement2 = Bubbles(row.Window).LastOrDefault();
				string tail = ((automationElement2 == null) ? null : BubbleId(automationElement2));
				string oldPreview = Target(row).Preview;
				array2 = Controls(row);
				Require(object.Equals(automationElement, array2[0]) && object.Equals(array2[1], array[1]) && automationElement.Current.HasKeyboardFocus && !Has(array2[0], "is-empty") && EditorText(automationElement) == text && array2[1].Current.IsEnabled, "未能核对文字，已停止。请检查 QQ 里的草稿。");
				try
				{
					client.ActivateControl(array2[1], "send-msg", delegate
					{
						attempted = true;
					});
				}
				catch (Exception) when (attempted)
				{
				}
				client.EndInput();
				int poll = 0;
				string matchedId = null;
				Delivery delivery = VerifySubmission(() => client.SameSource, () => (matchedId = SubmissionId(row, text, tail, oldPreview)) != null, delegate
				{
					Thread.Sleep((poll++ < 5) ? 120 : 420);
				});
				return (delivery == Delivery.Accepted) ? Delivery.Confirmed(matchedId) : delivery;
			}
			finally
			{
				if (client != null)
				{
					((IDisposable)client).Dispose();
				}
			}
		}
		catch (Exception ex2)
		{
			if (attempted)
			{
				return Delivery.Unconfirmed;
			}
			return Delivery.Failed((ex2.GetType() == typeof(InvalidOperationException) && ex2.Message.Length < 35) ? ex2.Message : "后台回复未完成，请检查会话和草稿。");
		}
	}

	[DllImport("user32.dll")]
	private static extern bool EnumWindows(EnumProc proc, IntPtr data);

	[DllImport("user32.dll")]
	private static extern uint GetWindowThreadProcessId(IntPtr window, out int pid);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern int GetWindowText(IntPtr window, StringBuilder text, int size);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern int GetWindowTextLength(IntPtr window);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern int GetClassName(IntPtr window, StringBuilder text, int size);

	[DllImport("kernel32.dll")]
	private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int pid);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
	private static extern bool QueryFullProcessImageName(SafeProcessHandle process, uint flags, StringBuilder path, ref int size);

	private static bool IsQQ(int pid)
	{
		using SafeProcessHandle safeProcessHandle = OpenProcess(4096u, inherit: false, pid);
		if (safeProcessHandle.IsInvalid)
		{
			return false;
		}
		StringBuilder stringBuilder = new StringBuilder(1024);
		int size = stringBuilder.Capacity;
		return QueryFullProcessImageName(safeProcessHandle, 0u, stringBuilder, ref size) && string.Equals(Path.GetFileName(stringBuilder.ToString()), "QQ.exe", StringComparison.OrdinalIgnoreCase);
	}

	public static List<IntPtr> Windows(bool alternate = false)
	{
		List<IntPtr> found = new List<IntPtr>();
		StringBuilder title = new StringBuilder(4);
		StringBuilder type = new StringBuilder(64);
		Dictionary<int, bool> checkedIds = new Dictionary<int, bool>();
		EnumWindows(delegate(IntPtr h, IntPtr d)
		{
			bool flag = GetWindowTextLength(h) == 2 && GetWindowText(h, title, 4) == 2 && title[0] == 'Q' && title[1] == 'Q';
			if (alternate ? flag : (!flag))
			{
				return true;
			}
			if (alternate && (GetClassName(h, type, type.Capacity) == 0 || !type.ToString().StartsWith("Chrome_WidgetWin_", StringComparison.Ordinal)))
			{
				return true;
			}
			GetWindowThreadProcessId(h, out var pid);
			if (!checkedIds.TryGetValue(pid, out var value))
			{
				value = (checkedIds[pid] = IsQQ(pid));
			}
			if (value)
			{
				found.Add(h);
			}
			return true;
		}, IntPtr.Zero);
		return found;
	}

	private static bool Has(AutomationElement el, string name)
	{
		return HasClass(el.Cached.ClassName, name);
	}

	internal static bool HasClass(string classes, string name)
	{
		if (string.IsNullOrEmpty(classes))
		{
			return false;
		}
		int num = 0;
		while (num < classes.Length)
		{
			int num2 = classes.IndexOf(name, num, StringComparison.Ordinal);
			if (num2 < 0)
			{
				return false;
			}
			int num3 = num2 + name.Length;
			if ((num2 == 0 || char.IsWhiteSpace(classes[num2 - 1])) && (num3 == classes.Length || char.IsWhiteSpace(classes[num3])))
			{
				return true;
			}
			num = num3;
		}
		return false;
	}

	private static CacheRequest Request(TreeScope scope)
	{
		CacheRequest cacheRequest = new CacheRequest();
		cacheRequest.TreeScope = scope;
		cacheRequest.Add(AutomationElement.ClassNameProperty);
		cacheRequest.Add(AutomationElement.ControlTypeProperty);
		cacheRequest.Add(AutomationElement.NameProperty);
		return cacheRequest;
	}

	internal static bool IsUnreadLabel(string name)
	{
		return UnreadLabel.IsMatch(name ?? "");
	}

	private static bool IsBadge(AutomationElement item)
	{
		if (item.Cached.ControlType == ControlType.Group)
		{
			return IsUnreadLabel(item.Cached.Name);
		}
		return false;
	}

	private static IEnumerable<AutomationElement> CachedChildren(AutomationElement node)
	{
		return node.CachedChildren?.Cast<AutomationElement>() ?? Enumerable.Empty<AutomationElement>();
	}

	[IteratorStateMachine(typeof(_003CDescendants_003Ed__45<>))]
	internal static IEnumerable<T> Descendants<T>(T parent, Func<T, IEnumerable<T>> children, Func<T, bool> skip = null)
	{
		//yield-return decompiler failed: Unexpected instruction in Iterator.Dispose()
		return new _003CDescendants_003Ed__45<T>(-2)
		{
			_003C_003E3__parent = parent,
			_003C_003E3__children = children,
			_003C_003E3__skip = skip
		};
	}

	internal static ScanResult Scan(Dictionary<string, (string Id, int Preview)> tails)
	{
		ScanResult result = new ScanResult();
		Probe(alternate: false);
		if (result.Rows.Count == 0)
		{
			Probe(alternate: true);
		}
		return result;
		void Probe(bool alternate)
		{
			foreach (IntPtr item in Windows(alternate))
			{
				result.Window = true;
				if (!alternate)
				{
					result.Minimized |= IsMinimized(item);
				}
				try
				{
					result.Rows.AddRange(Read(item, snapshot: true, tails, result));
				}
				catch (UnauthorizedAccessException)
				{
					result.Denied = true;
				}
				catch (COMException ex2) when (ex2.HResult == -2147024891)
				{
					result.Denied = true;
				}
				catch (Exception ex3) when (ex3 is ElementNotAvailableException || ex3 is COMException || ex3 is InvalidOperationException || ex3 is ArgumentException || ex3 is TimeoutException)
				{
					result.Failed = true;
				}
			}
		}
	}

	[IteratorStateMachine(typeof(_003CItemRoots_003Ed__48<>))]
	internal static IEnumerable<T> ItemRoots<T>(IEnumerable<T> nodes, Func<T, IEnumerable<T>> children, Func<T, bool> match)
	{
		//yield-return decompiler failed: Unexpected instruction in Iterator.Dispose()
		return new _003CItemRoots_003Ed__48<T>(-2)
		{
			_003C_003E3__nodes = nodes,
			_003C_003E3__children = children,
			_003C_003E3__match = match
		};
	}

	internal static bool HasListTime(string value)
	{
		if (!(value == "刚刚"))
		{
			return Regex.IsMatch(value ?? "", "^(?:[01]?\\d|2[0-3]):[0-5]\\d$|^(?:昨天|前天|星期[一二三四五六日天]|周[一二三四五六日天])$|^(?:\\d{4}[-/.年])?\\d{1,2}[-/.月]\\d{1,2}日?$");
		}
		return true;
	}

	public static List<Row> Read(IntPtr h, bool snapshot = false, Dictionary<string, (string Id, int Preview)> tails = null, ScanResult scan = null)
	{
		AutomationElement automationElement = AutomationElement.FromHandle(h);
		AutomationElement[] unwrapped = null;
		CacheRequest cacheRequest = new CacheRequest();
		cacheRequest.Add(AutomationElement.ClassNameProperty);
		cacheRequest.Add(AutomationElement.ControlTypeProperty);
		AutomationElement pane;
		using (cacheRequest.Activate())
		{
			pane = automationElement.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Pane)).Cast<AutomationElement>().FirstOrDefault((AutomationElement x) => Has(x, "recent-contact-list"));
			if (pane == null)
			{
				AutomationElement[] source = automationElement.FindAll(TreeScope.Descendants, System.Windows.Automation.Condition.TrueCondition).Cast<AutomationElement>().ToArray();
				if (scan != null)
				{
					scan.Document |= source.Any((AutomationElement x) => x.Cached.ControlType == ControlType.Document);
				}
				pane = source.FirstOrDefault((AutomationElement x) => Has(x, "recent-contact-list"));
				if (pane == null)
				{
					unwrapped = source.Where((AutomationElement x) => Has(x, "recent-contact-item")).ToArray();
				}
			}
		}
		List<Row> rows = new List<Row>();
		if (pane == null && unwrapped.Length == 0)
		{
			return rows;
		}
		if (scan != null)
		{
			scan.List = true;
		}
		bool hidden = !IsWindowVisible(h) && !IsMinimized(h);
		CacheRequest listCache = Request(TreeScope.Subtree);
		if (snapshot)
		{
			listCache.AutomationElementMode = AutomationElementMode.None;
			listCache.Add(AutomationElement.RuntimeIdProperty);
		}
		int num = ReadItems();
		if (rows.Count == 0)
		{
			listCache.TreeFilter = Automation.RawViewCondition;
			num = Math.Max(num, ReadItems());
		}
		if (scan != null)
		{
			scan.Items += num;
		}
		Row row = rows.FirstOrDefault((Row r) => r.Selected && r.FreshTime);
		if (row != null && snapshot)
		{
			try
			{
				ReadTail(automationElement, row, tails);
			}
			catch (ElementNotAvailableException)
			{
			}
			catch (COMException)
			{
			}
		}
		return rows;
		IEnumerable<AutomationElement> FindItems()
		{
			if (pane != null)
			{
				using (listCache.Activate())
				{
					return ItemRoots(pane.FindAll(TreeScope.Children, System.Windows.Automation.Condition.TrueCondition).Cast<AutomationElement>(), CachedChildren, (AutomationElement x) => Has(x, "recent-contact-item"));
				}
			}
			return from x in unwrapped
				select x.GetUpdatedCache(listCache) into x
				where Has(x, "recent-contact-item")
				select x;
		}
		void ReadItem(AutomationElement item)
		{
			List<AutomationElement> source2 = Descendants(item, CachedChildren).ToList();
			AutomationElement automationElement2 = source2.FirstOrDefault((AutomationElement x) => Has(x, "item__content") || Has(x, "recent-contact-item__content"));
			List<string> list = (from x in Descendants(automationElement2 ?? item, CachedChildren, IsBadge)
				where x.Cached.ControlType == ControlType.Text
				select x.Cached.Name.Trim() into s
				where s.Length != 0
				select s).ToList();
			if (list.Count >= 2 && (!(automationElement2 == null) || HasListTime(list[1])))
			{
				string badge = source2.FirstOrDefault(IsBadge)?.Cached.Name ?? "";
				string preview = string.Concat(list.Skip(2));
				int[] values = (snapshot ? ((int[])item.GetCachedPropertyValue(AutomationElement.RuntimeIdProperty)) : item.GetRuntimeId());
				rows.Add(new Row
				{
					Window = h,
					InTray = hidden,
					Name = list[0],
					Time = list[1],
					Preview = preview,
					Badge = badge,
					Id = string.Join(".", values),
					Element = (snapshot ? null : item),
					Selected = Has(item, "recent-contact-item--selected"),
					Muted = source2.Any((AutomationElement x) => Has(x, "no-disturb-icon"))
				});
			}
		}
		int ReadItems()
		{
			int num2 = 0;
			foreach (AutomationElement item in FindItems())
			{
				num2++;
				ReadItem(item);
			}
			return num2;
		}
	}

	private static AutomationElement[] ChatNodes(AutomationElement root)
	{
		return root.FindAll(TreeScope.Descendants, new OrCondition(new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button), new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Group))).Cast<AutomationElement>().ToArray();
	}

	private static AutomationElement ChatHeader(AutomationElement[] nodes)
	{
		AutomationElement[] array = nodes.Where((AutomationElement x) => Has(x, "chat-header__contact-name")).Take(2).ToArray();
		if (array.Length != 1)
		{
			return null;
		}
		return array[0];
	}

	private static void ReadTail(AutomationElement root, Row selected, Dictionary<string, (string Id, int Preview)> tails)
	{
		CacheRequest cacheRequest = new CacheRequest();
		cacheRequest.Add(AutomationElement.ClassNameProperty);
		using (cacheRequest.Activate())
		{
			AutomationElement[] array = ChatNodes(root);
			AutomationElement automationElement = ChatHeader(array);
			if (automationElement == null || automationElement.Current.Name != selected.Name)
			{
				return;
			}
			AutomationElement automationElement2 = null;
			AutomationElement automationElement3 = null;
			AutomationElement automationElement4 = null;
			for (int num = array.Length - 1; num >= 0; num--)
			{
				AutomationElement automationElement5 = array[num];
				if (Has(automationElement5, "msg-content-container"))
				{
					if (automationElement2 == null)
					{
						automationElement2 = automationElement5;
					}
					else
					{
						if (!(automationElement3 == null))
						{
							automationElement4 = automationElement5;
							break;
						}
						automationElement3 = automationElement5;
						if (!Has(automationElement5, "container--self"))
						{
							break;
						}
					}
				}
			}
			if (automationElement2 == null)
			{
				return;
			}
			bool flag = Has(automationElement2, "container--others");
			if (flag == Has(automationElement2, "container--self"))
			{
				return;
			}
			string text = string.Join(".", automationElement2.GetRuntimeId());
			string previousId = ((automationElement3 == null) ? null : string.Join(".", automationElement3.GetRuntimeId()));
			string text2 = null;
			if (flag && tails != null && (!tails.TryGetValue(selected.Key, out (string, int) value) || text != value.Item1 || selected.Preview.GetHashCode() != value.Item2))
			{
				CacheRequest cacheRequest2 = Request(TreeScope.Subtree);
				cacheRequest2.Add(AutomationElement.RuntimeIdProperty);
				cacheRequest2.AutomationElementMode = AutomationElementMode.None;
				AutomationElement updatedCache = automationElement2.GetUpdatedCache(cacheRequest2);
				if (BubbleId(updatedCache) != text || !Has(updatedCache, "msg-content-container") || !Has(updatedCache, "container--others") || Has(updatedCache, "container--self") || automationElement.Current.Name != selected.Name)
				{
					return;
				}
				List<AutomationElement> source = Descendants(updatedCache, CachedChildren).ToList();
				text2 = string.Concat(from x in source
					where x.Cached.ControlType == ControlType.Text && !Has(x, "ProseMirror-trailingBreak")
					select x.Cached.Name).Trim();
				if (text2.Length == 0 && source.Any((AutomationElement x) => x.Cached.ControlType == ControlType.Image))
				{
					text2 = "[图片]";
				}
			}
			selected.Incoming = flag;
			selected.TailId = text;
			selected.PreviousId = previousId;
			if (automationElement4 != null)
			{
				selected.BeforeReplyId = string.Join(".", automationElement4.GetRuntimeId());
			}
			selected.TailText = text2;
		}
	}

	private static void Require(bool ok, string msg)
	{
		if (!ok)
		{
			throw new InvalidOperationException(msg);
		}
	}

	private static Row Target(Row row)
	{
		List<Row> list = (from x in Read(row.Window)
			where x.Name == row.Name
			select x).ToList();
		Require(list.Count == 1 && list[0].Id == row.Id, "会话已变化或重名，请在 QQ 中核对。");
		return list[0];
	}

	private static AutomationElement[] Controls(Row row, bool requireSend = true)
	{
		Require(Target(row).Selected, "QQ 当前会话不匹配。");
		AutomationElement root = AutomationElement.FromHandle(row.Window);
		using (Request(TreeScope.Element).Activate())
		{
			AutomationElement[] array = ChatNodes(root);
			AutomationElement automationElement = ChatHeader(array);
			AutomationElement automationElement2 = array.SingleOrDefault((AutomationElement x) => Has(x, "ExEditor-qq-msg-editor"));
			AutomationElement automationElement3 = (requireSend ? array.SingleOrDefault((AutomationElement x) => Has(x, "send-msg")) : null);
			Require(automationElement?.Cached.Name == row.Name && automationElement2 != null && (!requireSend || automationElement3 != null), "无法核对 QQ 标题或输入框。");
			return new AutomationElement[2] { automationElement2, automationElement3 };
		}
	}

	private static string EditorText(AutomationElement editor)
	{
		using (Request(TreeScope.Element).Activate())
		{
			return string.Concat(from AutomationElement x in editor.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text))
				where !Has(x, "ProseMirror-trailingBreak")
				select x.Cached.Name);
		}
	}
}
