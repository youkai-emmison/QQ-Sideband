using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;

// ============================================================================
// 文件：App.cs —— 主程序 / 侧边栏面板逻辑 / 设置窗口
// 【运维改代码找这里】
//   Main()                 程序入口；含 SoftwareOnly 软件渲染开关（不要在大面积加 Effect，否则拖动卡顿）
//   Init() / Start()       读取配置、托盘图标、QQ UIA 扫描、OneBot 桥接、桌宠同步
//   InitMotion / MotionFrame / StartClose / CloseFrame  开场“黑客入侵”与关闭故障动画
//   UpdateHud / Select / Receive / Send                 侧边栏消息流、会话切换与发送
//   Options()              荒坂控制终端设置窗口（内嵌 XAML 样式 ResourceDictionary）
//                          · 新增设置项：仿照 AddAiSettings()/AddBridgeSettings() 写一个分栏方法
//                          · 保存逻辑：在 Options() 里 “保存设置” 按钮回调 (button3.Click) 调用 save 委托
//   FloatingRow / SignalMotion  侧边栏消息卡片与信号条动画
// 【美术改界面找这里】
//   Panel.xaml（侧边栏主面板布局与视觉资源）；本文件 Options() 里的 optRes XAML（设置窗口主题）
//   调色板见 Palette / Color()，字体见 DisplayBold / DisplayBook
// 【注意】程序在 App.Main 中强制 RenderMode.SoftwareOnly；请用多层半透明描边/实体背板模拟辉光，
//         不要给大区域或每条消息加 BlurEffect / DropShadowEffect（会导致拖动窗口卡顿）
// ============================================================================
namespace Sideband;

internal sealed class App
{
	private static class Palette
	{
		internal static readonly Dictionary<string, System.Windows.Media.Brush> Brushes = new Dictionary<string, System.Windows.Media.Brush>();
	}

	private static System.Windows.Media.FontFamily displayBold;

	private static System.Windows.Media.FontFamily displayBook;

	private static System.Windows.Media.FontFamily DisplayBold => displayBold ??= LoadDisplayFont("Blender Pro Bold", "Bahnschrift");

	private static System.Windows.Media.FontFamily DisplayBook => displayBook ??= LoadDisplayFont("Blender Pro Book", "Bahnschrift");

	private static System.Windows.Media.FontFamily LoadDisplayFont(string family, string fallback)
	{
		try
		{
			return new System.Windows.Media.FontFamily(new Uri("pack://application:,,,/Sideband;component/Assets/Fonts/"), "./#" + family);
		}
		catch (Exception)
		{
			return new System.Windows.Media.FontFamily(fallback);
		}
	}

	private static class Signals
	{
		internal static readonly Geometry Plate = MakePlate();

		internal static readonly DrawingImage Message = Build(mine: false);

		internal static readonly DrawingImage Reply = Build(mine: true);

		private static Geometry MakePlate()
		{
			Geometry geometry = Geometry.Parse("M0 0H64V57L57 64H0Z");
			geometry.Freeze();
			return geometry;
		}

		private static DrawingImage Build(bool mine)
		{
			DrawingGroup drawingGroup = new DrawingGroup();
			System.Windows.Media.Brush brush = Color(mine ? "#FF3B4E" : "#C9B8B3");
			using (DrawingContext drawingContext = drawingGroup.Open())
			{
				LinearGradientBrush linearGradientBrush = new LinearGradientBrush
				{
					StartPoint = default(System.Windows.Point),
					EndPoint = new System.Windows.Point(0.95, 1.0),
					Opacity = 0.8
				};
				linearGradientBrush.GradientStops.Add(new GradientStop(((SolidColorBrush)Color(mine ? "#8A0012" : "#241417")).Color, 0.0));
				linearGradientBrush.GradientStops.Add(new GradientStop(((SolidColorBrush)Color(mine ? "#2A0004" : "#0A0506")).Color, 0.6));
				linearGradientBrush.GradientStops.Add(new GradientStop(((SolidColorBrush)Color(mine ? "#C40018" : "#3A2226")).Color, 1.0));
				drawingContext.PushClip(Plate);
				drawingContext.DrawGeometry(linearGradientBrush, null, Plate);
				System.Windows.Media.Pen pen = new System.Windows.Media.Pen(Color("#33040008"), 1.0);
				for (double num = 2.5; num < 64.0; num += 3.0)
				{
					drawingContext.DrawLine(pen, new System.Windows.Point(0.0, num), new System.Windows.Point(64.0, num));
				}
				drawingContext.DrawGeometry(null, new System.Windows.Media.Pen(brush, 1.4), Plate);
				drawingContext.DrawGeometry(null, new System.Windows.Media.Pen(brush, 2.6), Geometry.Parse("M0 7V0H7 M57 0H64V7 M64 57L57 64H50 M0 57V64H7"));
				System.Windows.Point center = new System.Windows.Point(32.0, 26.0);
				drawingContext.DrawEllipse(null, new System.Windows.Media.Pen(Color(mine ? "#B3FF3B4E" : "#8C7370"), 1.3), center, 18.0, 18.0);
				drawingContext.DrawLine(new System.Windows.Media.Pen(Color("#8CE4002B"), 1.0), new System.Windows.Point(20.0, 26.0), new System.Windows.Point(24.5, 26.0));
				drawingContext.DrawLine(new System.Windows.Media.Pen(Color("#8CE4002B"), 1.0), new System.Windows.Point(39.5, 26.0), new System.Windows.Point(44.0, 26.0));
				if (mine)
				{
					drawingContext.DrawGeometry(null, new System.Windows.Media.Pen(Color("#FF3B4E"), 2.4), Geometry.Parse("M26 18L34 26 26 34 M34 26H40"));
				}
				else
				{
					drawingContext.DrawEllipse(Color("#FF2A3C"), null, center, 4.0, 4.0);
					drawingContext.DrawGeometry(null, new System.Windows.Media.Pen(Color("#80E4002B"), 1.4), Geometry.Parse("M12 30A20 20 0 0 1 12 22"));
				}
				FormattedText formattedText = new FormattedText(mine ? "TX" : "RX", CultureInfo.InvariantCulture, System.Windows.FlowDirection.LeftToRight, new Typeface(new System.Windows.Media.FontFamily("Consolas"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), 8.5, Color("#C86B74"), 1.0);
				Geometry geometry = formattedText.BuildGeometry(default(System.Windows.Point));
				Rect bounds = geometry.Bounds;
				drawingContext.PushTransform(new TranslateTransform(32.0 - bounds.Width / 2.0 - bounds.Left, 48.5 - bounds.Top));
				drawingContext.DrawGeometry(Color("#C86B74"), null, geometry);
				drawingContext.Pop();
				drawingContext.Pop();
			}
			DrawingImage drawingImage = new DrawingImage(drawingGroup);
			drawingImage.Freeze();
			return drawingImage;
		}
	}

	private sealed class FloatingRow : Grid
	{
		public readonly ChatLine Line;

		public readonly TextBlock Body;

		public readonly TextBlock Sender;

		public readonly TextBlock Stamp;

		public readonly Grid Signal;

		public FloatingRow(ChatLine line, string name, MouseButtonEventHandler drag, SignalMotion motion)
		{
			Line = line;
			bool mine = line.Mine;
			System.Windows.HorizontalAlignment horizontalAlignment = (mine ? System.Windows.HorizontalAlignment.Right : System.Windows.HorizontalAlignment.Left);
			base.Margin = new Thickness(0.0, 0.0, 0.0, 16.0);
			base.RowDefinitions.Add(new RowDefinition
			{
				Height = GridLength.Auto
			});
			base.RowDefinitions.Add(new RowDefinition
			{
				Height = GridLength.Auto
			});
			DockPanel dockPanel = new DockPanel
			{
				Height = 28.0,
				LastChildFill = true,
				Margin = new Thickness((!mine) ? 78 : 0, 0.0, mine ? 78 : 0, 0.0),
				Background = System.Windows.Media.Brushes.Transparent,
				Cursor = System.Windows.Input.Cursors.SizeAll
			};
			dockPanel.MouseLeftButtonDown += drag;
			System.Windows.Media.Brush foreground = Color(mine ? "#FF6B78" : "#E0434F");
			Sender = new TextBlock
			{
				ToolTip = (mine ? null : name),
				Foreground = foreground,
				FontFamily = new System.Windows.Media.FontFamily("Bahnschrift, Microsoft YaHei UI"),
				FontSize = 15.0,
				FontWeight = FontWeights.SemiBold,
				TextTrimming = TextTrimming.CharacterEllipsis,
				VerticalAlignment = VerticalAlignment.Center,
				TextAlignment = (mine ? TextAlignment.Right : TextAlignment.Left)
			};
			Sender.Inlines.Add(new System.Windows.Documents.Run("▍ ")
			{
				Foreground = Color(mine ? "#FF3B4E" : "#E4002B")
			});
			Sender.Inlines.Add(new System.Windows.Documents.Run(mine ? "ME" : name));
			Stamp = new TextBlock
			{
				Text = (line.Auto ? "AUTO // " : "") + "[" + line.Time + "]",
				Foreground = Color(line.Auto ? "#FF2B5A" : "#9A5A61"),
				FontFamily = DisplayBook,
				FontSize = 10.5,
				Margin = new Thickness(8.0, 1.0, 8.0, 0.0),
				VerticalAlignment = VerticalAlignment.Center
			};
			dockPanel.HorizontalAlignment = horizontalAlignment;
			DockPanel.SetDock(Stamp, (!mine) ? Dock.Right : Dock.Left);
			dockPanel.Children.Add(Stamp);
			dockPanel.Children.Add(Sender);
			base.Children.Add(dockPanel);
			base.Children.Add(new Border
			{
				Height = 1.0,
				Margin = new Thickness((!mine) ? 78 : 0, 0.0, mine ? 78 : 0, 0.0),
				VerticalAlignment = VerticalAlignment.Bottom,
				IsHitTestVisible = false,
				Background = new LinearGradientBrush
				{
					StartPoint = new System.Windows.Point(mine ? 1.0 : 0.0, 0.5),
					EndPoint = new System.Windows.Point(mine ? 0.0 : 1.0, 0.5),
					GradientStops = new GradientStopCollection
					{
						new GradientStop(((SolidColorBrush)Color("#66E4002B")).Color, 0.0),
						new GradientStop(((SolidColorBrush)Color("#2EE4002B")).Color, 0.45),
						new GradientStop(((SolidColorBrush)Color("#00E4002B")).Color, 1.0)
					}
				}
			});
			Signal = new Grid
			{
				Width = 64.0,
				Height = 64.0,
				Clip = Signals.Plate,
				HorizontalAlignment = horizontalAlignment,
				VerticalAlignment = VerticalAlignment.Top,
				Cursor = System.Windows.Input.Cursors.SizeAll
			};
			Signal.Children.Add(new System.Windows.Controls.Image
			{
				Source = (mine ? Signals.Reply : Signals.Message)
			});
			motion.Attach(Signal);
			Signal.MouseLeftButtonDown += drag;
			Grid.SetRow(Signal, 1);
			base.Children.Add(Signal);
			Border card = new Border
			{
				Margin = new Thickness((!mine) ? 68.0 : 0.0, 0.0, mine ? 68.0 : 0.0, 0.0),
				IsHitTestVisible = false,
				BorderThickness = mine ? new Thickness(1.0, 1.0, 2.0, 1.0) : new Thickness(2.0, 1.0, 1.0, 1.0),
				BorderBrush = new LinearGradientBrush
				{
					StartPoint = new System.Windows.Point(mine ? 1.0 : 0.0, 0.0),
					EndPoint = new System.Windows.Point(mine ? 0.0 : 1.0, 1.0),
					GradientStops = new GradientStopCollection
					{
						new GradientStop(((SolidColorBrush)Color("#99FF1438")).Color, 0.0),
						new GradientStop(((SolidColorBrush)Color("#33FF1438")).Color, 0.4),
						new GradientStop(((SolidColorBrush)Color("#1A6B0A14")).Color, 1.0)
					}
				},
				Background = new LinearGradientBrush
				{
					StartPoint = new System.Windows.Point(0.0, 0.0),
					EndPoint = new System.Windows.Point(0.0, 1.0),
					GradientStops = new GradientStopCollection
					{
						new GradientStop(((SolidColorBrush)Color(mine ? "#C2150408" : "#CC160308")).Color, 0.0),
						new GradientStop(((SolidColorBrush)Color(mine ? "#99100306" : "#A60C0205")).Color, 0.55),
						new GradientStop(((SolidColorBrush)Color("#B3060103")).Color, 1.0)
					}
				}
			};
			Border cardShadow = new Border
			{
				Margin = new Thickness((!mine) ? 68.0 : 0.0, 0.0, mine ? 68.0 : 0.0, 0.0),
				Background = Color("#99000000"),
				IsHitTestVisible = false,
				RenderTransform = new TranslateTransform(2.0, 3.0)
			};
			Grid.SetRow(cardShadow, 1);
			base.Children.Add(cardShadow);
			Grid.SetRow(card, 1);
			base.Children.Add(card);
			Body = new TextBlock
			{
				Text = line.Text,
				TextWrapping = TextWrapping.Wrap,
				FontFamily = new System.Windows.Media.FontFamily("Bahnschrift, Microsoft YaHei UI"),
				FontSize = 16.0,
				LineHeight = 25.5,
				LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
				TextAlignment = (mine ? TextAlignment.Right : TextAlignment.Left),
				Foreground = Color(mine ? "#FF6B78" : "#E0434F"),
				Margin = new Thickness((!mine) ? 84 : 12, 8.0, mine ? 84 : 12, 8.0)
			};
			Grid.SetRow(Body, 1);
			base.Children.Add(Body);
			Border rule = new Border
			{
				Width = 1.5,
				VerticalAlignment = VerticalAlignment.Stretch,
				HorizontalAlignment = (mine ? System.Windows.HorizontalAlignment.Right : System.Windows.HorizontalAlignment.Left),
				Margin = new Thickness(mine ? 0.0 : 76.0, 6.0, mine ? 76.0 : 0.0, 7.0),
				IsHitTestVisible = false,
				Background = Color("#80E4002B")
			};
			Grid.SetRow(rule, 1);
			base.Children.Add(rule);
		}
	}

	private sealed class LightLayer : FrameworkElement
	{
		public readonly DrawingGroup Drawing = new DrawingGroup();

		protected override void OnRender(DrawingContext dc)
		{
			dc.DrawDrawing(Drawing);
		}
	}

	private sealed class SignalMotion
	{
		private const double TurnSeconds = 12.0;

		private const double ScanInterval = 20.0;

		private const double ScanSeconds = 1.12;

		private const double StripHeight = 25.0;

		private readonly bool mine;

		private readonly DrawingImage ring;

		private readonly DrawingImage strip;

		public readonly RotateTransform Spin = new RotateTransform(0.0, 32.0, 32.0);

		public readonly TranslateTransform Sweep = new TranslateTransform(0.0, -25.0);

		public SignalMotion(bool mine)
		{
			this.mine = mine;
			ring = Draw(64.0, delegate(DrawingContext dc)
			{
				Geometry geometry = Geometry.Parse("M17 11 A25.81 25.81 0 0 0 15 51 M47 53 A25.81 25.81 0 0 0 49 13");
				System.Windows.Media.Brush brush3 = Color(mine ? "#FF2A3C" : "#FF422A");
				double[] array = new double[3] { 10.0, 7.0, 4.2 };
				foreach (double num in array)
				{
					dc.PushOpacity((num > 5.0) ? 0.17 : 1.0);
					dc.DrawGeometry(null, new System.Windows.Media.Pen(brush3, num), geometry);
					dc.Pop();
				}
			});
			strip = Draw(25.0, delegate(DrawingContext dc)
			{
				LinearGradientBrush brush = new LinearGradientBrush(Colors.Transparent, mine ? System.Windows.Media.Color.FromArgb(104, byte.MaxValue, 42, 60) : System.Windows.Media.Color.FromArgb(104, byte.MaxValue, 67, 34), 90.0);
				dc.DrawRectangle(brush, null, new Rect(0.0, 0.0, 64.0, 25.0));
				Random random = new Random(mine ? 67 : 31);
				Typeface typeface = new Typeface(new System.Windows.Media.FontFamily("Consolas"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
				System.Windows.Media.Brush brush2 = Color(mine ? "#FFD9DD" : "#FFE5CD");
				for (int i = 0; i < 3; i++)
				{
					for (int j = 0; j < 12; j++)
					{
						if (random.Next(5) != 0)
						{
							FormattedText formattedText = new FormattedText("01X7#%/>:+=?@4F8"[random.Next("01X7#%/>:+=?@4F8".Length)].ToString(), CultureInfo.InvariantCulture, System.Windows.FlowDirection.LeftToRight, typeface, 9.0, brush2, 1.0);
							dc.PushOpacity((0.24 + 0.31 * (double)i) * (0.55 + 0.45 * random.NextDouble()));
							dc.DrawGeometry(brush2, null, formattedText.BuildGeometry(new System.Windows.Point((double)j * 5.5, (double)i * 7.5 - 1.0)));
							dc.Pop();
						}
					}
				}
				dc.DrawRectangle(brush2, null, new Rect(0.0, 23.5, 64.0, 1.0));
				dc.DrawRectangle(brush2, null, new Rect(6.0, 20.0, 12.0, 1.0));
				dc.DrawRectangle(brush2, null, new Rect(43.0, 12.0, 8.0, 1.0));
			});
		}

		private static DrawingImage Draw(double height, Action<DrawingContext> draw)
		{
			DrawingGroup drawingGroup = new DrawingGroup();
			using (DrawingContext drawingContext = drawingGroup.Open())
			{
				Rect rect = new Rect(0.0, 0.0, 64.0, height);
				drawingContext.PushClip(new RectangleGeometry(rect));
				drawingContext.DrawRectangle(System.Windows.Media.Brushes.Transparent, null, rect);
				draw(drawingContext);
				drawingContext.Pop();
			}
			DrawingImage drawingImage = new DrawingImage(drawingGroup);
			drawingImage.Freeze();
			return drawingImage;
		}

		public void Attach(Grid tile)
		{
			tile.Children.Add(new System.Windows.Controls.Image
			{
				Source = ring,
				RenderTransform = Spin,
				IsHitTestVisible = false
			});
			tile.Children.Add(new System.Windows.Controls.Image
			{
				Source = strip,
				Height = 25.0,
				VerticalAlignment = VerticalAlignment.Top,
				RenderTransform = Sweep,
				IsHitTestVisible = false,
				Stretch = Stretch.Fill
			});
		}

		public void Frame(double seconds)
		{
			Spin.Angle = (double)(mine ? (-360) : 360) * (seconds % 12.0) / 12.0;
			double num = seconds % 20.0 - (mine ? 8.5 : 6.0);
			double num2 = ((num >= 0.0 && num < 1.12) ? (-25.0 + 89.0 * num / 1.12) : (-25.0));
			if (Sweep.Y != num2)
			{
				Sweep.Y = num2;
			}
		}
	}

	private const string DemoKey = "0/弥生";

	private static readonly string Config = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QQ-Sideband", "include.txt");

	private static readonly string TransparencyFile = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Config), "transparency.txt");

	private const int MaxTransparency = 90;

	private int savedTransparency;

	private System.Windows.Media.Brush backdropFill;

	private readonly Dictionary<string, Session> sessions = new Dictionary<string, Session>();

	private readonly Changes changes = new Changes();

	private HashSet<string> names = new HashSet<string>();

	private NotifyIcon icon;

	private Window window;

	private Window options;

	private DesktopPet pet;

	private System.Windows.Controls.TextBox input;

	private Session active;

	private TextBlock stateLabel;

	private bool rendering;

	private bool scanning;

	private bool stopped;

	private bool locked;

	private string state = "正在查找 QQ 主窗口…";

	private DateTime lastScan;

	private bool paused;

	private int epoch;

	private LocalBridge bridge;

	private bool useBridge;

	private int localPort = 3001;

	private long localAccount;

	private string localToken = "";

	private const double CloseDuration = 910.0;

	private bool closingMotion;

	private readonly List<System.Windows.Point> fragments = new List<System.Windows.Point>();

	private readonly List<Tuple<TextBlock, int, int, int>> exitLabels = new List<Tuple<TextBlock, int, int, int>>();

	private int exitLines;

	private Geometry backdropClip;

	private DrawingBrush backdropTransition;

	private readonly SolidColorBrush tileCover = new SolidColorBrush(Colors.Black);

	private readonly SolidColorBrush composerCover = new SolidColorBrush(Colors.Black);

	private readonly Stopwatch motionWatch = new Stopwatch();

	private readonly LightLayer lights = new LightLayer
	{
		IsHitTestVisible = false,
		ClipToBounds = true
	};

	private Grid surface;

	private Grid header;

	private Grid identity;

	private Grid composer;

	private Grid footer;

	private StackPanel feed;

	private bool openingMotion;

	private const double OpenDuration = 1080.0;

	private const double FollowDuration = 480.0;

	private static readonly System.Windows.Media.Brush Ice = Color("#F2EDE9");

	private static readonly System.Windows.Media.Brush Aqua = Color("#FF2A3C");

	private static readonly System.Windows.Media.Brush Accent = Color("#FF6B78");

	private System.Windows.Point? anchor;

	private bool dragging;

	private readonly SignalMotion messageMotion = new SignalMotion(mine: false);

	private readonly SignalMotion replyMotion = new SignalMotion(mine: true);

	private readonly Stopwatch signalWatch = new Stopwatch();

	private readonly DispatcherTimer signalTimer = new DispatcherTimer(DispatcherPriority.Background)
	{
		Interval = TimeSpan.FromMilliseconds(40.0)
	};

	private AutomationSettings automation = new AutomationSettings();

	private string automationWarning = "";

	private readonly HashSet<string> autoSeen = new HashSet<string>();

	private readonly Queue<string> autoSeenOrder = new Queue<string>();

	private readonly Dictionary<string, DateTime> autoCooldown = new Dictionary<string, DateTime>();

	private readonly Queue<DateTime> autoSent = new Queue<DateTime>();

	private int autoSkipped;

	private int rxCount;

	private int txCount;

	private TextBlock hudLine;

	private Ellipse statusDot;

	private Canvas hudLayer;

	private TextBlock garble;

	private double lastGarbleAt = -1000.0;

	private System.Windows.Shapes.Rectangle glitchA;

	private System.Windows.Shapes.Rectangle glitchB;

	private DispatcherTimer glitchTimer;

	private DateTime glitchEnd;

	private readonly Random glitchRandom = new Random();

	private Popup quickPopup;

	private StackPanel quickList;

	private DateTime lastNotifyGlobal = DateTime.MinValue;

	private readonly Dictionary<string, DateTime> lastNotifyKey = new Dictionary<string, DateTime>();

	private static string BridgeFile => System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Config), "local-v11.bin");

	private static string PositionFile => System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Config), "position.txt");

	private T Get<T>(string key) where T : class
	{
		return (T)window.FindName(key);
	}

	private System.Windows.Controls.Button Btn(string name)
	{
		return Get<System.Windows.Controls.Button>(name);
	}

	private TextBlock Text(string name)
	{
		return Get<TextBlock>(name);
	}

	private static System.Windows.Media.Brush Color(string hex)
	{
		if (!Palette.Brushes.TryGetValue(hex, out var value))
		{
			value = (System.Windows.Media.Brush)new BrushConverter().ConvertFromString(hex);
			value.Freeze();
			Palette.Brushes.Add(hex, value);
		}
		return value;
	}

	[STAThread]
	private static int Main()
	{
		bool createdNew;
		using (new Mutex(initiallyOwned: true, "Local\\QQ-Sideband-tray", out createdNew))
		{
			if (!createdNew)
			{
				if (EventWaitHandle.TryOpenExisting("Local\\QQ-Sideband-Show", out var result))
				{
					using (result)
					{
						result.Set();
					}
				}
				return 0;
			}
			RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
			System.Windows.Application application = new System.Windows.Application
			{
				ShutdownMode = ShutdownMode.OnExplicitShutdown
			};
			App app = new App();
			app.Init();
			using EventWaitHandle wake = new EventWaitHandle(initialState: false, EventResetMode.AutoReset, "Local\\QQ-Sideband-Show");
			app.Start(wake);
			application.Run();
		}
		return 0;
	}

	private void ApplyFonts()
	{
		Text("HudLine").FontFamily = DisplayBook;
		Text("HudMode").FontFamily = DisplayBold;
		Text("EnterHint").FontFamily = DisplayBold;
		Text("SendLabel").FontFamily = DisplayBold;
		Text("Counter").FontFamily = DisplayBold;
		Text("SessionCount").FontFamily = DisplayBold;
	}

	private void Init()
	{
		using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Panel.xaml"))
		{
			window = (Window)XamlReader.Load(stream);
		}
		input = Get<System.Windows.Controls.TextBox>("Input");
		statusDot = Get<Ellipse>("StatusDot");
		hudLine = Text("HudLine");
		ApplyFonts();
		SetLogo();
		window.Icon = AppIcon();
		System.Windows.Shapes.Path path = Get<System.Windows.Shapes.Path>("Backdrop");
		backdropFill = path.Fill.Clone();
		path.Fill = backdropFill;
		InitMotion();
		Btn("Dismiss").Click += delegate
		{
			End(active, animate: true);
		};
		Btn("Settings").Click += delegate
		{
			Options();
		};
		Btn("Next").Click += delegate
		{
			Cycle();
		};
		Btn("Quick").Click += delegate
		{
			ShowQuick();
		};
		ScrollViewer scroll = Get<ScrollViewer>("Scroll");
		scroll.ScrollChanged += delegate
		{
			UpdateScrollNav();
			ClipBackdrop();
		};
		surface.SizeChanged += delegate
		{
			ClipBackdrop();
		};
		input.IsKeyboardFocusedChanged += delegate
		{
			UpdateHint();
		};
		Btn("Earlier").Click += delegate
		{
			scroll.PageUp();
		};
		Btn("Later").Click += delegate
		{
			scroll.PageDown();
		};
		Btn("Send").Click += async delegate
		{
			input.Focus();
			await Send();
		};
		bool composing = false;
		TextCompositionManager.AddPreviewTextInputStartHandler(input, delegate
		{
			composing = true;
		});
		input.AddHandler(TextCompositionManager.PreviewTextInputEvent, (TextCompositionEventHandler)delegate
		{
			composing = false;
		}, handledEventsToo: true);
		input.LostKeyboardFocus += delegate
		{
			composing = false;
		};
		input.PreviewKeyDown += async delegate(object s, System.Windows.Input.KeyEventArgs e)
		{
			Key key = ((e.Key == Key.ImeProcessed) ? e.SystemKey : e.Key);
			if (SendKey(key, Keyboard.Modifiers, composing))
			{
				e.Handled = true;
				if (!e.IsRepeat)
				{
					await Send();
				}
			}
		};
		window.PreviewKeyDown += delegate(object s, System.Windows.Input.KeyEventArgs e)
		{
			active?.Touch();
			Key key = ((e.Key == Key.ImeProcessed) ? e.SystemKey : e.Key);
			if (!composing && key == Key.Q && Keyboard.Modifiers == ModifierKeys.Control)
			{
				e.Handled = true;
				ShowQuick();
				return;
			}
			if (!composing && e.Key != Key.ImeProcessed && e.Key == Key.Escape && active != null && !active.Busy)
			{
				e.Handled = true;
				End(active, animate: true);
			}
		};
		window.PreviewMouseDown += delegate
		{
			active?.Touch();
		};
		window.PreviewMouseWheel += delegate
		{
			active?.Touch();
		};
		window.Closing += delegate(object s, CancelEventArgs e)
		{
			if (!stopped)
			{
				e.Cancel = true;
				End(active, animate: true);
			}
		};
		input.TextChanged += delegate
		{
			if (!rendering && active != null)
			{
				active.Draft = input.Text;
				active.Touch();
				UpdateHint();
				Btn("Send").IsEnabled = active.CanSubmit;
				if (!active.Busy)
				{
					active.Error = (active.Blocked ? Delivery.Unconfirmed.Error : "");
					Text("Notice").Text = active.Error;
					Text("Notice").Visibility = ((active.Error == "") ? Visibility.Collapsed : Visibility.Visible);
				}
				Countdown();
			}
		};
		window.SizeChanged += delegate
		{
			Position();
		};
		Get<Grid>("Header").MouseLeftButtonDown += DragPanel;
		UpdateHud();
	}

	private void Start(EventWaitHandle wake)
	{
		anchor = ReadPosition(PositionFile);
		SystemEvents.DisplaySettingsChanged += delegate
		{
			window.Dispatcher.BeginInvoke(new Action(Position));
		};
		savedTransparency = ReadTransparency(TransparencyFile);
		ApplyTransparency(savedTransparency);
		try
		{
			if (File.Exists(Config))
			{
				names = Parse(File.ReadAllText(Config));
			}
			LoadBridge();
			automation = AutomationConfig.Load(out automationWarning);
		}
		catch
		{
			System.Windows.MessageBox.Show("无法读取侧边栏配置，请检查本机设置和文件权限。");
			System.Windows.Application.Current.Shutdown();
			return;
		}
		ContextMenuStrip contextMenuStrip = new ContextMenuStrip();
		ToolStripItem status = contextMenuStrip.Items.Add(state);
		status.Enabled = false;
		contextMenuStrip.Opening += delegate
		{
			status.Text = state;
		};
		contextMenuStrip.Items.Add("预览侧边窗", null, delegate
		{
			Demo();
		});
		contextMenuStrip.Items.Add("荒坂终端设置", null, delegate
		{
			Options();
		});
		ToolStripMenuItem pause = contextMenuStrip.Items.Add("暂停监听") as ToolStripMenuItem;
		pause.CheckOnClick = true;
		pause.CheckedChanged += delegate
		{
			paused = pause.Checked;
			epoch++;
			state = (paused ? "已暂停" : "正在连接…");
			if (paused)
			{
				Clear();
			}
			changes.Reset();
			ConnectBridge();
			UpdateHud();
		};
		contextMenuStrip.Items.Add("退出", null, delegate
		{
			if (!sessions.Values.Any((Session x) => x.Busy))
			{
				stopped = true;
				epoch++;
				bridge?.Dispose();
				pet?.Dispose();
				icon.Visible = false;
				icon.Dispose();
				System.Windows.Application.Current.Shutdown();
			}
		});
		icon = new NotifyIcon
		{
			Icon = Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location),
			Text = "ARASAKA SIDEBAND",
			Visible = true,
			ContextMenuStrip = contextMenuStrip
		};
		icon.DoubleClick += delegate
		{
			Options();
		};
		SystemEvents.SessionSwitch += delegate(object s, SessionSwitchEventArgs e)
		{
			window.Dispatcher.BeginInvoke((Action)delegate
			{
				if (e.Reason == SessionSwitchReason.SessionLock)
				{
					locked = true;
					epoch++;
					Clear();
					changes.Reset();
					ConnectBridge();
				}
				if (e.Reason == SessionSwitchReason.SessionUnlock)
				{
					locked = false;
					epoch++;
					ConnectBridge();
				}
			});
		};
		DispatcherTimer dispatcherTimer = new DispatcherTimer();
		dispatcherTimer.Interval = TimeSpan.FromMilliseconds(250.0);
		dispatcherTimer.Tick += delegate
		{
			if (!locked)
			{
				if (wake.WaitOne(0))
				{
					Options();
				}
				if (sessions.Count != 0)
				{
					foreach (Session item in sessions.Values.Where((Session x) => x.Expired).ToList())
					{
						End(item, animate: true);
					}
					Countdown();
				}
				if (stateLabel != null && stateLabel.Text != state)
				{
					stateLabel.Text = state;
				}
				if (PollDue(DateTime.UtcNow))
				{
					Scan();
				}
			}
		};
		dispatcherTimer.Start();
		window.Dispatcher.BeginInvoke(new Action(ConnectBridge));
		SyncPet();
		Demo();
	}

	private void SyncPet()
	{
		if (automation.PetEnabled)
		{
			if (pet == null)
			{
				pet = new DesktopPet(Options, delegate
				{
					automation.PetEnabled = false;
					AutomationConfig.TrySave(automation);
					SyncPet();
				});
				pet.Show();
			}
		}
		else if (pet != null)
		{
			pet.Dispose();
			pet = null;
		}
	}

	private bool PollDue(DateTime now)
	{
		double totalMilliseconds;
		int num;
		if (!locked && !stopped && !useBridge && !paused && !scanning)
		{
			totalMilliseconds = (now - lastScan).TotalMilliseconds;
			if (sessions.Count <= 1)
			{
				Session session = active;
				if (session == null || session.Demo)
				{
					num = 700;
					goto IL_006d;
				}
			}
			num = 220;
			goto IL_006d;
		}
		return false;
		IL_006d:
		return totalMilliseconds >= (double)num;
	}

	private async void Scan()
	{
		scanning = true;
		lastScan = DateTime.UtcNow;
		int token = epoch;
		Dictionary<string, (string Id, int Preview)> tails = changes.CurrentTails();
		try
		{
			QQ.ScanResult scanResult = await Task.Run(() => QQ.Scan(tails));
			if (token == epoch && !stopped)
			{
				state = scanResult.Status;
				string text = "Sideband · " + state;
				if (icon.Text != text)
				{
					icon.Text = text;
				}
				ProcessRows(scanResult.Rows);
			}
		}
		catch
		{
			if (token == epoch && !stopped)
			{
				state = "Q07 QQ 控件读取失败，正在重试";
			}
		}
		finally
		{
			scanning = false;
		}
	}

	private void ProcessRows(List<Row> rows)
	{
		foreach (Row item in changes.Update(rows).AsEnumerable().Reverse())
		{
			if (item.Matches(names) && (item.HasBubble || !sessions.TryGetValue(item.Key, out var value) || !value.Busy || !(value.Draft.Trim() == item.Preview)))
			{
				Receive(item);
			}
		}
	}

	private void Demo()
	{
		if (locked)
		{
			return;
		}
		if (sessions.TryGetValue("0/弥生", out var value))
		{
			value.Touch();
			Select(value);
			if (!value.Keep && SystemParameters.ClientAreaAnimation)
			{
				StartMotion(opening: true);
			}
		}
		else
		{
			Receive(new Row
			{
				Name = "弥生",
				Preview = "我到天台了。\n你那边能看到今晚的流星雨吗？"
			}, demo: true);
		}
	}

	private void Receive(Row row, bool demo = false)
	{
		bool wasFocused = window.IsVisible && window.IsActive;
		if (closingMotion)
		{
			StopMotion();
		}
		if (!demo)
		{
			Session session = active;
			if (session != null && session.Demo && !active.Keep)
			{
				End(active);
			}
		}
		if (!sessions.TryGetValue(row.Key, out var value))
		{
			Dictionary<string, Session> dictionary = sessions;
			string key = row.Key;
			Session obj = new Session
			{
				Demo = demo
			};
			value = obj;
			dictionary[key] = obj;
		}
		row.Element = null;
		value.Row = row;
		value.Unavailable += row.Unavailable;
		value.Add(row.Message, mine: false, null, (value.Busy && row.HasBubble) ? row.PreviousId : null);
		if (!demo)
		{
			rxCount++;
		}
		if (active == null || value == active || demo || (!active.Keep && !input.IsKeyboardFocused && !window.IsMouseOver))
		{
			Select(value, incoming: true);
		}
		else
		{
			value.Pending += 1 + row.Unavailable;
			Tabs();
		}
		UpdateHud();
		pet?.Alert(row.Name);
		if (!demo)
		{
			NotifyIncoming(value, wasFocused);
			GlitchBurst(220);
			MaybeAutoReply(value, wasFocused);
		}
	}

	private void Cycle()
	{
		List<Session> list = sessions.Values.ToList();
		if (list.Count > 1)
		{
			Select(list[(list.IndexOf(active) + 1) % list.Count]);
		}
	}

	private void End(Session s, bool animate = false)
	{
		if (s == null || s.Busy)
		{
			return;
		}
		sessions.Remove(s.Row.Key);
		s.Lines.Clear();
		s.Draft = "";
		s.Row.Preview = "";
		s.Row.TailText = null;
		if (s != active)
		{
			Tabs();
			return;
		}
		active = null;
		if (sessions.Count > 0)
		{
			Select(sessions.Values.First());
			return;
		}
		if (animate && window.IsVisible && SystemParameters.ClientAreaAnimation)
		{
			StartClose();
			return;
		}
		window.Hide();
		ResetPanel();
	}

	private void Clear()
	{
		sessions.Clear();
		active = null;
		window.Hide();
		ResetPanel();
	}

	private void ResetPanel()
	{
		StopMotion();
		input.Clear();
		Get<StackPanel>("Feed").Children.Clear();
		Text("Contact").Text = "";
		header.ToolTip = null;
		input.ToolTip = null;
		Text("Notice").Text = "";
	}

	private void Tabs()
	{
		System.Windows.Controls.Button button = Btn("Next");
		button.Visibility = ((sessions.Count <= 1) ? Visibility.Collapsed : Visibility.Visible);
		int num = sessions.Values.Sum((Session x) => x.Pending);
		Text("SessionCount").Text = sessions.Count + " 会话";
		Get<Border>("Badge").Visibility = ((num <= 0) ? Visibility.Collapsed : Visibility.Visible);
		Text("Unread").Text = ((num > 99) ? "99+" : num.ToString());
		button.ToolTip = $"切换会话 · 其他会话 {num} 条未读";
		UpdateHud();
	}

	private void UpdateScrollNav()
	{
		ScrollViewer scrollViewer = Get<ScrollViewer>("Scroll");
		bool flag = scrollViewer.ScrollableHeight > 0.5;
		int num = active?.Unavailable ?? 0;
		Grid grid = Get<Grid>("ScrollNav");
		grid.Visibility = ((active == null || (!flag && num <= 0)) ? Visibility.Collapsed : Visibility.Visible);
		if (grid.Visibility == Visibility.Visible)
		{
			Btn("Earlier").IsEnabled = scrollViewer.VerticalOffset > 0.5;
			Btn("Later").IsEnabled = scrollViewer.VerticalOffset < scrollViewer.ScrollableHeight - 0.5;
			Text("MessageCount").Text = ((num == 0) ? $"共 {active.Lines.Count} 条" : $"已显示 {active.Lines.Count} 条 · 另 {num} 条请看 QQ");
		}
	}

	private void Select(Session s, bool incoming = false)
	{
		if (locked || s == null)
		{
			return;
		}
		bool flag = !window.IsVisible;
		bool flag2 = SystemParameters.ClientAreaAnimation && (flag || incoming);
		bool flag3 = openingMotion && incoming && active == s;
		if (!flag3)
		{
			StopMotion();
		}
		bool flag4 = active != s;
		active = s;
		s.Pending = 0;
		rendering = true;
		Text("Contact").Text = s.Row.Name;
		Text("Contact").Visibility = ((!s.Lines.Last().Mine) ? Visibility.Collapsed : Visibility.Visible);
		string text = ((s.Row.Peer > 0) ? ((s.Row.Group ? "群 " : "QQ ") + s.Row.Peer) : (s.Row.InTray ? "托盘监听" : "窗口监听"));
		header.ToolTip = (s.Demo ? "本地模拟消息 · 按住拖动" : (s.Row.Name + " · " + text + " · 按住拖动"));
		input.ToolTip = (s.Demo ? "本地演示，不发送真实消息" : ("回复 " + s.Row.Name + " · " + text));
		Text("Notice").Text = s.Error;
		Text("Notice").Visibility = ((s.Error == "") ? Visibility.Collapsed : Visibility.Visible);
		Text("SendLabel").Text = (s.Busy ? "SENDING" : "S E N D");
		Get<System.Windows.Shapes.Path>("SendArrow").Visibility = (s.Busy ? Visibility.Collapsed : Visibility.Visible);
		System.Windows.Controls.Button button = Btn("Dismiss");
		bool isEnabled = (Btn("Next").IsEnabled = !s.Busy);
		button.IsEnabled = isEnabled;
		input.IsReadOnly = s.Busy;
		if (input.Text != s.Draft)
		{
			input.Text = s.Draft;
			input.CaretIndex = input.Text.Length;
		}
		UpdateHint();
		Btn("Send").IsEnabled = s.CanSubmit;
		Tabs();
		Countdown();
		ScrollViewer scrollViewer = Get<ScrollViewer>("Scroll");
		bool num = !flag4 && incoming && scrollViewer.VerticalOffset < scrollViewer.ScrollableHeight - 1.0;
		SyncFeed(s, flag4);
		if (!num)
		{
			scrollViewer.ScrollToEnd();
		}
		UpdateScrollNav();
		rendering = false;
		if (flag)
		{
			if (flag2)
			{
				Get<Grid>("Surface").Opacity = 0.0;
			}
			Position();
			window.Show();
		}
		else if (flag4)
		{
			Keyboard.ClearFocus();
		}
		if (flag2)
		{
			window.UpdateLayout();
			if (flag3)
			{
				MotionFrame(motionWatch.Elapsed.TotalMilliseconds);
			}
			else
			{
				StartMotion(flag || s.Demo);
			}
		}
		UpdateHud();
		if (flag && !s.Demo)
		{
			GlitchBurst(160);
		}
	}

	private void Countdown()
	{
		if (active != null)
		{
			double num = (active.Keep ? 60.0 : Math.Max(0.0, Math.Min(60.0, active.Left)));
			((ScaleTransform)Get<Border>("Progress").RenderTransform).ScaleX = num / 60.0;
			Text("Counter").Text = (active.Keep ? "暂停清空" : (Math.Ceiling(num) + " s"));
		}
	}

	private static bool SendKey(Key key, ModifierKeys modifiers, bool composing)
	{
		if (!composing && key == Key.Return)
		{
			if (modifiers != 0)
			{
				return modifiers == ModifierKeys.Control;
			}
			return true;
		}
		return false;
	}

	private async Task Send()
	{
		Session s = active;
		if (s == null || !s.CanSubmit || sessions.Values.Any((Session x) => x.Busy))
		{
			return;
		}
		string text = s.Draft.Trim();
		if (!QQ.ValidText(text))
		{
			s.Error = "仅支持 1 至 500 字单行文字。";
			Select(s);
			return;
		}
		s.Error = "";
		s.Busy = true;
		Select(s);
		Delivery delivery = await DeliverCore(s, text);
		if (sessions.ContainsValue(s))
		{
			if (delivery.BubbleId != null)
			{
				changes.NoteSent(s.Row.Key, delivery.BubbleId);
			}
			s.Complete(text, delivery);
			if (Delivered(delivery))
			{
				txCount++;
				GlitchBurst(180);
			}
			if (s == active)
			{
				Select(s);
			}
			else
			{
				Tabs();
			}
			UpdateHud();
		}
	}

	private async Task<Delivery> DeliverCore(Session s, string text)
	{
		Row recipient = s.Row;
		IntPtr sidebar = new WindowInteropHelper(window).Handle;
		try
		{
			if (s.Demo)
			{
				return Delivery.Accepted;
			}
			if (recipient.Peer > 0)
			{
				return (bridge != null) ? (await bridge.Send(recipient, text)) : Delivery.Failed("本机接口未连接。");
			}
			return await Task.Run(() => QQ.Reply(recipient, text, sidebar));
		}
		catch
		{
			return Delivery.Unconfirmed;
		}
	}

	private static bool Delivered(Delivery delivery)
	{
		return delivery.BubbleId != null || string.IsNullOrEmpty(delivery.Error);
	}

	private static HashSet<string> Parse(string text)
	{
		return new HashSet<string>(from x in text.Split('\n')
			select x.Trim() into x
			where x != ""
			select x, StringComparer.Ordinal);
	}

	private static int ReadTransparency(string path)
	{
		try
		{
			if (File.Exists(path) && int.TryParse(File.ReadAllText(path), out var result) && result >= 0 && result <= 90)
			{
				return result;
			}
		}
		catch (IOException)
		{
		}
		catch (UnauthorizedAccessException)
		{
		}
		return 0;
	}

	private void ApplyTransparency(int value)
	{
		backdropFill.Opacity = 1.0 - (double)value / 100.0;
	}

	private Slider AddTransparency(StackPanel panel)
	{
		Grid grid = new Grid();
		grid.Children.Add(new TextBlock
		{
			Text = "背景透明度",
			FontSize = 16.0,
			FontWeight = FontWeights.Bold
		});
		TextBlock percent = new TextBlock
		{
			Text = savedTransparency + "%",
			Foreground = Color("#FF2A3C"),
			FontFamily = new System.Windows.Media.FontFamily("Consolas"),
			FontSize = 18.0,
			HorizontalAlignment = System.Windows.HorizontalAlignment.Right
		};
		grid.Children.Add(percent);
		panel.Children.Add(grid);
		Slider slider = new Slider
		{
			Minimum = 0.0,
			Maximum = 90.0,
			Value = savedTransparency,
			TickFrequency = 1.0,
			SmallChange = 1.0,
			LargeChange = 10.0,
			IsSnapToTickEnabled = true,
			IsMoveToPointEnabled = true,
			Margin = new Thickness(0.0, 10.0, 0.0, 4.0),
			Height = 24.0,
			VerticalAlignment = VerticalAlignment.Center
		};
		AutomationProperties.SetName(slider, "背景透明度");
		slider.ValueChanged += delegate(object s, RoutedPropertyChangedEventArgs<double> e)
		{
			int value = (int)Math.Round(e.NewValue);
			percent.Text = value + "%";
			ApplyTransparency(value);
			if (active == null)
			{
				Demo();
			}
			Session session = active;
			if (session != null && session.Demo)
			{
				active.Touch();
			}
		};
		panel.Children.Add(slider);
		Grid grid2 = new Grid
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 18.0)
		};
		grid2.Children.Add(new TextBlock
		{
			Text = "0% · 原始效果",
			Foreground = Color("#B49A94")
		});
		grid2.Children.Add(new TextBlock
		{
			Text = 90 + "% · 更透明",
			HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
			Foreground = Color("#B49A94")
		});
		panel.Children.Add(grid2);
		return slider;
	}

	// 【荒坂控制终端设置窗口】整体无边框切角样式、optRes 资源字典、各设置分栏与保存按钮均在此方法内
	private void Options()
	{
		if (options != null)
		{
			options.Activate();
			return;
		}
		ResourceDictionary optRes = (ResourceDictionary)System.Windows.Markup.XamlReader.Parse("""
<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
 <LinearGradientBrush x:Key="OptWindowBg" StartPoint="0,0" EndPoint="0,1">
  <GradientStop Offset="0" Color="#FD1F050A"/><GradientStop Offset="0.45" Color="#FB0D0206"/><GradientStop Offset="1" Color="#FA040103"/>
 </LinearGradientBrush>
 <LinearGradientBrush x:Key="OptFrame" StartPoint="0,0" EndPoint="1,1">
  <GradientStop Offset="0" Color="#FFFF6C7E"/><GradientStop Offset="0.4" Color="#E6FF1438"/><GradientStop Offset="1" Color="#998F0018"/>
 </LinearGradientBrush>
 <LinearGradientBrush x:Key="OptHead" StartPoint="0,0" EndPoint="0,1">
  <GradientStop Offset="0" Color="#F2380711"/><GradientStop Offset="0.6" Color="#CC16030A"/><GradientStop Offset="1" Color="#0016030A"/>
 </LinearGradientBrush>
 <LinearGradientBrush x:Key="OptRedFill" StartPoint="0,0" EndPoint="0,1">
  <GradientStop Offset="0" Color="#FFB8122E"/><GradientStop Offset="0.5" Color="#F2240310"/><GradientStop Offset="1" Color="#FF8A0016"/>
 </LinearGradientBrush>
 <LinearGradientBrush x:Key="OptRedFillHover" StartPoint="0,0" EndPoint="0,1">
  <GradientStop Offset="0" Color="#FFFF2B49"/><GradientStop Offset="0.5" Color="#FF4A0A20"/><GradientStop Offset="1" Color="#FFB8001F"/>
 </LinearGradientBrush>
 <LinearGradientBrush x:Key="OptInputBg" StartPoint="0,0" EndPoint="0,1">
  <GradientStop Offset="0" Color="#FF030203"/><GradientStop Offset="0.25" Color="#FF070204"/><GradientStop Offset="1" Color="#FF0C0206"/>
 </LinearGradientBrush>
 <LinearGradientBrush x:Key="OptSliderFill" StartPoint="0,0" EndPoint="1,0">
  <GradientStop Offset="0" Color="#8F0016"/><GradientStop Offset="1" Color="#FF6B7E"/>
 </LinearGradientBrush>
 <LinearGradientBrush x:Key="OptCardBg" StartPoint="0,0" EndPoint="1,1">
  <GradientStop Offset="0" Color="#F22A0610"/><GradientStop Offset="1" Color="#B30A0205"/>
 </LinearGradientBrush>
 <LinearGradientBrush x:Key="OptAccentV" StartPoint="0,0" EndPoint="0,1">
  <GradientStop Offset="0" Color="#FFFF5A70"/><GradientStop Offset="1" Color="#66FF1438"/>
 </LinearGradientBrush>
 <DrawingBrush x:Key="OptHazard" TileMode="Tile" Viewport="0,0,12,4" ViewportUnits="Absolute" Stretch="None">
  <DrawingBrush.Drawing><GeometryDrawing Brush="#99FF1438" Geometry="M0,4 L4,0 L7,0 L3,4 Z"/></DrawingBrush.Drawing>
 </DrawingBrush>
 <Style TargetType="TextBox">
  <Setter Property="Background" Value="{StaticResource OptInputBg}"/>
  <Setter Property="Foreground" Value="#F5ECEA"/>
  <Setter Property="CaretBrush" Value="#FF2B5A"/>
  <Setter Property="SelectionBrush" Value="#CCFF1438"/>
  <Setter Property="SelectionTextBrush" Value="#FFF4F1"/>
  <Setter Property="BorderBrush" Value="#66FF1438"/>
  <Setter Property="BorderThickness" Value="1"/>
  <Setter Property="FontFamily" Value="Microsoft YaHei UI"/>
  <Setter Property="Padding" Value="8,6"/>
  <Setter Property="Template">
   <Setter.Value>
    <ControlTemplate TargetType="TextBox">
     <Grid>
      <Border x:Name="Bd" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}"/>
      <Border Height="1" VerticalAlignment="Top" Background="#B3000000" Margin="1" IsHitTestVisible="False"/>
      <Border Height="1" VerticalAlignment="Bottom" Background="#26FF9AA6" Margin="1" IsHitTestVisible="False"/>
      <Path Stroke="#66FF1438" StrokeThickness="1" Data="M0.5 5.5V0.5H5.5" HorizontalAlignment="Left" VerticalAlignment="Top" Stretch="None" IsHitTestVisible="False"/>
      <ScrollViewer x:Name="PART_ContentHost" Padding="{TemplateBinding Padding}" VerticalAlignment="Center" Focusable="False"/>
     </Grid>
     <ControlTemplate.Triggers>
      <Trigger Property="IsKeyboardFocused" Value="True">
       <Setter TargetName="Bd" Property="BorderBrush" Value="#FFFF1438"/>
       <Setter TargetName="Bd" Property="Background" Value="#FF0A0205"/>
      </Trigger>
      <Trigger Property="IsEnabled" Value="False">
       <Setter Property="Opacity" Value="0.45"/>
      </Trigger>
     </ControlTemplate.Triggers>
    </ControlTemplate>
   </Setter.Value>
  </Setter>
 </Style>
 <Style TargetType="PasswordBox">
  <Setter Property="Background" Value="{StaticResource OptInputBg}"/>
  <Setter Property="Foreground" Value="#F5ECEA"/>
  <Setter Property="CaretBrush" Value="#FF2B5A"/>
  <Setter Property="SelectionBrush" Value="#CCFF1438"/>
  <Setter Property="BorderBrush" Value="#66FF1438"/>
  <Setter Property="BorderThickness" Value="1"/>
  <Setter Property="FontFamily" Value="Microsoft YaHei UI"/>
  <Setter Property="Padding" Value="8,6"/>
  <Setter Property="Template">
   <Setter.Value>
    <ControlTemplate TargetType="PasswordBox">
     <Grid>
      <Border x:Name="Bd" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}"/>
      <Border Height="1" VerticalAlignment="Top" Background="#B3000000" Margin="1" IsHitTestVisible="False"/>
      <ScrollViewer x:Name="PART_ContentHost" Padding="{TemplateBinding Padding}" VerticalAlignment="Center" Focusable="False"/>
     </Grid>
     <ControlTemplate.Triggers>
      <Trigger Property="IsKeyboardFocused" Value="True">
       <Setter TargetName="Bd" Property="BorderBrush" Value="#FFFF1438"/>
      </Trigger>
     </ControlTemplate.Triggers>
    </ControlTemplate>
   </Setter.Value>
  </Setter>
 </Style>
 <Style TargetType="CheckBox">
  <Setter Property="Foreground" Value="#F0E4E2"/>
  <Setter Property="FontFamily" Value="Microsoft YaHei UI"/>
  <Setter Property="Cursor" Value="Hand"/>
  <Setter Property="Template">
   <Setter.Value>
    <ControlTemplate TargetType="CheckBox">
     <Grid Background="Transparent">
      <Grid.ColumnDefinitions><ColumnDefinition Width="Auto"/><ColumnDefinition/></Grid.ColumnDefinitions>
      <Grid Width="18" Height="18" VerticalAlignment="Center" Margin="0,1,10,1">
       <Border x:Name="Box" Background="#FF070204" BorderBrush="#99FF1438" BorderThickness="1"/>
       <Border Height="1" VerticalAlignment="Top" Margin="1" Background="#40FFB0BA"/>
       <Path x:Name="Mark" Data="M3.5 8.5L6.5 11.5 12.5 4.5" Stroke="#FFF2F4F4" StrokeThickness="1.8" Visibility="Collapsed"/>
       <Border Width="3" Height="3" Background="#FFFF1438" VerticalAlignment="Bottom" HorizontalAlignment="Right" Margin="0,0,2,2"/>
      </Grid>
      <ContentPresenter Grid.Column="1" VerticalAlignment="Center" RecognizesAccessKey="True"/>
     </Grid>
     <ControlTemplate.Triggers>
      <Trigger Property="IsMouseOver" Value="True">
       <Setter TargetName="Box" Property="BorderBrush" Value="#FFFF5A6E"/>
      </Trigger>
      <Trigger Property="IsChecked" Value="True">
       <Setter TargetName="Box" Property="Background" Value="#CC8F0018"/>
       <Setter TargetName="Box" Property="BorderBrush" Value="#FFFF1438"/>
       <Setter TargetName="Mark" Property="Visibility" Value="Visible"/>
      </Trigger>
      <Trigger Property="IsEnabled" Value="False">
       <Setter Property="Opacity" Value="0.4"/>
       <Setter Property="Cursor" Value="Arrow"/>
      </Trigger>
     </ControlTemplate.Triggers>
    </ControlTemplate>
   </Setter.Value>
  </Setter>
 </Style>
 <Style TargetType="Slider">
  <Setter Property="Cursor" Value="Hand"/>
  <Setter Property="Template">
   <Setter.Value>
    <ControlTemplate TargetType="Slider">
     <Grid Height="24" Background="Transparent">
      <Border Height="4" VerticalAlignment="Center" Background="#FF030203" BorderBrush="#4DFF1438" BorderThickness="0.8"/>
      <Track x:Name="PART_Track">
       <Track.DecreaseRepeatButton>
        <RepeatButton Command="{x:Static Slider.DecreaseLarge}" Focusable="False">
         <RepeatButton.Template><ControlTemplate TargetType="RepeatButton">
          <Border Height="4" VerticalAlignment="Center" Background="{StaticResource OptSliderFill}"/>
         </ControlTemplate></RepeatButton.Template>
        </RepeatButton>
       </Track.DecreaseRepeatButton>
       <Track.IncreaseRepeatButton>
        <RepeatButton Command="{x:Static Slider.IncreaseLarge}" Focusable="False">
         <RepeatButton.Template><ControlTemplate TargetType="RepeatButton">
          <Border Height="4" VerticalAlignment="Center" Background="Transparent"/>
         </ControlTemplate></RepeatButton.Template>
        </RepeatButton>
       </Track.IncreaseRepeatButton>
       <Track.Thumb>
        <Thumb Width="12" Height="20">
         <Thumb.Template><ControlTemplate TargetType="Thumb">
          <Grid>
           <Border Background="{StaticResource OptRedFill}" BorderBrush="#FFFF7A8A" BorderThickness="1"/>
           <Border Height="1" VerticalAlignment="Top" Margin="1" Background="#B3FFC0C8"/>
           <Border Width="2" Height="8" HorizontalAlignment="Center" VerticalAlignment="Center" Background="#CCFFE0E4"/>
          </Grid>
         </ControlTemplate></Thumb.Template>
        </Thumb>
       </Track.Thumb>
      </Track>
     </Grid>
    </ControlTemplate>
   </Setter.Value>
  </Setter>
 </Style>
 <Style x:Key="OptGhost" TargetType="Button">
  <Setter Property="Foreground" Value="#FF8A95"/>
  <Setter Property="FontFamily" Value="Microsoft YaHei UI"/>
  <Setter Property="FontSize" Value="12"/>
  <Setter Property="Padding" Value="13,7"/>
  <Setter Property="Cursor" Value="Hand"/>
  <Setter Property="Background" Value="#CC160409"/>
  <Setter Property="BorderBrush" Value="#99FF1438"/>
  <Setter Property="BorderThickness" Value="1"/>
  <Setter Property="Template">
   <Setter.Value>
    <ControlTemplate TargetType="Button">
     <Grid>
      <Border Background="#CC030102" Margin="2,2,-2,-2"/>
      <Border x:Name="Bd" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" Padding="{TemplateBinding Padding}">
       <Grid>
        <Border Height="1" VerticalAlignment="Top" Background="#33FFB0BA" Margin="1"/>
        <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
       </Grid>
      </Border>
     </Grid>
     <ControlTemplate.Triggers>
      <Trigger Property="IsMouseOver" Value="True">
       <Setter TargetName="Bd" Property="Background" Value="#CC4A0814"/>
       <Setter TargetName="Bd" Property="BorderBrush" Value="#FFFF5A6E"/>
       <Setter Property="Foreground" Value="#FFF0E8"/>
      </Trigger>
      <Trigger Property="IsPressed" Value="True">
       <Setter TargetName="Bd" Property="Background" Value="#CC8F0018"/>
      </Trigger>
      <Trigger Property="IsEnabled" Value="False">
       <Setter Property="Opacity" Value="0.45"/>
      </Trigger>
     </ControlTemplate.Triggers>
    </ControlTemplate>
   </Setter.Value>
  </Setter>
 </Style>
 <Style x:Key="OptPrimary" TargetType="Button" BasedOn="{StaticResource OptGhost}">
  <Setter Property="Foreground" Value="#FFF6F2F2"/>
  <Setter Property="FontWeight" Value="Bold"/>
  <Setter Property="FontSize" Value="13"/>
  <Setter Property="Background" Value="{StaticResource OptRedFill}"/>
  <Setter Property="BorderBrush" Value="#FFFF6C7E"/>
  <Setter Property="Template">
   <Setter.Value>
    <ControlTemplate TargetType="Button">
     <Grid>
      <Border x:Name="Shadow" Background="#E6080002" Margin="3,3,-3,-3" BorderBrush="#40FF1438" BorderThickness="1"/>
      <Border x:Name="Bd" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" Padding="{TemplateBinding Padding}">
       <Grid>
        <Border Height="1" VerticalAlignment="Top" Background="#99FFD0D6" Margin="1"/>
        <Border Height="1.5" VerticalAlignment="Bottom" Background="#66000000" Margin="1"/>
        <Path Data="M0 0H7L0 7Z" Fill="#FFFF8A98" HorizontalAlignment="Right" VerticalAlignment="Bottom" Width="7" Height="7" Margin="0,0,1,1" Opacity="0.8"/>
        <Path Data="M0 0H7L0 7Z" Fill="#FFFF8A98" HorizontalAlignment="Left" VerticalAlignment="Top" Width="7" Height="7" Margin="1,1,0,0" Opacity="0.55"/>
        <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
       </Grid>
      </Border>
     </Grid>
     <ControlTemplate.Triggers>
      <Trigger Property="IsMouseOver" Value="True">
       <Setter TargetName="Bd" Property="Background" Value="{StaticResource OptRedFillHover}"/>
       <Setter TargetName="Bd" Property="BorderBrush" Value="#FFFFC0C8"/>
       <Setter TargetName="Bd" Property="Effect"><Setter.Value><DropShadowEffect ShadowDepth="0" BlurRadius="12" Color="#FF1438" Opacity="0.85"/></Setter.Value></Setter>
      </Trigger>
      <Trigger Property="IsPressed" Value="True">
       <Setter TargetName="Shadow" Property="Margin" Value="1,1,-1,-1"/>
      </Trigger>
      <Trigger Property="IsEnabled" Value="False">
       <Setter Property="Opacity" Value="0.45"/>
      </Trigger>
     </ControlTemplate.Triggers>
    </ControlTemplate>
   </Setter.Value>
  </Setter>
 </Style>
 <Style x:Key="OptClose" TargetType="Button">
  <Setter Property="Width" Value="34"/>
  <Setter Property="Height" Value="30"/>
  <Setter Property="Foreground" Value="#FF8A95"/>
  <Setter Property="FontFamily" Value="Microsoft YaHei UI"/>
  <Setter Property="FontSize" Value="12"/>
  <Setter Property="Cursor" Value="Hand"/>
  <Setter Property="Template">
   <Setter.Value>
    <ControlTemplate TargetType="Button">
     <Border x:Name="Bd" Background="Transparent" BorderBrush="#66FF1438" BorderThickness="1">
      <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
     </Border>
     <ControlTemplate.Triggers>
      <Trigger Property="IsMouseOver" Value="True">
       <Setter TargetName="Bd" Property="Background" Value="#CCB8001F"/>
       <Setter TargetName="Bd" Property="BorderBrush" Value="#FFFF7A8A"/>
       <Setter Property="Foreground" Value="#FFFFFFFF"/>
      </Trigger>
     </ControlTemplate.Triggers>
    </ControlTemplate>
   </Setter.Value>
  </Setter>
 </Style>
 <Style TargetType="ScrollBar">
  <Setter Property="Background" Value="Transparent"/>
  <Setter Property="Width" Value="10"/>
  <Setter Property="Template">
   <Setter.Value>
    <ControlTemplate TargetType="ScrollBar">
     <Grid Background="#260A0205">
      <Track x:Name="PART_Track" Orientation="Vertical" IsDirectionReversed="True">
       <Track.DecreaseRepeatButton>
        <RepeatButton Command="{x:Static ScrollBar.PageUpCommand}" Focusable="False">
         <RepeatButton.Template><ControlTemplate TargetType="RepeatButton"><Border Background="Transparent"/></ControlTemplate></RepeatButton.Template>
        </RepeatButton>
       </Track.DecreaseRepeatButton>
       <Track.IncreaseRepeatButton>
        <RepeatButton Command="{x:Static ScrollBar.PageDownCommand}" Focusable="False">
         <RepeatButton.Template><ControlTemplate TargetType="RepeatButton"><Border Background="Transparent"/></ControlTemplate></RepeatButton.Template>
        </RepeatButton>
       </Track.IncreaseRepeatButton>
       <Track.Thumb>
        <Thumb MinHeight="24">
         <Thumb.Template><ControlTemplate TargetType="Thumb">
          <Border Background="#CC8F0018" BorderBrush="#B3FF1438" BorderThickness="1" Margin="2,0"/>
         </ControlTemplate></Thumb.Template>
        </Thumb>
       </Track.Thumb>
      </Track>
     </Grid>
    </ControlTemplate>
   </Setter.Value>
  </Setter>
 </Style>
</ResourceDictionary>
""");
		StackPanel stackPanel = new StackPanel
		{
			Margin = new Thickness(24.0, 18.0, 24.0, 18.0)
		};
		System.Windows.Controls.TextBox NewBox(string value, double height)
		{
			System.Windows.Controls.TextBox textBox = new System.Windows.Controls.TextBox
			{
				Text = value,
				Padding = new Thickness(9.0, 6.0, 9.0, 6.0),
				MinHeight = 30.0,
				FontSize = 13.0
			};
			if (height > 0.0)
			{
				textBox.Height = height;
			}
			return textBox;
		}
		System.Windows.Controls.Button SmallButton(string label)
		{
			System.Windows.Controls.Button button = new System.Windows.Controls.Button
			{
				Content = label,
				Style = (Style)optRes["OptGhost"]
			};
			return button;
		}
		Grid optionsRoot = new Grid();
		optionsRoot.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		optionsRoot.RowDefinitions.Add(new RowDefinition());
		optionsRoot.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		ScrollViewer scroller = new ScrollViewer
		{
			Content = stackPanel,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
		};
		Grid.SetRow(scroller, 1);
		optionsRoot.Children.Add(scroller);
		Grid shell = new Grid
		{
			Margin = new Thickness(14.0)
		};
		Border bloom = new Border
		{
			Margin = new Thickness(-3.0),
			BorderBrush = Color("#38FF1438"),
			BorderThickness = new Thickness(6.0),
			IsHitTestVisible = false
		};
		shell.Children.Add(bloom);
		shell.Children.Add(new Border
		{
			Margin = new Thickness(-1.0),
			BorderBrush = Color("#59FF1438"),
			BorderThickness = new Thickness(3.0),
			IsHitTestVisible = false
		});
		Border mainFrame = new Border
		{
			Background = (System.Windows.Media.Brush)optRes["OptWindowBg"],
			BorderBrush = (System.Windows.Media.Brush)optRes["OptFrame"],
			BorderThickness = new Thickness(1.3)
		};
		shell.Children.Add(mainFrame);
		options = new Window
		{
			Title = "ARASAKA  //  侧边栏设置",
			Icon = AppIcon(),
			Width = 446.0,
			SizeToContent = SizeToContent.Height,
			ResizeMode = ResizeMode.NoResize,
			WindowStyle = WindowStyle.None,
			AllowsTransparency = true,
			WindowStartupLocation = WindowStartupLocation.CenterScreen,
			Background = System.Windows.Media.Brushes.Transparent,
			Foreground = Color("#D2B8BB"),
			Topmost = true,
			FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
			MaxHeight = SystemParameters.WorkArea.Height - 4.0,
			Content = shell
		};
		options.Resources = optRes;
		mainFrame.Child = optionsRoot;
		Grid head = new Grid
		{
			Height = 64.0,
			Background = (System.Windows.Media.Brush)optRes["OptHead"],
			Cursor = System.Windows.Input.Cursors.SizeAll
		};
		head.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		head.ColumnDefinitions.Add(new ColumnDefinition());
		head.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		head.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
		{
			if (e.ButtonState == MouseButtonState.Pressed)
			{
				try
				{
					options.DragMove();
				}
				catch
				{
				}
			}
		};
		head.Children.Add(new Border
		{
			Width = 5.0,
			Background = (System.Windows.Media.Brush)optRes["OptAccentV"]
		});
		StackPanel titleBlock = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(14.0, 0.0, 0.0, 0.0)
		};
		DockPanel titleRow = new DockPanel
		{
			LastChildFill = true
		};
		titleRow.Children.Add(new Border
		{
			Width = 6.0,
			Height = 6.0,
			Background = Color("#FF1438"),
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 1.0, 7.0, 0.0),
			Effect = new System.Windows.Media.Effects.DropShadowEffect
			{
				ShadowDepth = 0.0,
				BlurRadius = 8.0,
				Color = System.Windows.Media.Color.FromRgb(255, 20, 56),
				Opacity = 1.0
			}
		});
		titleRow.Children.Add(new TextBlock
		{
			Text = "ARASAKA  //  侧边栏控制终端",
			FontFamily = DisplayBold,
			FontSize = 17.0,
			Foreground = Color("#FF6C7C"),
			VerticalAlignment = VerticalAlignment.Center
		});
		titleBlock.Children.Add(titleRow);
		titleBlock.Children.Add(new TextBlock
		{
			Text = "アラサカ重工 · SIDEBAND CONTROL TERMINAL · 2077",
			FontFamily = new System.Windows.Media.FontFamily("Yu Gothic UI, Consolas, Microsoft YaHei UI"),
			FontSize = 9.5,
			Foreground = Color("#A8636C"),
			Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
		});
		Grid.SetColumn(titleBlock, 1);
		head.Children.Add(titleBlock);
		StackPanel headRight = new StackPanel
		{
			Orientation = System.Windows.Controls.Orientation.Horizontal,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 12.0, 0.0)
		};
		headRight.Children.Add(new TextBlock
		{
			Text = "● SECURE",
			FontFamily = new System.Windows.Media.FontFamily("Consolas"),
			FontSize = 8.5,
			Foreground = Color("#B05963"),
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 10.0, 0.0)
		});
		System.Windows.Controls.Button closeOptions = new System.Windows.Controls.Button
		{
			Content = "✕",
			Style = (Style)optRes["OptClose"],
			ToolTip = "关闭"
		};
		closeOptions.Click += delegate
		{
			options.Close();
		};
		headRight.Children.Add(closeOptions);
		Grid.SetColumn(headRight, 2);
		head.Children.Add(headRight);
		StackPanel headWrap = new StackPanel
		{
			ClipToBounds = true
		};
		headWrap.Children.Add(head);
		headWrap.Children.Add(new Border
		{
			Height = 3.0,
			Background = (System.Windows.Media.Brush)optRes["OptHazard"],
			Opacity = 0.7
		});
		Grid.SetRow(headWrap, 0);
		optionsRoot.Children.Add(headWrap);
		stateLabel = new TextBlock
		{
			Text = state,
			FontSize = 16.5,
			FontWeight = FontWeights.SemiBold,
			TextWrapping = TextWrapping.Wrap,
			Foreground = Color("#FF6E7D")
		};
		Grid stateCardGrid = new Grid();
		stateCardGrid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		stateCardGrid.ColumnDefinitions.Add(new ColumnDefinition());
		stateCardGrid.Children.Add(new Border
		{
			Width = 3.0,
			Background = (System.Windows.Media.Brush)optRes["OptAccentV"],
			Margin = new Thickness(0.0, 0.0, 11.0, 0.0)
		});
		Grid.SetColumn(stateLabel, 1);
		stateCardGrid.Children.Add(stateLabel);
		stackPanel.Children.Add(new Border
		{
			Background = (System.Windows.Media.Brush)optRes["OptCardBg"],
			BorderBrush = Color("#73FF1438"),
			BorderThickness = new Thickness(1.0),
			Padding = new Thickness(12.0, 10.0, 12.0, 10.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 14.0),
			Child = stateCardGrid
		});
		stackPanel.Children.Add(new TextBlock
		{
			Text = "原版 QQ 请停在消息页，点 × 收到托盘。显示“托盘监听”表示可读取列表。最小化可能暂停更新。",
			TextWrapping = TextWrapping.Wrap,
			LineHeight = 21.0,
			Margin = new Thickness(0.0, 0.0, 0.0, 18.0)
		});
		Func<bool> saveBridge = AddBridgeSettings(stackPanel);
		Func<bool> saveAi = AddAiSettings(stackPanel);
		Slider slider = AddTransparency(stackPanel);
		if (automationWarning.Length > 0)
		{
			stackPanel.Children.Add(new TextBlock
			{
				Text = automationWarning,
				Foreground = Color("#FFB45E"),
				TextWrapping = TextWrapping.Wrap,
				Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
			});
		}
		stackPanel.Children.Add(new TextBlock
		{
			Text = "常用语",
			FontSize = 16.0,
			FontWeight = FontWeights.Bold
		});
		stackPanel.Children.Add(new TextBlock
		{
			Text = "每行一条。单击填入输入框，Ctrl+单击直接发送。",
			TextWrapping = TextWrapping.Wrap,
			LineHeight = 20.0,
			Margin = new Thickness(0.0, 8.0, 0.0, 8.0)
		});
		System.Windows.Controls.TextBox quickBox = NewBox(string.Join(Environment.NewLine, automation.QuickReplies), 92.0);
		quickBox.AcceptsReturn = true;
		quickBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
		stackPanel.Children.Add(quickBox);
		stackPanel.Children.Add(new TextBlock
		{
			Text = "自动回复",
			FontSize = 16.0,
			FontWeight = FontWeights.Bold,
			Margin = new Thickness(0.0, 18.0, 0.0, 0.0)
		});
		stackPanel.Children.Add(new TextBlock
		{
			Text = "按关键词匹配最新一条消息。默认仅私聊；侧边窗不在前台时 UIA 模式只提示、不抢焦点。",
			TextWrapping = TextWrapping.Wrap,
			LineHeight = 20.0,
			Margin = new Thickness(0.0, 8.0, 0.0, 8.0)
		});
		System.Windows.Controls.CheckBox notify = new System.Windows.Controls.CheckBox
		{
			Content = "桌面通知 + 未读标记",
			IsChecked = automation.NotificationsEnabled,
			Foreground = System.Windows.Media.Brushes.White,
			FontSize = 14.0,
			Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
		};
		stackPanel.Children.Add(notify);
		System.Windows.Controls.CheckBox auto = new System.Windows.Controls.CheckBox
		{
			Content = "启用关键词自动回复（默认关闭）",
			IsChecked = automation.AutoReplyEnabled,
			Foreground = System.Windows.Media.Brushes.White,
			FontSize = 14.0,
			Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
		};
		stackPanel.Children.Add(auto);
		System.Windows.Controls.CheckBox group = new System.Windows.Controls.CheckBox
		{
			Content = "允许群聊自动回复（仅 OneBot 有效）",
			IsChecked = automation.AutoReplyGroups,
			Foreground = System.Windows.Media.Brushes.White,
			FontSize = 14.0,
			IsEnabled = automation.AutoReplyEnabled,
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
		};
		stackPanel.Children.Add(group);
		auto.Checked += delegate
		{
			group.IsEnabled = true;
		};
		auto.Unchecked += delegate
		{
			group.IsEnabled = false;
		};
		Grid numbers = new Grid
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
		};
		numbers.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		numbers.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		StackPanel coolPanel = new StackPanel
		{
			Margin = new Thickness(0.0, 0.0, 8.0, 0.0)
		};
		coolPanel.Children.Add(new TextBlock
		{
			Text = "同会话冷却（5-600 秒）",
			FontSize = 12.0
		});
		System.Windows.Controls.TextBox coolBox = NewBox(automation.CooldownSeconds.ToString(), 0.0);
		coolBox.Margin = new Thickness(0.0, 4.0, 0.0, 0.0);
		coolPanel.Children.Add(coolBox);
		numbers.Children.Add(coolPanel);
		StackPanel capPanel = new StackPanel
		{
			Margin = new Thickness(8.0, 0.0, 0.0, 0.0)
		};
		capPanel.Children.Add(new TextBlock
		{
			Text = "全局上限（1-60 条/分钟）",
			FontSize = 12.0
		});
		System.Windows.Controls.TextBox capBox = NewBox(automation.GlobalPerMinute.ToString(), 0.0);
		capBox.Margin = new Thickness(0.0, 4.0, 0.0, 0.0);
		capPanel.Children.Add(capBox);
		Grid.SetColumn(capPanel, 1);
		numbers.Children.Add(capPanel);
		stackPanel.Children.Add(numbers);
		stackPanel.Children.Add(new TextBlock
		{
			Text = "规则（每行：关键词 => 回复；# 开头为注释）",
			FontSize = 12.0,
			Margin = new Thickness(0.0, 0.0, 0.0, 4.0)
		});
		System.Windows.Controls.TextBox rulesBox = NewBox(AutoReplyEngine.RulesText(automation.Rules), 104.0);
		rulesBox.AcceptsReturn = true;
		rulesBox.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
		stackPanel.Children.Add(rulesBox);
		StackPanel testRow = new StackPanel
		{
			Orientation = System.Windows.Controls.Orientation.Horizontal,
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
		};
		System.Windows.Controls.TextBox testBox = NewBox("", 0.0);
		testBox.Width = 186.0;
		testBox.ToolTip = "输入一条测试消息，只做本地匹配，不会发送";
		testRow.Children.Add(testBox);
		System.Windows.Controls.Button testRule = SmallButton("规则自检");
		testRule.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
		testRow.Children.Add(testRule);
		System.Windows.Controls.Button testNotify = SmallButton("测试通知");
		testNotify.Margin = new Thickness(8.0, 0.0, 0.0, 0.0);
		testRow.Children.Add(testNotify);
		stackPanel.Children.Add(testRow);
		TextBlock autoStatus = new TextBlock
		{
			TextWrapping = TextWrapping.Wrap,
			Foreground = Color("#FF9AA3"),
			FontSize = 12.0,
			Margin = new Thickness(0.0, 6.0, 0.0, 14.0)
		};
		stackPanel.Children.Add(autoStatus);
		testRule.Click += delegate
		{
			if (!AutoReplyEngine.TryParseRules(rulesBox.Text, out var list2, out var error))
			{
				autoStatus.Text = error;
				return;
			}
			AutoReplyRule autoReplyRule = AutoReplyEngine.Match(list2, testBox.Text);
			autoStatus.Text = ((autoReplyRule == null) ? "未命中任何规则。" : $"命中「{autoReplyRule.Keyword}」 → {autoReplyRule.Reply}") + (AutoReplyEngine.IsImageOrDraft(testBox.Text) ? "（图片/草稿/纯符号会被跳过）" : "");
		};
		testNotify.Click += delegate
		{
			icon?.ShowBalloonTip(4000, "ARASAKA // 测试", "通知通道正常。", ToolTipIcon.Info);
			autoStatus.Text = "已发送测试通知；如未看到，请检查系统通知与专注助手。";
		};
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 18.0)
		};
		System.Windows.Controls.Button button = new System.Windows.Controls.Button
		{
			Content = "恢复默认位置",
			Style = (Style)optRes["OptGhost"]
		};
		button.Click += delegate
		{
			RememberPosition(null);
			if (active == null)
			{
				Demo();
			}
		};
		DockPanel.SetDock(button, Dock.Right);
		dockPanel.Children.Add(button);
		dockPanel.Children.Add(new TextBlock
		{
			Text = "拖动标题、姓名或收发图标，松开自动保存",
			VerticalAlignment = VerticalAlignment.Center,
			FontSize = 12.0
		});
		stackPanel.Children.Add(dockPanel);
		stackPanel.Children.Add(new TextBlock
		{
			Text = "桌宠 · 魔蝎 Capri",
			FontSize = 16.0,
			FontWeight = FontWeights.Bold
		});
		stackPanel.Children.Add(new TextBlock
		{
			Text = "桌面上的魔蝎 Capri（官网立绘 + 五种状态贴图）：单击互动会开心（爱心眼），双击会入侵（> < 眼吐舌故障），收到新消息会警戒（大眼惊讶），长时间没动静会闭眼休眠打盹。拖动换位置，右键菜单可隐藏或查看当前状态。",
			TextWrapping = TextWrapping.Wrap,
			LineHeight = 20.0,
			Margin = new Thickness(0.0, 8.0, 0.0, 8.0)
		});
		System.Windows.Controls.CheckBox petBox = new System.Windows.Controls.CheckBox
		{
			Content = "显示桌宠（魔蝎 Capri）",
			IsChecked = automation.PetEnabled,
			Foreground = System.Windows.Media.Brushes.White,
			FontSize = 14.0,
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		};
		stackPanel.Children.Add(petBox);
		StackPanel petRow = new StackPanel
		{
			Orientation = System.Windows.Controls.Orientation.Horizontal,
			Margin = new Thickness(0.0, 0.0, 0.0, 18.0)
		};
		System.Windows.Controls.Button removePet = SmallButton("删除桌宠");
		removePet.Click += delegate
		{
			petBox.IsChecked = false;
			automation.PetEnabled = false;
			AutomationConfig.TrySave(automation);
			SyncPet();
		};
		petRow.Children.Add(removePet);
		petRow.Children.Add(new TextBlock
		{
			Text = "立即移除并保存，可随时重新勾选恢复",
			VerticalAlignment = VerticalAlignment.Center,
			FontSize = 12.0,
			Margin = new Thickness(10.0, 0.0, 0.0, 0.0)
		});
		stackPanel.Children.Add(petRow);
		stackPanel.Children.Add(new TextBlock
		{
			Text = "显示哪些会话",
			FontSize = 16.0,
			FontWeight = FontWeights.Bold
		});
		stackPanel.Children.Add(new TextBlock
		{
			Text = "留空接收全部。每行填一个会话名。本机接口模式也可填 QQ 号或群号。",
			TextWrapping = TextWrapping.Wrap,
			LineHeight = 21.0,
			Margin = new Thickness(0.0, 8.0, 0.0, 10.0)
		});
		System.Windows.Controls.TextBox box = new System.Windows.Controls.TextBox
		{
			Text = string.Join(Environment.NewLine, names),
			AcceptsReturn = true,
			Height = 145.0,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			Padding = new Thickness(10.0),
			Background = Color("#14080A"),
			Foreground = System.Windows.Media.Brushes.White,
			CaretBrush = Color("#FF2B5A"),
			FontSize = 14.0,
			BorderBrush = Color("#6E2530")
		};
		stackPanel.Children.Add(box);
		stackPanel.Children.Add(new TextBlock
		{
			Text = "设置仅保存在本机。侧边窗关闭或闲置 60 秒会清空本轮消息，有草稿时暂停计时。",
			TextWrapping = TextWrapping.Wrap,
			LineHeight = 21.0,
			Margin = new Thickness(0.0, 10.0, 0.0, 16.0)
		});
		StackPanel stackPanel2 = new StackPanel
		{
			Orientation = System.Windows.Controls.Orientation.Horizontal,
			HorizontalAlignment = System.Windows.HorizontalAlignment.Right
		};
		System.Windows.Controls.Button button2 = new System.Windows.Controls.Button
		{
			Content = "模拟来信",
			Width = 108.0,
			Height = 36.0,
			Padding = new Thickness(0.0),
			Style = (Style)optRes["OptGhost"]
		};
		button2.Click += delegate
		{
			Demo();
		};
		System.Windows.Controls.Button button3 = new System.Windows.Controls.Button
		{
			Content = "保存设置",
			Width = 114.0,
			Height = 36.0,
			Padding = new Thickness(0.0),
			Margin = new Thickness(10.0, 0.0, 0.0, 0.0),
			Style = (Style)optRes["OptPrimary"]
		};
		button3.Click += delegate
		{
			try
			{
				HashSet<string> hashSet = Parse(box.Text);
				if (!AutoReplyEngine.TryParseQuickReplies(quickBox.Text, out var quickReplies, out var error) || !AutoReplyEngine.TryParseRules(rulesBox.Text, out var rules, out error))
				{
					System.Windows.MessageBox.Show(options, error, "常用语 / 自动回复");
					return;
				}
				if (!int.TryParse(coolBox.Text.Trim(), out var cooldown) || cooldown < 5 || cooldown > 600)
				{
					System.Windows.MessageBox.Show(options, "同会话冷却需为 5-600 秒。", "自动回复");
					return;
				}
				if (!int.TryParse(capBox.Text.Trim(), out var perMinute) || perMinute < 1 || perMinute > 60)
				{
					System.Windows.MessageBox.Show(options, "全局上限需为 1-60 条/分钟。", "自动回复");
					return;
				}
				bool notifyOn = notify.IsChecked.GetValueOrDefault();
				bool autoOn = auto.IsChecked.GetValueOrDefault();
				bool groupOn = autoOn && group.IsChecked.GetValueOrDefault();
				bool petOn = petBox.IsChecked.GetValueOrDefault();
				if (autoOn && !automation.AutoReplyEnabled && System.Windows.MessageBox.Show(options, "开启后，命中关键词的新消息会以你的名义自动发送回复。默认仅私聊；UIA 模式只在侧边窗位于前台时发送。确定开启？", "确认自动回复", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
				{
					return;
				}
				AutomationSettings next = new AutomationSettings
				{
					NotificationsEnabled = notifyOn,
					AutoReplyEnabled = autoOn,
					AutoReplyGroups = groupOn,
					PetEnabled = petOn,
					CooldownSeconds = cooldown,
					GlobalPerMinute = perMinute,
					QuickReplies = quickReplies,
					Rules = rules
				};
				Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Config));
				if (!saveAi())
				{
					return;
				}
				if (!saveBridge())
				{
					return;
				}
				string text = AutomationConfig.TrySave(next);
				if (text != null)
				{
					System.Windows.MessageBox.Show(options, text, "自动回复");
					return;
				}
				automation = next;
				automationWarning = "";
				SyncPet();
				autoSkipped = 0;
				autoSeen.Clear();
				autoSeenOrder.Clear();
				autoCooldown.Clear();
				int num = (int)Math.Round(slider.Value);
				if (!names.SetEquals(hashSet))
				{
					File.WriteAllLines(Config, hashSet);
				}
				if (num != savedTransparency)
				{
					File.WriteAllText(TransparencyFile, num.ToString());
				}
				savedTransparency = num;
				names = hashSet;
				foreach (Session item in sessions.Values.Where((Session x) => !x.Demo && !x.Row.Matches(names)).ToList())
				{
					End(item);
				}
				UpdateHud();
				options.Close();
			}
			catch
			{
				System.Windows.MessageBox.Show("无法保存设置，请检查文件权限。");
			}
		};
		stackPanel2.Children.Add(button2);
		stackPanel2.Children.Add(button3);
		Grid footerGrid = new Grid();
		footerGrid.RowDefinitions.Add(new RowDefinition
		{
			Height = new GridLength(2.0)
		});
		footerGrid.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		footerGrid.Children.Add(new Border
		{
			Height = 2.0,
			Background = (System.Windows.Media.Brush)optRes["OptHazard"],
			Opacity = 0.55
		});
		stackPanel2.Margin = new Thickness(0.0, 10.0, 0.0, 0.0);
		Grid.SetRow(stackPanel2, 1);
		footerGrid.Children.Add(stackPanel2);
		Border footer = new Border
		{
			Background = Color("#FA0A0205"),
			BorderBrush = Color("#59FF1438"),
			BorderThickness = new Thickness(0.0, 1.0, 0.0, 0.0),
			Padding = new Thickness(24.0, 8.0, 24.0, 14.0),
			Child = footerGrid
		};
		Grid.SetRow(footer, 2);
		optionsRoot.Children.Add(footer);
		for (int i = 0; i < stackPanel.Children.Count; i++)
		{
			if (stackPanel.Children[i] is TextBlock heading && heading.FontSize == 16.0 && heading.FontWeight == FontWeights.Bold)
			{
				heading.Foreground = Color("#FF6E7D");
				heading.VerticalAlignment = VerticalAlignment.Center;
				Grid headingGrid = new Grid
				{
					Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
				};
				headingGrid.ColumnDefinitions.Add(new ColumnDefinition
				{
					Width = GridLength.Auto
				});
				headingGrid.ColumnDefinitions.Add(new ColumnDefinition());
				headingGrid.Children.Add(new Border
				{
					Width = 3.0,
					Height = 15.0,
					Background = (System.Windows.Media.Brush)optRes["OptAccentV"],
					Margin = new Thickness(0.0, 0.0, 9.0, 0.0),
					VerticalAlignment = VerticalAlignment.Center
				});
				Grid.SetColumn(heading, 1);
				stackPanel.Children.RemoveAt(i);
				headingGrid.Children.Add(heading);
				stackPanel.Children.Insert(i, headingGrid);
			}
		}
		options.Closed += delegate
		{
			ApplyTransparency(savedTransparency);
			options = null;
			stateLabel = null;
		};
		options.Show();
		options.Activate();
	}

	private void LoadBridge()
	{
		if (File.Exists(BridgeFile))
		{
			string[] array = Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(BridgeFile), null, DataProtectionScope.CurrentUser)).Split('\n');
			if (array.Length != 3 || !int.TryParse(array[0], out localPort) || localPort < 1 || localPort > 65535 || !long.TryParse(array[1], out localAccount) || localAccount <= 0)
			{
				throw new FormatException();
			}
			localToken = array[2];
			useBridge = true;
		}
	}

	private void ConnectBridge()
	{
		bridge?.Dispose();
		bridge = null;
		if (!useBridge || paused || stopped || locked)
		{
			return;
		}
		int generation = epoch;
		bridge = new LocalBridge(localPort, localAccount, localToken, delegate(string message)
		{
			if (epoch == generation)
			{
				state = message;
				icon.Text = "Sideband · " + state;
			}
		}, delegate(Row row)
		{
			if (epoch == generation && !locked && !paused && !stopped && row.Matches(names))
			{
				Receive(row);
			}
		});
		bridge.Run();
	}

	// 【设置窗口 → 摩羯 AI 对话分栏】DeepSeek API Key/地址/模型 + Claude Code 开关/路径/测试连接/查看角色档案
	private Func<bool> AddAiSettings(StackPanel panel)
	{
		AiSettings loaded = AiSettings.Load();
		StackPanel section = new StackPanel();
		panel.Children.Add(new TextBlock
		{
			Text = "摩羯 AI 对话（DeepSeek API）",
			FontSize = 16.0,
			FontWeight = FontWeights.Bold,
			Margin = new Thickness(0.0, 18.0, 0.0, 0.0)
		});
		panel.Children.Add(new TextBlock
		{
			Text = "接入 DeepSeek（或任意 OpenAI 兼容 /chat/completions 接口），让桌宠按官方设定人格对话。右键桌宠可打开对话窗口与角色档案。API Key 通过 Windows DPAPI 加密保存在本机，不会写入配置文件或日志。",
			TextWrapping = TextWrapping.Wrap,
			LineHeight = 20.0,
			Margin = new Thickness(0.0, 8.0, 0.0, 8.0)
		});
		panel.Children.Add(section);
		System.Windows.Controls.CheckBox enabled = new System.Windows.Controls.CheckBox
		{
			Content = "启用摩羯 AI 对话（需要 API Key）",
			IsChecked = loaded.Enabled,
			Foreground = System.Windows.Media.Brushes.White,
			FontSize = 14.0,
			Margin = new Thickness(0.0, 0.0, 0.0, 4.0)
		};
		section.Children.Add(enabled);
		System.Windows.Controls.CheckBox useClaude = new System.Windows.Controls.CheckBox
		{
			Content = "改用本机 Claude Code CLI（拥有控制电脑权限，等同于 Claude）",
			IsChecked = loaded.UseClaude,
			Foreground = System.Windows.Media.Brushes.White,
			FontSize = 14.0,
			Margin = new Thickness(0.0, 6.0, 0.0, 2.0)
		};
		section.Children.Add(useClaude);
		section.Children.Add(new TextBlock
		{
			Text = "⚠ 勾选后，摩羯会调用本机 Claude Code（--dangerously-skip-permissions），可以读写你电脑上的文件、运行命令、操作用户的电脑。请确认你信任本机已安装并配置好的 Claude Code。",
			TextWrapping = TextWrapping.Wrap,
			LineHeight = 19.0,
			Foreground = Color("#FFB45E"),
			Margin = new Thickness(0.0, 4.0, 0.0, 6.0)
		});
		System.Windows.Controls.TextBox claudePath = AiField(section, "Claude Code 可执行文件（留空自动检测，本机示例：G:\\node\\node_global\\node_modules\\@anthropic-ai\\claude-code\\bin\\claude.exe）", loaded.ClaudePath ?? "");
		System.Windows.Controls.TextBox baseUrl = AiField(section, "接口地址（OpenAI 兼容，默认 DeepSeek）", string.IsNullOrWhiteSpace(loaded.BaseUrl) ? "https://api.deepseek.com" : loaded.BaseUrl);
		System.Windows.Controls.TextBox model = AiField(section, "模型名称", string.IsNullOrWhiteSpace(loaded.Model) ? "deepseek-chat" : loaded.Model);
		section.Children.Add(new TextBlock
		{
			Text = "API Key（保存在本机 DPAPI 加密文件 ai-key.dat）",
			Margin = new Thickness(0.0, 8.0, 0.0, 4.0)
		});
		PasswordBox key = new PasswordBox
		{
			Password = loaded.ApiKey ?? "",
			Padding = new Thickness(9.0, 6.0, 9.0, 6.0),
			FontSize = 13.0
		};
		section.Children.Add(key);
		StackPanel row = new StackPanel
		{
			Orientation = System.Windows.Controls.Orientation.Horizontal,
			Margin = new Thickness(0.0, 10.0, 0.0, 2.0)
		};
		System.Windows.Controls.Button test = new System.Windows.Controls.Button
		{
			Content = "测试连接",
			Style = (Style)options.FindResource("OptGhost"),
			Padding = new Thickness(12.0, 5.0, 12.0, 5.0)
		};
		System.Windows.Controls.Button profile = new System.Windows.Controls.Button
		{
			Content = "查看角色档案",
			Style = (Style)options.FindResource("OptGhost"),
			Padding = new Thickness(12.0, 5.0, 12.0, 5.0),
			Margin = new Thickness(8.0, 0.0, 0.0, 0.0)
		};
		profile.Click += delegate
		{
			CapriProfileWindow.Show();
		};
		TextBlock testStatus = new TextBlock
		{
			TextWrapping = TextWrapping.Wrap,
			LineHeight = 19.0,
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0),
			Foreground = Color("#B49A94")
		};
		test.Click += async delegate
		{
			test.IsEnabled = false;
			testStatus.Foreground = Color("#B49A94");
			testStatus.Text = "正在测试连接…";
			try
			{
				AiSettings probe = new AiSettings
				{
					Enabled = true,
					BaseUrl = baseUrl.Text,
					Model = model.Text,
					ApiKey = key.Password,
					UseClaude = useClaude.IsChecked.GetValueOrDefault(),
					ClaudePath = claudePath.Text,
					ClaudeSession = ""
				};
				string reply;
				if (probe.UseClaude)
				{
					ClaudeCodeClient.Result result = await ClaudeCodeClient.RunAsync(probe, "你好，用一句话介绍你自己。", testOnly: true, System.Threading.CancellationToken.None);
					if (result.IsError)
					{
						throw new AiException(result.Text);
					}
					reply = result.Text;
				}
				else
				{
					List<DeepSeekClient.Turn> turns = new List<DeepSeekClient.Turn>
					{
						new DeepSeekClient.Turn("user", "你好，用一句话介绍你自己。")
					};
					reply = await DeepSeekClient.ChatAsync(probe, CapriProfile.SystemPrompt, turns, System.Threading.CancellationToken.None);
				}
				reply = (reply ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
				if (reply.Length > 90)
				{
					reply = reply.Substring(0, 90) + "…";
				}
				testStatus.Foreground = Color("#2BFF7A");
				testStatus.Text = "连接成功：CAPRI / " + reply;
			}
			catch (Exception ex)
			{
				testStatus.Foreground = Color("#FFB45E");
				testStatus.Text = (ex is AiException ? ex.Message : ("测试失败：" + ex.Message));
			}
			finally
			{
				test.IsEnabled = true;
			}
		};
		row.Children.Add(test);
		row.Children.Add(profile);
		section.Children.Add(row);
		section.Children.Add(testStatus);
		return delegate
		{
			string url = (baseUrl.Text ?? "").Trim();
			if (url.Length == 0)
			{
				url = "https://api.deepseek.com";
			}
			string modelName = (model.Text ?? "").Trim();
			if (modelName.Length == 0)
			{
				modelName = "deepseek-chat";
			}
			bool claudeOn = useClaude.IsChecked.GetValueOrDefault();
			string claudeExe = (claudePath.Text ?? "").Trim();
			try
			{
				DeepSeekClient.Endpoint(url);
			}
			catch (AiException ex)
			{
				System.Windows.MessageBox.Show(options, ex.Message, "摩羯 AI 对话");
				return false;
			}
			if (claudeOn && ClaudeCodeClient.Discover(claudeExe) == null)
			{
				System.Windows.MessageBox.Show(options, "找不到 Claude Code 可执行文件。请安装 Claude Code，或在“Claude Code 可执行文件”里填写 claude.exe 的完整路径。", "摩羯 AI 对话");
				return false;
			}
			AiSettings next = new AiSettings
			{
				Enabled = enabled.IsChecked.GetValueOrDefault(),
				BaseUrl = url,
				Model = modelName,
				ApiKey = (key.Password ?? "").Trim(),
				UseClaude = claudeOn,
				ClaudePath = claudeExe,
				ClaudeSession = AiSettings.Load().ClaudeSession ?? ""
			};
			try
			{
				AiSettings.Save(next);
			}
			catch (Exception)
			{
				System.Windows.MessageBox.Show(options, "无法保存摩羯 AI 设置，请检查文件权限。", "摩羯 AI 对话");
				return false;
			}
			return true;
		};
		System.Windows.Controls.TextBox AiField(StackPanel parent, string label, string value)
		{
			parent.Children.Add(new TextBlock
			{
				Text = label,
				Margin = new Thickness(0.0, 8.0, 0.0, 4.0)
			});
			System.Windows.Controls.TextBox textBox = new System.Windows.Controls.TextBox
			{
				Text = value,
				Padding = new Thickness(9.0, 6.0, 9.0, 6.0),
				FontSize = 13.0
			};
			parent.Children.Add(textBox);
			return textBox;
		}
	}

	private Func<bool> AddBridgeSettings(StackPanel panel)
	{
		System.Windows.Controls.CheckBox use = new System.Windows.Controls.CheckBox
		{
			Content = "使用本机 OneBot v11 接口（可选）",
			IsChecked = useBridge,
			Foreground = System.Windows.Media.Brushes.White,
			FontSize = 14.0,
			Margin = new Thickness(0.0, 0.0, 0.0, 10.0)
		};
		panel.Children.Add(use);
		StackPanel section = new StackPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 14.0)
		};
		panel.Children.Add(section);
		section.Children.Add(new TextBlock
		{
			Text = "需已有本机正向 WebSocket 服务。启用后独立收发，不操作 QQ 窗口。断线只重连，不补发。",
			TextWrapping = TextWrapping.Wrap,
			LineHeight = 20.0
		});
		System.Windows.Controls.TextBox port = Field("127.0.0.1 端口", localPort.ToString());
		System.Windows.Controls.TextBox account = Field("本人的 QQ 号（用于核对账号）", (localAccount == 0L) ? "" : localAccount.ToString());
		section.Children.Add(new TextBlock
		{
			Text = "访问令牌（如有）",
			Margin = new Thickness(0.0, 8.0, 0.0, 4.0)
		});
		PasswordBox token = new PasswordBox
		{
			Password = localToken,
			Padding = new Thickness(9.0, 6.0, 9.0, 6.0)
		};
		section.Children.Add(token);
		use.Checked += delegate
		{
			Refresh();
		};
		use.Unchecked += delegate
		{
			Refresh();
		};
		Refresh();
		return delegate
		{
			bool valueOrDefault = use.IsChecked.GetValueOrDefault();
			if (!valueOrDefault && !useBridge)
			{
				return true;
			}
			int result = localPort;
			long result2 = localAccount;
			if (valueOrDefault && (!int.TryParse(port.Text, out result) || result < 1 || result > 65535 || !long.TryParse(account.Text, out result2) || result2 <= 0 || token.Password.Any(char.IsControl)))
			{
				System.Windows.MessageBox.Show(options, "请检查端口、本人 QQ 号和令牌。");
				return false;
			}
			if (valueOrDefault == useBridge && result == localPort && result2 == localAccount && token.Password == localToken)
			{
				return true;
			}
			if (sessions.Values.Any((Session x) => !x.Demo && x.Keep))
			{
				System.Windows.MessageBox.Show(options, "请先处理未发送的草稿，再更换收发方式。");
				return false;
			}
			if (valueOrDefault)
			{
				byte[] bytes = Encoding.UTF8.GetBytes(result + "\n" + result2 + "\n" + token.Password);
				File.WriteAllBytes(BridgeFile, ProtectedData.Protect(bytes, null, DataProtectionScope.CurrentUser));
			}
			else
			{
				File.Delete(BridgeFile);
			}
			useBridge = valueOrDefault;
			localPort = result;
			localAccount = result2;
			localToken = (valueOrDefault ? token.Password : "");
			foreach (Session item in sessions.Values.Where((Session x) => !x.Demo).ToList())
			{
				End(item);
			}
			epoch++;
			changes.Reset();
			state = (paused ? "已暂停" : "正在连接…");
			ConnectBridge();
			return true;
		};
		System.Windows.Controls.TextBox Field(string label, string value)
		{
			section.Children.Add(new TextBlock
			{
				Text = label,
				Margin = new Thickness(0.0, 8.0, 0.0, 4.0)
			});
			System.Windows.Controls.TextBox textBox = new System.Windows.Controls.TextBox
			{
				Text = value,
				Padding = new Thickness(9.0, 6.0, 9.0, 6.0)
			};
			section.Children.Add(textBox);
			return textBox;
		}
		void Refresh()
		{
			section.Visibility = ((!use.IsChecked.GetValueOrDefault()) ? Visibility.Collapsed : Visibility.Visible);
		}
	}

	private void StartClose()
	{
		StopMotion();
		closingMotion = true;
		lastGarbleAt = -1000.0;
		UpdateSignals();
		window.UpdateLayout();
		surface.IsHitTestVisible = false;
		input.IsReadOnly = true;
		CloseFrame(0.0);
		motionWatch.Restart();
		CompositionTarget.Rendering += RenderMotion;
	}

	private void SampleLights()
	{
		int num = (int)surface.ActualWidth;
		int num2 = (int)surface.ActualHeight;
		if (num <= 0 || num2 <= 0)
		{
			return;
		}
		RenderTargetBitmap renderTargetBitmap = new RenderTargetBitmap(num, num2, 96.0, 96.0, PixelFormats.Pbgra32);
		renderTargetBitmap.Render(surface);
		byte[] array = new byte[4 * num * 16];
		Random random = new Random(71);
		for (int i = 0; i < num2; i += 16)
		{
			int num3 = Math.Min(16, num2 - i);
			renderTargetBitmap.CopyPixels(new Int32Rect(0, i, num, num3), array, 4 * num, 0);
			for (int j = 1; j < num3; j += 4)
			{
				for (int k = 1; k < num; k += 4)
				{
					int num4 = (j * num + k) * 4;
					if (Math.Max(array[num4], array[num4 + 2]) > 105 && random.Next(3) == 0)
					{
						fragments.Add(new System.Windows.Point(k, i + j));
					}
				}
			}
		}
	}

	private void FadeLines(double t)
	{
		double num = Math.Min(85.0, 195.0 / (double)Math.Max(1, exitLines - 1));
		foreach (Tuple<TextBlock, int, int, int> exitLabel in exitLabels)
		{
			TextBlock item = exitLabel.Item1;
			LinearGradientBrush linearGradientBrush = new LinearGradientBrush
			{
				StartPoint = default(System.Windows.Point),
				EndPoint = new System.Windows.Point(0.0, 1.0)
			};
			for (int i = exitLabel.Item2; i < exitLabel.Item3; i++)
			{
				int num2 = exitLabel.Item4 + exitLabel.Item3 - 1 - i;
				double num3 = Ease(Step(t - (double)num2 * num, 55.0, 180.0));
				System.Windows.Media.Color color = System.Windows.Media.Color.FromArgb((byte)(255.0 * (1.0 - num3)), byte.MaxValue, byte.MaxValue, byte.MaxValue);
				double num4 = item.LineHeight / item.ActualHeight;
				linearGradientBrush.GradientStops.Add(new GradientStop(color, (double)i * num4));
				linearGradientBrush.GradientStops.Add(new GradientStop(color, (double)(i + 1) * num4));
			}
			linearGradientBrush.Freeze();
			item.OpacityMask = linearGradientBrush;
		}
	}

	private void CloseFrame(double t)
	{
		double actualWidth = surface.ActualWidth;
		double actualHeight = surface.ActualHeight;
		if (actualWidth <= 0.0 || actualHeight <= 0.0)
		{
			return;
		}
		double chaos = Step(t, 0.0, 150.0);
		double flicker = 0.5 + 0.5 * Math.Sin(t * 0.101) * Math.Sin(t * 0.047 + 0.8);
		if (Math.Sin(t * 0.237 + 1.1) > 0.86)
		{
			flicker *= 0.15;
		}
		double collapse = Ease(Step(t, 620.0, 820.0));
		double opacity = ((t >= 820.0) ? 0.0 : ((1.0 - collapse) * (1.0 - 0.62 * chaos * (1.0 - flicker))));
		double shake = (1.0 - collapse) * (2.0 + 3.0 * chaos) + 5.0 * Math.Sin(collapse * Math.PI);
		surface.Opacity = opacity;
		header.Opacity = 1.0;
		identity.Opacity = 1.0;
		composer.Opacity = 1.0;
		footer.Opacity = 1.0;
		Text("Notice").Opacity = 1.0;
		surface.Clip = null;
		surface.RenderTransform = new TranslateTransform((glitchRandom.NextDouble() * 2.0 - 1.0) * shake, (glitchRandom.NextDouble() * 2.0 - 1.0) * shake * 0.4 + collapse * 18.0 * (glitchRandom.NextDouble() * 0.6 + 0.4));
		BlendBackdrop();
		using DrawingContext drawingContext = lights.Drawing.Open();
		if (t < 840.0)
		{
			int bars = 3 + glitchRandom.Next(4);
			for (int i = 0; i < bars; i++)
			{
				double barHeight = 1.0 + glitchRandom.NextDouble() * ((i == 0) ? 18.0 : 6.0);
				double y = glitchRandom.NextDouble() * Math.Max(1.0, actualHeight - barHeight);
				double x = glitchRandom.NextDouble() * 50.0 - 40.0;
				double barWidth = Math.Max(1.0, Math.Min(actualWidth * (0.3 + glitchRandom.NextDouble() * 0.8), actualWidth - x));
				System.Windows.Media.Brush brush = ((i % 3 == 0) ? Ice : ((i % 3 == 1) ? Color("#CCE4002B") : Color("#66000000")));
				drawingContext.DrawRectangle(brush, null, new Rect(x, y, barWidth, barHeight));
			}
			int specks = 8 + glitchRandom.Next(10);
			for (int j = 0; j < specks; j++)
			{
				drawingContext.DrawRectangle((glitchRandom.Next(3) == 0) ? Accent : Aqua, null, new Rect(glitchRandom.NextDouble() * actualWidth, glitchRandom.NextDouble() * actualHeight, 6.0 + glitchRandom.NextDouble() * 46.0, 1.0 + glitchRandom.NextDouble() * 2.2));
			}
		}
		if (t > 760.0 && t < 830.0)
		{
			drawingContext.DrawRectangle(Color("#40FFFFFF"), null, new Rect(0.0, 0.0, actualWidth, actualHeight));
		}
		if (garble != null)
		{
			if (t < 820.0)
			{
				garble.Visibility = Visibility.Visible;
				if (t - lastGarbleAt >= 48.0)
				{
					lastGarbleAt = t;
					garble.Text = Garble(actualWidth, actualHeight);
				}
				garble.Width = actualWidth;
				garble.Opacity = Math.Min(1.0, chaos * 0.95) * (0.5 + 0.5 * flicker);
			}
			else
			{
				garble.Visibility = Visibility.Collapsed;
			}
		}
	}

	private void SyncFeed(Session session, bool switched)
	{
		surface.LayoutUpdated -= FeedArranged;
		surface.LayoutUpdated += FeedArranged;
		if (switched)
		{
			feed.Children.Clear();
		}
		if (feed.Children.Count > 0 && session.Lines.Count > 0 && ((FloatingRow)feed.Children[0]).Line != session.Lines[0])
		{
			feed.Children.RemoveAt(0);
		}
		for (int i = 0; i < feed.Children.Count; i++)
		{
			if (i >= session.Lines.Count || ((FloatingRow)feed.Children[i]).Line != session.Lines[i])
			{
				feed.Children.RemoveRange(i, feed.Children.Count - i);
				break;
			}
		}
		for (int j = feed.Children.Count; j < session.Lines.Count; j++)
		{
			feed.Children.Add(new FloatingRow(session.Lines[j], session.Row.Name, DragPanel, session.Lines[j].Mine ? replyMotion : messageMotion));
		}
	}

	private void FeedArranged(object sender, EventArgs e)
	{
		surface.LayoutUpdated -= FeedArranged;
		ClipBackdrop();
	}

	private void ClipBackdrop()
	{
		if (!window.IsVisible || closingMotion || surface.ActualWidth <= 0.0 || surface.ActualHeight <= 0.0)
		{
			return;
		}
		GeometryGroup geometryGroup = new GeometryGroup();
		GeometryGroup geometryGroup2 = new GeometryGroup();
		Rect rect = Bounds(Get<ScrollViewer>("Scroll"));
		foreach (FloatingRow child in feed.Children)
		{
			Rect rect2 = Bounds(child.Signal);
			if (rect2.IntersectsWith(rect))
			{
				Geometry geometry = Place(Signals.Plate, rect2);
				if (!rect.Contains(rect2))
				{
					geometry = Geometry.Combine(geometry, new RectangleGeometry(rect), GeometryCombineMode.Intersect, null);
				}
				geometryGroup2.Children.Add(geometry);
			}
		}
		GeometryGroup geometryGroup3 = new GeometryGroup
		{
			FillRule = FillRule.EvenOdd
		};
		geometryGroup3.Children.Add(new RectangleGeometry(new Rect(surface.RenderSize)));
		geometryGroup3.Children.Add(geometryGroup);
		geometryGroup3.Children.Add(geometryGroup2);
		geometryGroup3.Freeze();
		backdropClip = geometryGroup3;
		DrawingGroup drawingGroup = new DrawingGroup();
		drawingGroup.Children.Add(new GeometryDrawing(System.Windows.Media.Brushes.Black, null, geometryGroup3));
		drawingGroup.Children.Add(new GeometryDrawing(tileCover, null, geometryGroup2));
		drawingGroup.Children.Add(new GeometryDrawing(composerCover, null, geometryGroup));
		backdropTransition = new DrawingBrush(drawingGroup);
		BlendBackdrop();
		Rect Bounds(FrameworkElement item)
		{
			return new Rect(item.TranslatePoint(default(System.Windows.Point), surface), item.RenderSize);
		}
		static Geometry Place(Geometry outline, Rect bounds)
		{
			Geometry geometry2 = outline.Clone();
			geometry2.Transform = new TranslateTransform(bounds.X, bounds.Y);
			return geometry2;
		}
	}

	private void BlendBackdrop()
	{
		if (backdropClip != null)
		{
			Grid grid = Get<Grid>("BackdropLayer");
			double opacity = identity.Opacity;
			double opacity2 = composer.Opacity;
			bool flag = opacity == 1.0 && opacity2 == 1.0;
			grid.Clip = (flag ? backdropClip : null);
			if (flag || (opacity == 0.0 && opacity2 == 0.0))
			{
				grid.OpacityMask = null;
				return;
			}
			tileCover.Opacity = 1.0 - opacity * opacity;
			composerCover.Opacity = 1.0 - opacity2 * opacity2;
			grid.OpacityMask = backdropTransition;
		}
	}

	private FloatingRow MessageAt(int index)
	{
		return (FloatingRow)feed.Children[index];
	}

	private void UpdateHint()
	{
		int length = input.Text.Length;
		bool empty = length == 0;
		bool showIdle = empty && !input.IsKeyboardFocused;
		Get<Border>("IdleMark").Visibility = (showIdle ? Visibility.Visible : Visibility.Hidden);
		TextBlock placeholder = Text("Placeholder");
		if (placeholder != null)
		{
			placeholder.Visibility = (showIdle ? Visibility.Visible : Visibility.Collapsed);
		}
		TextBlock hint = Text("EnterHint");
		if (empty)
		{
			hint.Text = "TX ↵";
			hint.Foreground = Color("#B4656C");
		}
		else
		{
			hint.Text = $"{length:000}/500";
			hint.Foreground = Color(length > 450 ? "#FF5A6E" : "#C46A74");
		}
	}

	private static double Step(double t, double from, double to)
	{
		return Math.Max(0.0, Math.Min(1.0, (t - from) / (to - from)));
	}

	private static double Ease(double f)
	{
		return f * f * (3.0 - 2.0 * f);
	}

	private void InitMotion()
	{
		surface = Get<Grid>("Surface");
		header = Get<Grid>("Header");
		identity = Get<Grid>("Identity");
		composer = Get<Grid>("Composer");
		footer = Get<Grid>("Footer");
		feed = Get<StackPanel>("Feed");
		hudLayer = new Canvas
		{
			IsHitTestVisible = false,
			ClipToBounds = true
		};
		garble = new TextBlock
		{
			FontFamily = new System.Windows.Media.FontFamily("Consolas"),
			FontSize = 10.0,
			LineHeight = 12.5,
			LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
			Foreground = Color("#D9FF2A3C"),
			IsHitTestVisible = false,
			Visibility = Visibility.Collapsed,
			Width = 400.0
		};
		Canvas.SetLeft(garble, 0.0);
		Canvas.SetTop(garble, 0.0);
		hudLayer.Children.Add(garble);
		glitchA = new System.Windows.Shapes.Rectangle
		{
			Height = 2.0,
			Visibility = Visibility.Collapsed,
			Fill = Color("#CCFF2A3C"),
			IsHitTestVisible = false
		};
		glitchB = new System.Windows.Shapes.Rectangle
		{
			Height = 1.0,
			Visibility = Visibility.Collapsed,
			Fill = Color("#B2F2EDE9"),
			IsHitTestVisible = false
		};
		Canvas.SetLeft(glitchA, 0.0);
		Canvas.SetLeft(glitchB, 0.0);
		hudLayer.Children.Add(glitchA);
		hudLayer.Children.Add(glitchB);
		glitchTimer = new DispatcherTimer(DispatcherPriority.Render)
		{
			Interval = TimeSpan.FromMilliseconds(33.0)
		};
		glitchTimer.Tick += delegate
		{
			GlitchFrame();
		};
		Grid grid = Get<Grid>("Root");
		grid.Children.Add(hudLayer);
		grid.Children.Add(lights);
		window.PreviewMouseDown += delegate
		{
			StopMotion();
		};
		window.PreviewKeyDown += delegate
		{
			StopMotion();
		};
		InitSignals();
		window.IsVisibleChanged += delegate
		{
			if (!window.IsVisible)
			{
				StopMotion();
			}
			UpdateSignals();
		};
	}

	private void StartMotion(bool opening)
	{
		StopMotion();
		openingMotion = opening;
		lastGarbleAt = -1000.0;
		MotionFrame(0.0);
		motionWatch.Restart();
		CompositionTarget.Rendering += RenderMotion;
	}

	private void RenderMotion(object sender, EventArgs args)
	{
		double totalMilliseconds = motionWatch.Elapsed.TotalMilliseconds;
		if (closingMotion)
		{
			if (!window.IsVisible || totalMilliseconds >= 860.0)
			{
				StopMotion();
			}
			else
			{
				CloseFrame(totalMilliseconds);
			}
		}
		else if (!window.IsVisible || totalMilliseconds >= (openingMotion ? OpenDuration : FollowDuration))
		{
			StopMotion();
		}
		else
		{
			MotionFrame(totalMilliseconds);
		}
	}

	private void StopMotion()
	{
		StopGlitch();
		if (!motionWatch.IsRunning && !openingMotion && !closingMotion)
		{
			return;
		}
		CompositionTarget.Rendering -= RenderMotion;
		motionWatch.Reset();
		openingMotion = false;
		surface.Clip = null;
		surface.RenderTransform = Transform.Identity;
		if (garble != null)
		{
			garble.Visibility = Visibility.Collapsed;
			garble.Text = "";
			garble.Opacity = 1.0;
		}
		Grid grid = surface;
		Grid grid2 = header;
		Grid grid3 = identity;
		Grid grid4 = composer;
		double num2 = (footer.Opacity = 1.0);
		double num4 = (grid4.Opacity = num2);
		double num6 = (grid3.Opacity = num4);
		double opacity = (grid2.Opacity = num6);
		grid.Opacity = opacity;
		BlendBackdrop();
		foreach (FloatingRow child in feed.Children)
		{
			TextBlock body = child.Body;
			body.OpacityMask = null;
			body.RenderTransform = Transform.Identity;
		}
		lights.Drawing.Children.Clear();
		if (closingMotion)
		{
			closingMotion = false;
			surface.RenderTransform = Transform.Identity;
			surface.IsHitTestVisible = true;
			Text("Notice").Opacity = 1.0;
			input.IsReadOnly = false;
			fragments.Clear();
			exitLabels.Clear();
			if (window.IsVisible)
			{
				window.Hide();
			}
			ResetPanel();
		}
	}

	private void MotionFrame(double t)
	{
		if (openingMotion)
		{
			double actualWidth = surface.ActualWidth;
			double actualHeight = surface.ActualHeight;
			if (actualWidth <= 0.0 || actualHeight <= 0.0)
			{
				return;
			}
			double intrusion = Step(t, 90.0, 270.0);
			double settle = Ease(Step(t, 620.0, 950.0));
			double flicker = 0.5 + 0.5 * Math.Sin(t * 0.097) * Math.Sin(t * 0.043 + 1.7);
			if (Math.Sin(t * 0.223 + 0.6) > 0.87)
			{
				flicker *= 0.12;
			}
			double opacity = Math.Max(intrusion * (0.32 + 0.68 * flicker), settle);
			if (t >= 950.0)
			{
				opacity = 1.0;
			}
			surface.Opacity = opacity;
			header.Opacity = opacity;
			identity.Opacity = opacity;
			composer.Opacity = opacity;
			footer.Opacity = opacity;
			double shake = (1.0 - settle) * ((t < 90.0) ? 6.0 : 2.6);
			if (shake > 0.0)
			{
				surface.RenderTransform = new TranslateTransform((glitchRandom.NextDouble() * 2.0 - 1.0) * shake, (glitchRandom.NextDouble() * 2.0 - 1.0) * shake * 0.35);
			}
			else
			{
				surface.RenderTransform = Transform.Identity;
			}
			BlendBackdrop();
			using DrawingContext drawingContext = lights.Drawing.Open();
			if (t < 950.0)
			{
				int bars = 2 + glitchRandom.Next(3);
				for (int i = 0; i < bars; i++)
				{
					double barHeight = 1.0 + glitchRandom.NextDouble() * ((i == 0) ? 14.0 : 5.0);
					double y = glitchRandom.NextDouble() * Math.Max(1.0, actualHeight - barHeight);
					double x = glitchRandom.NextDouble() * 40.0 - 30.0;
					double barWidth = Math.Max(1.0, Math.Min(actualWidth * (0.25 + glitchRandom.NextDouble() * 0.8), actualWidth - x));
					System.Windows.Media.Brush brush = ((i % 3 == 0) ? Ice : ((i % 3 == 1) ? Color("#CCE4002B") : Color("#66000000")));
					drawingContext.DrawRectangle(brush, null, new Rect(x, y, barWidth, barHeight));
				}
				int specks = 6 + glitchRandom.Next(8);
				for (int j = 0; j < specks; j++)
				{
					drawingContext.DrawRectangle((glitchRandom.Next(3) == 0) ? Accent : Aqua, null, new Rect(glitchRandom.NextDouble() * actualWidth, glitchRandom.NextDouble() * actualHeight, 6.0 + glitchRandom.NextDouble() * 46.0, 1.0 + glitchRandom.NextDouble() * 2.0));
				}
			}
			if (t > 930.0 && t < 1030.0)
			{
				drawingContext.DrawRectangle(Color("#40FFFFFF"), null, new Rect(0.0, 0.0, actualWidth, actualHeight));
			}
			if (garble != null)
			{
				if (t < 950.0)
				{
					garble.Visibility = Visibility.Visible;
					if (t - lastGarbleAt >= 48.0)
					{
						lastGarbleAt = t;
						garble.Text = Garble(actualWidth, actualHeight);
					}
					garble.Width = actualWidth;
					garble.Opacity = (1.0 - Ease(Step(t, 640.0, 950.0))) * (0.45 + 0.55 * flicker);
				}
				else
				{
					garble.Visibility = Visibility.Collapsed;
				}
			}
		}
		if (feed.Children.Count != 0)
		{
			Reveal(MessageAt(feed.Children.Count - 1).Body, openingMotion ? (t - 640.0) : t, openingMotion ? 400 : 425);
		}
	}

	private static StreamGeometry Edges(double width, double height, double extent, double progress)
	{
		StreamGeometry streamGeometry = new StreamGeometry();
		double num = Math.Min(3.5, extent * 0.45) * (1.0 - Ease(Step(progress, 0.42, 0.92)));
		int num2 = Math.Max(1, (int)(width / 12.0));
		double num3 = width / (double)num2;
		using (StreamGeometryContext streamGeometryContext = streamGeometry.Open())
		{
			streamGeometryContext.BeginFigure(new System.Windows.Point(0.0, height / 2.0 - extent), isFilled: true, isClosed: true);
			int[] array = new int[2] { 1, -1 };
			foreach (int num4 in array)
			{
				double num5 = height / 2.0 - (double)num4 * extent;
				if (num4 < 0)
				{
					streamGeometryContext.LineTo(new System.Windows.Point(width, num5), isStroked: true, isSmoothJoin: false);
				}
				for (int j = 0; j < num2; j++)
				{
					double num6 = ((num4 > 0) ? (num3 * (double)j) : (width - num3 * (double)j));
					double y = num5 + (double)num4 * num;
					streamGeometryContext.LineTo(new System.Windows.Point(num6 + (double)num4 * num3 * 0.26, num5), isStroked: true, isSmoothJoin: false);
					streamGeometryContext.LineTo(new System.Windows.Point(num6 + (double)num4 * num3 * 0.41, y), isStroked: true, isSmoothJoin: false);
					streamGeometryContext.LineTo(new System.Windows.Point(num6 + (double)num4 * num3 * 0.66, y), isStroked: true, isSmoothJoin: false);
					streamGeometryContext.LineTo(new System.Windows.Point(num6 + (double)num4 * num3 * 0.81, num5), isStroked: true, isSmoothJoin: false);
					streamGeometryContext.LineTo(new System.Windows.Point(num6 + (double)num4 * num3, num5), isStroked: true, isSmoothJoin: false);
				}
			}
		}
		streamGeometry.Freeze();
		return streamGeometry;
	}

	private static void LockLine(DrawingContext dc, double w, double h, double t)
	{
		double num = Step(t, 0.0, 175.0);
		double num2 = (w / 2.0 - 6.0) * (0.2 + 0.8 * (1.0 - Math.Pow(1.0 - num, 3.0)));
		double x = w / 2.0 - num2;
		double num3 = Math.Round(h / 2.0);
		double opacity = 0.45 + 0.55 * Math.Pow(Math.Cos(t * Math.PI / 58.0), 2.0);
		dc.PushOpacity(opacity);
		dc.DrawRectangle(Color("#164DF9FF"), null, new Rect(x, num3 - 6.0, 2.0 * num2, 12.0));
		dc.DrawRectangle(Color("#5550F9FF"), null, new Rect(x, num3 - 2.0, 2.0 * num2, 4.0));
		dc.DrawRectangle(Ice, null, new Rect(x, num3 - 0.8, 2.0 * num2, 1.6));
		dc.DrawRectangle(Aqua, null, new Rect(w / 2.0 - 12.0, num3 - 1.5, 24.0, 3.0));
		int[] array = new int[2] { -1, 1 };
		foreach (int num4 in array)
		{
			double num5 = w / 2.0 + (double)num4 * num2;
			dc.DrawRectangle(Accent, null, new Rect(num5 - 1.0, num3 - 7.0, 2.0, 14.0));
			for (int j = 0; j < 3; j++)
			{
				dc.DrawRectangle(Aqua, null, new Rect(num5 - (double)(num4 * (9 + j * 6)) - 1.0, num3 - 3.0, 1.0, 6.0));
			}
		}
		dc.Pop();
	}

	private static void ScanLine(DrawingContext dc, double width, double height, double phase)
	{
		double num = (height + 58.0) * phase;
		LinearGradientBrush brush = new LinearGradientBrush(System.Windows.Media.Color.FromArgb(0, 22, 231, byte.MaxValue), System.Windows.Media.Color.FromArgb(72, 62, 251, byte.MaxValue), 90.0);
		dc.DrawRectangle(brush, null, new Rect(0.0, num - 52.0, width, 52.0));
		dc.DrawRectangle(Color("#9953F5FF"), null, new Rect(0.0, num - 1.5, width, 3.0));
		dc.DrawRectangle(Ice, null, new Rect(0.0, num - 0.5, width, 1.0));
		dc.DrawRectangle(Aqua, null, new Rect(0.0, num - 3.0, 9.0, 6.0));
		dc.DrawRectangle(Aqua, null, new Rect(width - 9.0, num - 3.0, 9.0, 6.0));
	}

	private static void Reveal(TextBlock text, double time, double duration)
	{
		if (time >= duration)
		{
			text.OpacityMask = null;
			text.RenderTransform = Transform.Identity;
			return;
		}
		int num = Math.Max(1, (int)Math.Round(text.ActualHeight / text.LineHeight));
		double num2 = Math.Min(96.0, (duration - 180.0) / (double)Math.Max(1, Math.Min(8, num) - 1));
		LinearGradientBrush linearGradientBrush = new LinearGradientBrush
		{
			StartPoint = new System.Windows.Point(0.0, 0.0),
			EndPoint = new System.Windows.Point(0.0, 1.0)
		};
		int num3 = Math.Max(0, num - 8);
		for (int i = num3; i < num; i++)
		{
			double num4 = Ease(Step(time - (double)(i - num3) * num2, 0.0, 180.0));
			System.Windows.Media.Color color = System.Windows.Media.Color.FromArgb((byte)(255.0 * num4), byte.MaxValue, byte.MaxValue, byte.MaxValue);
			linearGradientBrush.GradientStops.Add(new GradientStop(color, (double)i / (double)num));
			linearGradientBrush.GradientStops.Add(new GradientStop(color, (double)(i + 1) / (double)num));
		}
		linearGradientBrush.Freeze();
		text.OpacityMask = linearGradientBrush;
		text.RenderTransform = new TranslateTransform(0.0, 6.0 * (1.0 - Ease(Step(time, 0.0, 230.0))));
	}

	private static System.Windows.Point? ReadPosition(string file)
	{
		try
		{
			if (!File.Exists(file))
			{
				return null;
			}
			string[] array = File.ReadAllText(file).Split(',');
			if (array.Length == 2 && int.TryParse(array[0], out var result) && int.TryParse(array[1], out var result2) && Math.Abs((long)result) < 1000000 && Math.Abs((long)result2) < 1000000)
			{
				return new System.Windows.Point(result, result2);
			}
		}
		catch (IOException)
		{
		}
		catch (UnauthorizedAccessException)
		{
		}
		return null;
	}

	private static void WritePosition(string file, System.Windows.Point? point)
	{
		if (!point.HasValue)
		{
			File.Delete(file);
			return;
		}
		Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file));
		File.WriteAllText(file, $"{Math.Round(point.Value.X)},{Math.Round(point.Value.Y)}");
	}

	private static System.Windows.Point Fit(System.Windows.Point desired, Rect bounds, double width, double height)
	{
		return new System.Windows.Point(Math.Max(bounds.Left, Math.Min(desired.X, bounds.Right - width)), Math.Max(bounds.Top, Math.Min(desired.Y, bounds.Bottom - height)));
	}

	private void Position()
	{
		if (!dragging)
		{
			Rect bounds = SystemParameters.WorkArea;
			System.Windows.Point desired = anchor ?? new System.Windows.Point(bounds.Right - window.Width - 24.0, bounds.Top + bounds.Height * 0.21);
			if (anchor.HasValue)
			{
				DpiScale dpi = VisualTreeHelper.GetDpi(window);
				System.Drawing.Rectangle workingArea = Screen.FromPoint(new System.Drawing.Point((int)Math.Round((desired.X + window.Width / 2.0) * dpi.DpiScaleX), (int)Math.Round((desired.Y + Math.Min(80.0, window.ActualHeight / 2.0)) * dpi.DpiScaleY))).WorkingArea;
				bounds = new Rect((double)workingArea.Left / dpi.DpiScaleX, (double)workingArea.Top / dpi.DpiScaleY, (double)workingArea.Width / dpi.DpiScaleX, (double)workingArea.Height / dpi.DpiScaleY);
			}
			System.Windows.Point point = Fit(desired, bounds, window.Width, window.ActualHeight + (double)((!anchor.HasValue) ? 16 : 0));
			window.Left = point.X;
			window.Top = point.Y;
		}
	}

	private void RememberPosition(System.Windows.Point? point)
	{
		anchor = point;
		Position();
		try
		{
			WritePosition(PositionFile, anchor);
		}
		catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
		{
			System.Windows.MessageBox.Show("窗口已移动，但无法保存位置。请检查本机配置目录的写入权限。");
		}
	}

	private void DragPanel(object sender, MouseButtonEventArgs e)
	{
		if (e.ButtonState != MouseButtonState.Pressed || dragging || active == null)
		{
			return;
		}
		e.Handled = true;
		System.Windows.Point point = new System.Windows.Point(window.Left, window.Top);
		dragging = true;
		try
		{
			window.DragMove();
		}
		finally
		{
			dragging = false;
		}
		if (window.IsVisible)
		{
			System.Windows.Point point2 = new System.Windows.Point(window.Left, window.Top);
			if ((point2 - point).Length > 0.5)
			{
				RememberPosition(point2);
			}
			active?.Touch();
		}
	}

	private void SetLogo()
	{
		try
		{
			BitmapImage bitmapImage = new BitmapImage();
			bitmapImage.BeginInit();
			bitmapImage.UriSource = new Uri("pack://application:,,,/Sideband;component/Assets/arasaka-lockup.png", UriKind.Absolute);
			bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
			bitmapImage.EndInit();
			bitmapImage.Freeze();
			Get<System.Windows.Controls.Image>("Logo").Source = bitmapImage;
		}
		catch (Exception)
		{
			Get<System.Windows.Controls.Image>("Logo").Visibility = Visibility.Collapsed;
		}
	}

	private static ImageSource AppIcon()
	{
		try
		{
			BitmapImage bitmapImage = new BitmapImage();
			bitmapImage.BeginInit();
			bitmapImage.UriSource = new Uri("pack://application:,,,/Sideband;component/Assets/arasaka-mark.png", UriKind.Absolute);
			bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
			bitmapImage.EndInit();
			bitmapImage.Freeze();
			return bitmapImage;
		}
		catch (Exception)
		{
			return null;
		}
	}

	private static string ChannelCode(string key)
	{
		uint num = 2166136261u;
		foreach (char c in key)
		{
			num ^= c;
			num *= 16777619;
		}
		return (num & 0xFFFF).ToString("X4", CultureInfo.InvariantCulture);
	}

	private void UpdateHud()
	{
		if (window == null || hudLine == null)
		{
			return;
		}
		string text;
		string text2;
		System.Windows.Media.Brush brush;
		if (paused)
		{
			text = "PAUSED";
			text2 = "PAUSE";
			brush = Color("#8A6A70");
		}
		else if (active != null && active.Demo)
		{
			text = "SIMULATION";
			text2 = "SIM";
			brush = Color("#FF2A3C");
		}
		else if (useBridge)
		{
			text = "ONEBOT LINK";
			text2 = "NET";
			brush = Color("#4FD07A");
		}
		else
		{
			text = "UIA LINK";
			text2 = "UIA";
			brush = Color("#E8A33D");
		}
		Text("HudMode").Text = text2;
		if (statusDot != null)
		{
			statusDot.Fill = brush;
		}
		int num = sessions.Values.Sum((Session x) => x.Pending);
		string key = active?.Row.Key ?? "arasaka";
		string text3 = $"> MESSAGES // {text} · RX {rxCount:0000} · TX {txCount:0000} · UN {num:00} · CH {ChannelCode(key)}";
		if (autoSkipped > 0)
		{
			text3 += " · AUTO!";
		}
		hudLine.Text = text3;
		hudLine.ToolTip = ((autoSkipped > 0) ? $"自动回复跳过 {autoSkipped} 条：UIA 侧边窗不在前台。" : null) ?? ((automationWarning.Length > 0) ? automationWarning : null);
	}

	private void NotifyIncoming(Session s, bool wasFocused)
	{
		if (s == null || s.Demo || wasFocused || !automation.NotificationsEnabled || icon == null)
		{
			return;
		}
		DateTime utcNow = DateTime.UtcNow;
		if ((utcNow - lastNotifyGlobal).TotalSeconds < 8.0 || (lastNotifyKey.TryGetValue(s.Row.Key, out var value) && (utcNow - value).TotalSeconds < 15.0))
		{
			return;
		}
		lastNotifyGlobal = utcNow;
		lastNotifyKey[s.Row.Key] = utcNow;
		if (lastNotifyKey.Count > 64)
		{
			lastNotifyKey.Clear();
		}
		string text = ((s.Lines.Count > 0) ? s.Lines[s.Lines.Count - 1].Text : "") ?? "";
		text = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
		if (text.Length > 70)
		{
			text = text.Substring(0, 70) + "…";
		}
		string tipText = s.Row.Name + " · " + text;
		if (tipText.Length > 200)
		{
			tipText = tipText.Substring(0, 200);
		}
		icon.ShowBalloonTip(4000, "ARASAKA // 新传输", tipText, ToolTipIcon.Info);
	}

	private async void MaybeAutoReply(Session s, bool wasFocused)
	{
		if (s == null || s.Demo || s.Row == null || !automation.AutoReplyEnabled)
		{
			return;
		}
		bool flag = s.Row.Peer <= 0;
		if (flag)
		{
			if (!s.Row.HasBubble || !s.Row.Incoming)
			{
				return;
			}
			if (!wasFocused || !window.IsVisible)
			{
				autoSkipped++;
				UpdateHud();
				return;
			}
		}
		if (s.Row.Group && !automation.AutoReplyGroups)
		{
			return;
		}
		if (s.Busy || sessions.Values.Any((Session x) => x.Busy) || input.IsKeyboardFocused || sessions.Values.Any((Session x) => x.Draft.Trim().Length > 0))
		{
			return;
		}
		string text = ((s.Lines.Count > 0) ? s.Lines[s.Lines.Count - 1].Text : "") ?? "";
		if (AutoReplyEngine.IsImageOrDraft(text))
		{
			return;
		}
		string text2 = s.Row.TailId ?? s.Row.Id;
		string item = s.Row.Key + "/" + text2;
		if (!string.IsNullOrEmpty(text2) && autoSeen.Contains(item))
		{
			return;
		}
		if (!string.IsNullOrEmpty(text2))
		{
			autoSeen.Add(item);
			autoSeenOrder.Enqueue(item);
			while (autoSeenOrder.Count > 512)
			{
				autoSeen.Remove(autoSeenOrder.Dequeue());
			}
		}
		DateTime utcNow = DateTime.UtcNow;
		if ((autoCooldown.TryGetValue(s.Row.Key, out var value) && (utcNow - value).TotalSeconds < (double)automation.CooldownSeconds) || autoSent.Count >= automation.GlobalPerMinute)
		{
			return;
		}
		while (autoSent.Count > 0 && (utcNow - autoSent.Peek()).TotalSeconds > 60.0)
		{
			autoSent.Dequeue();
		}
		if (autoSent.Count >= automation.GlobalPerMinute)
		{
			return;
		}
		AutoReplyRule autoReplyRule = AutoReplyEngine.Match(automation.Rules, text);
		if (autoReplyRule == null)
		{
			return;
		}
		autoCooldown[s.Row.Key] = utcNow;
		if (autoCooldown.Count > 128)
		{
			autoCooldown.Clear();
			autoCooldown[s.Row.Key] = utcNow;
		}
		autoSent.Enqueue(utcNow);
		await AutoReply(s, autoReplyRule.Reply);
	}

	private async Task AutoReply(Session s, string text)
	{
		if (!QQ.ValidText(text) || !sessions.ContainsValue(s) || s.Busy)
		{
			return;
		}
		s.Error = "";
		s.Busy = true;
		if (s == active)
		{
			Select(s);
		}
		else
		{
			Tabs();
		}
		Delivery delivery = await DeliverCore(s, text);
		if (!sessions.ContainsValue(s))
		{
			return;
		}
		if (delivery.BubbleId != null)
		{
			changes.NoteSent(s.Row.Key, delivery.BubbleId);
		}
		s.Complete(text, delivery, auto: true);
		if (Delivered(delivery))
		{
			txCount++;
			GlitchBurst(180);
		}
		else
		{
			s.Error = delivery.Error;
		}
		if (s == active)
		{
			Select(s);
		}
		else
		{
			Tabs();
		}
		UpdateHud();
	}

	private void ShowQuick()
	{
		if (active == null)
		{
			Text("Notice").Text = "先选择一个会话，再使用常用语。";
			Text("Notice").Visibility = Visibility.Visible;
			return;
		}
		if (quickPopup == null)
		{
			BuildQuickPopup();
		}
		RebuildQuickList();
		quickPopup.IsOpen = true;
	}

	private void BuildQuickPopup()
	{
		quickList = new StackPanel();
		Grid head = new Grid
		{
			Margin = new Thickness(10.0, 6.0, 10.0, 6.0)
		};
		head.Children.Add(new TextBlock
		{
			Text = "> QUICK REPLIES // TX",
			FontFamily = DisplayBold,
			FontSize = 9.0,
			Foreground = Color("#FF6A86")
		});
		head.Children.Add(new TextBlock
		{
			Text = "常用语",
			FontSize = 9.0,
			Foreground = Color("#8E6E73"),
			HorizontalAlignment = System.Windows.HorizontalAlignment.Right
		});
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(new Border
		{
			Background = Color("#26FF2B5A"),
			Child = head
		});
		stackPanel.Children.Add(new Border
		{
			Height = 1.0,
			Background = Color("#66FF2B5A")
		});
		stackPanel.Children.Add(new ScrollViewer
		{
			MaxHeight = 280.0,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			Margin = new Thickness(0.0, 4.0, 0.0, 4.0),
			Content = quickList
		});
		stackPanel.Children.Add(new Border
		{
			Height = 1.0,
			Background = Color("#33FF2B5A")
		});
		stackPanel.Children.Add(new TextBlock
		{
			Text = "单击填入 · Ctrl+单击发送",
			FontSize = 9.0,
			Foreground = Color("#A06A76"),
			Margin = new Thickness(10.0, 5.0, 10.0, 6.0)
		});
		Border border = new Border
		{
			Background = new LinearGradientBrush
			{
				StartPoint = new System.Windows.Point(0.0, 0.0),
				EndPoint = new System.Windows.Point(0.0, 1.0),
				GradientStops = new GradientStopCollection
				{
					new GradientStop(((SolidColorBrush)Color("#F70B0306")).Color, 0.0),
					new GradientStop(((SolidColorBrush)Color("#F7050305")).Color, 1.0)
				}
			},
			BorderThickness = new Thickness(0.0)
		};
		border.Child = stackPanel;
		Grid quickHost = new Grid
		{
			Width = 246.0,
			Effect = new DropShadowEffect
			{
				ShadowDepth = 0.0,
				BlurRadius = 18.0,
				Color = System.Windows.Media.Colors.Black,
				Opacity = 0.8
			}
		};
		quickHost.Children.Add(border);
		Canvas quickFrameLayer = new Canvas
		{
			IsHitTestVisible = false
		};
		System.Windows.Shapes.Path quickFrame = new System.Windows.Shapes.Path
		{
			Data = Geometry.Parse("M238.933 0.5L249.5 10.9951V17.0322H238.638V20.7363H249.5V409.5H11.0586L0.5 398.996V382.958H11.3525V379.264H0.5V0.5H238.933Z"),
			Stretch = Stretch.Fill,
			Stroke = Color("#FF2B5A"),
			StrokeThickness = 1.15,
			Margin = new Thickness(0.5),
			IsHitTestVisible = false
		};
		BindingOperations.SetBinding(quickFrame, FrameworkElement.WidthProperty, new System.Windows.Data.Binding("ActualWidth")
		{
			Source = quickHost
		});
		BindingOperations.SetBinding(quickFrame, FrameworkElement.HeightProperty, new System.Windows.Data.Binding("ActualHeight")
		{
			Source = quickHost
		});
		quickFrameLayer.Children.Add(quickFrame);
		quickHost.Children.Add(quickFrameLayer);
		quickPopup = new Popup
		{
			PlacementTarget = Btn("Quick"),
			Placement = PlacementMode.Bottom,
			HorizontalOffset = -218.0,
			VerticalOffset = 4.0,
			StaysOpen = false,
			AllowsTransparency = true,
			PopupAnimation = (SystemParameters.ClientAreaAnimation ? PopupAnimation.Fade : PopupAnimation.None),
			Child = quickHost
		};
	}

	private void RebuildQuickList()
	{
		quickList.Children.Clear();
		int quickIndex = 0;
		foreach (string text in automation.QuickReplies)
		{
			string item = text;
			System.Windows.Controls.Button button = QuickItem(item, quickIndex++);
			button.Click += async delegate
			{
				quickPopup.IsOpen = false;
				if (active == null || active.Busy)
				{
					return;
				}
				FillDraft(item);
				if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
				{
					await Send();
				}
			};
			quickList.Children.Add(button);
		}
		quickList.Children.Add(new Border
		{
			Height = 1.0,
			Background = Color("#55E4002B"),
			Margin = new Thickness(4.0, 5.0, 4.0, 5.0)
		});
		System.Windows.Controls.Button button2 = QuickItem("编辑常用语…");
		button2.Foreground = Color("#C4585F");
		button2.Click += delegate
		{
			quickPopup.IsOpen = false;
			Options();
		};
		quickList.Children.Add(button2);
	}

	private System.Windows.Controls.Button QuickItem(string text, int index = -1)
	{
		StackPanel content = new StackPanel
		{
			Orientation = System.Windows.Controls.Orientation.Horizontal
		};
		content.Children.Add(new TextBlock
		{
			Text = ((index >= 0) ? (index + 1).ToString("00") : "+"),
			FontFamily = DisplayBold,
			FontSize = 9.0,
			Foreground = Color("#FF6A86"),
			Width = 22.0,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 1.0, 0.0, 0.0)
		});
		content.Children.Add(new TextBlock
		{
			Text = text,
			VerticalAlignment = VerticalAlignment.Center,
			TextTrimming = TextTrimming.CharacterEllipsis
		});
		System.Windows.Controls.Button button = new System.Windows.Controls.Button
		{
			Content = content,
			FontSize = 12.5,
			Foreground = Color("#F2EDE9"),
			Padding = new Thickness(10.0, 6.0, 10.0, 6.0),
			HorizontalContentAlignment = System.Windows.HorizontalAlignment.Left,
			Cursor = System.Windows.Input.Cursors.Hand,
			BorderThickness = new Thickness(0.0),
			Background = System.Windows.Media.Brushes.Transparent,
			FocusVisualStyle = null
		};
		ControlTemplate controlTemplate = new ControlTemplate(typeof(System.Windows.Controls.Button));
		FrameworkElementFactory frameworkElementFactory = new FrameworkElementFactory(typeof(Border));
		frameworkElementFactory.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(System.Windows.Controls.Control.BackgroundProperty));
		frameworkElementFactory.SetValue(Border.PaddingProperty, new TemplateBindingExtension(System.Windows.Controls.Control.PaddingProperty));
		FrameworkElementFactory frameworkElementFactory2 = new FrameworkElementFactory(typeof(ContentPresenter));
		frameworkElementFactory2.SetValue(FrameworkElement.HorizontalAlignmentProperty, System.Windows.HorizontalAlignment.Left);
		frameworkElementFactory2.SetValue(System.Windows.Documents.TextElement.ForegroundProperty, new TemplateBindingExtension(System.Windows.Controls.Control.ForegroundProperty));
		frameworkElementFactory.AppendChild(frameworkElementFactory2);
		controlTemplate.VisualTree = frameworkElementFactory;
		Trigger trigger = new Trigger
		{
			Property = System.Windows.Controls.Control.IsMouseOverProperty,
			Value = true
		};
		trigger.Setters.Add(new Setter(System.Windows.Controls.Control.BackgroundProperty, Color("#33FF2B5A")));
		controlTemplate.Triggers.Add(trigger);
		button.Template = controlTemplate;
		return button;
	}

	private void FillDraft(string text)
	{
		if (active == null || active.Busy)
		{
			return;
		}
		if (input.Text != text)
		{
			input.Text = text;
			input.CaretIndex = text.Length;
		}
		input.Focus();
		active.Draft = text;
		active.Touch();
		UpdateHint();
		Btn("Send").IsEnabled = active.CanSubmit;
		Countdown();
	}

	private void GlitchBurst(int milliseconds)
	{
		if (glitchTimer == null || !window.IsVisible || closingMotion || !SystemParameters.ClientAreaAnimation)
		{
			return;
		}
		glitchEnd = DateTime.UtcNow.AddMilliseconds(milliseconds);
		if (!glitchTimer.IsEnabled)
		{
			glitchTimer.Start();
		}
	}

	private void GlitchFrame()
	{
		if (DateTime.UtcNow >= glitchEnd)
		{
			StopGlitch();
			return;
		}
		double actualWidth = surface.ActualWidth;
		if (actualWidth > 0.0)
		{
			header.RenderTransform = new TranslateTransform(glitchRandom.NextDouble() * 4.0 - 2.0, glitchRandom.NextDouble() * 2.0 - 1.0);
			ShowGlitchBar(glitchA, actualWidth, 2.0, "#D9FF2B5A");
			ShowGlitchBar(glitchB, actualWidth, 1.0, "#CC2BFF7A");
		}
	}

	private string Garble(double width, double height)
	{
		const string cells = "01<>/\\[]{}=+*#%$&@;:!?アイウエオカキクケコサシスセソタチツテト▌▍▎█▓▒░";
		int cols = Math.Max(8, (int)(width / 6.2));
		int rows = Math.Max(4, (int)(height / 12.5));
		char[] line = new char[cols];
		StringBuilder builder = new StringBuilder((cols + 1) * rows);
		for (int r = 0; r < rows; r++)
		{
			for (int i = 0; i < cols; i++)
			{
				line[i] = ' ';
			}
			if (glitchRandom.NextDouble() < 0.12)
			{
				for (int i = 0; i < cols; i++)
				{
					line[i] = cells[glitchRandom.Next(cells.Length)];
				}
			}
			else
			{
				int runs = glitchRandom.Next(4);
				for (int k = 0; k < runs; k++)
				{
					int start = glitchRandom.Next(cols);
					int length = 4 + glitchRandom.Next(26);
					for (int i = start; i < Math.Min(cols, start + length); i++)
					{
						line[i] = cells[glitchRandom.Next(cells.Length)];
					}
				}
				for (int i = 0; i < cols; i++)
				{
					if (glitchRandom.NextDouble() < 0.06)
					{
						line[i] = cells[glitchRandom.Next(cells.Length)];
					}
				}
			}
			builder.Append(line);
			if (r < rows - 1)
			{
				builder.Append('\n');
			}
		}
		return builder.ToString();
	}

	private void ShowGlitchBar(System.Windows.Shapes.Rectangle bar, double width, double height, string hex)
	{
		bar.Fill = Color(hex);
		bar.Height = height;
		bar.Width = 26.0 + glitchRandom.NextDouble() * Math.Min(240.0, width * 0.7);
		Canvas.SetLeft(bar, glitchRandom.NextDouble() * Math.Max(0.0, width - bar.Width));
		Canvas.SetTop(bar, glitchRandom.NextDouble() * Math.Max(1.0, surface.ActualHeight - height));
		bar.Opacity = 0.5 + glitchRandom.NextDouble() * 0.5;
		bar.Visibility = Visibility.Visible;
	}

	private void StopGlitch()
	{
		glitchTimer?.Stop();
		if (header != null)
		{
			header.RenderTransform = Transform.Identity;
		}
		if (glitchA != null)
		{
			glitchA.Visibility = Visibility.Collapsed;
		}
		if (glitchB != null)
		{
			glitchB.Visibility = Visibility.Collapsed;
		}
	}

	private void InitSignals()
	{
		signalTimer.Tick += delegate
		{
			SignalFrame(signalWatch.Elapsed.TotalSeconds);
		};
		SystemParameters.StaticPropertyChanged += delegate(object s, PropertyChangedEventArgs e)
		{
			if (e.PropertyName == "ClientAreaAnimation")
			{
				window.Dispatcher.BeginInvoke(new Action(UpdateSignals));
			}
		};
	}

	private void UpdateSignals()
	{
		if (window.IsVisible && !closingMotion && SystemParameters.ClientAreaAnimation)
		{
			if (!signalTimer.IsEnabled)
			{
				signalWatch.Restart();
				SignalFrame(0.0);
				signalTimer.Start();
			}
		}
		else
		{
			signalTimer.Stop();
			signalWatch.Reset();
			if (!closingMotion)
			{
				SignalFrame(0.0);
			}
		}
	}

	private void SignalFrame(double seconds)
	{
		messageMotion.Frame(seconds);
		replyMotion.Frame(seconds);
		if (statusDot != null)
		{
			statusDot.Opacity = 0.45 + 0.55 * (0.5 + 0.5 * Math.Sin(seconds * 2.4));
		}
	}
}
