using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.Windows.Shapes.Path;

// ============================================================================
// 文件：Pet.cs —— 桌宠 Capri（魔蝎/摩羯）
// 【美术/角色形象改这里】
//   1. 立绘文件位于 src/Assets/：capri-official.png（待机原图）、capri-happy.png（开心）、
//      capri-glitch.png（入侵）、capri-alert.png（警戒）、capri-sleep.png（休眠）
//      统一为 250x410 透明 PNG，修改后加到 Sideband.csproj 的 <Resource Include="Assets\..."/>。
//   2. 程序内映射：LoadSprites()（PetState -> PNG 文件名）；新增状态需同步改枚举 PetState、
//      StateCode()、StateName()、LoadSprites()、Frame() 内的动画参数。
//   3. 自动生成脚本：tools/make_capri_states.py（从官网原图生成四张状态贴图，可调眼/嘴/光效坐标）。
// 【UI/交互改这里】
//   BuildVisual()   立绘尺寸(144x236.16)、气泡、Zzz、故障条布局
//   BuildWindow()   窗口 196x300、拖动/单击/双击/右键交互
//   BuildMenu()     右键菜单项（对话、角色档案、互动、隐藏、设置）
//   Say()/React()/DoubleReact()/Alert()/AiReply()/Frame()  台词与状态动画
// 【运维注意】PetFile 位置 %LOCALAPPDATA%\QQ-Sideband\pet.txt；菜单高度变化时同步改 OpenMenu 的 menuHeight。
// ============================================================================
namespace Sideband;

internal sealed class DesktopPet : IDisposable
{
	private enum PetState
	{
		Idle,
		Happy,
		Hack,
		Sleep,
		Alert
	}

	private static readonly string PetFile = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QQ-Sideband", "pet.txt");

	private const string CardFrameData = "M238.933 0.5L249.5 10.9951V17.0322H238.638V20.7363H249.5V409.5H11.0586L0.5 398.996V382.958H11.3525V379.264H0.5V0.5H238.933Z";

	private static readonly string[] ClickLines = new string[8]
	{
		"hahaha，别老是“你”啊“你”的！",
		"我可是荒坂“摩羯宫”计划出来的，怕不怕？",
		"灵魂杀手都拿我没办法，你戳我干嘛？",
		"盯——你的终端防火墙，三秒就破。",
		"喂，D，别发呆啦。",
		"义体信号不错嘛，借我连一下？",
		"嗞——刚才是不是电流不稳？",
		"再戳，我可要接管你的终端了。"
	};

	private static readonly string[] DoubleLines = new string[4]
	{
		"hahaha！抓到你了！",
		"警告：魔蝎正在重写你的桌面……骗你的。",
		"这就是荒坂“摩羯宫”的入侵权限——帅吧？",
		"咔嚓——数据复制完成。"
	};

	private static readonly string[] IdleLines = new string[5]
	{
		"……好无聊，来点什么吧。",
		"嗞嗞……监听中。",
		"D——你在吗？",
		"嘿嘿，桌面挺干净的嘛。",
		"没有宿主的意识体，可是会寂寞的哦。"
	};

	private static readonly string[] SleepLines = new string[4]
	{
		"Zzz……别吵，我在缓存数据。",
		"呼……梦里也在入侵荒坂。",
		"……数据流好暖和……Zzz",
		"休眠模式……有事戳我。"
	};

	private static readonly string[] AlertLines = new string[4]
	{
		"新传输！{0} 发来消息了，D。",
		"喂，{0} 在找你，别装死啊。",
		"滴——{0} 的信号接进来了。",
		"嗞，{0} 找你。要我帮你回吗？"
	};

	private const string Pink = "#FF2B5A";

	private const string Green = "#2BFF7A";

	private readonly Window window = new Window();

	private readonly Canvas root = new Canvas();

	private readonly Image sprite = new Image();

	private readonly Grid bubbleRoot = new Grid();

	private readonly Border bubble = new Border();

	private readonly TextBlock bubbleState = new TextBlock();

	private readonly TextBlock bubbleText = new TextBlock();

	private readonly TextBlock menuState = new TextBlock();

	private readonly Ellipse shadow = new Ellipse();

	private readonly TextBlock[] zzz = new TextBlock[3];

	private readonly Dictionary<PetState, BitmapImage> sprites = new Dictionary<PetState, BitmapImage>();

	private readonly TranslateTransform bob = new TranslateTransform();

	private readonly TranslateTransform jolt = new TranslateTransform();

	private readonly RotateTransform sway = new RotateTransform(0.0);

	private readonly ScaleTransform breath = new ScaleTransform(1.0, 1.0);

	private readonly System.Windows.Shapes.Rectangle glitchA = new System.Windows.Shapes.Rectangle
	{
		Visibility = Visibility.Collapsed,
		IsHitTestVisible = false
	};

	private readonly System.Windows.Shapes.Rectangle glitchB = new System.Windows.Shapes.Rectangle
	{
		Visibility = Visibility.Collapsed,
		IsHitTestVisible = false
	};

	private readonly Popup menu = new Popup
	{
		AllowsTransparency = true,
		StaysOpen = false,
		Placement = PlacementMode.Relative,
		PopupAnimation = PopupAnimation.None
	};

	private readonly DispatcherTimer frame = new DispatcherTimer(DispatcherPriority.Render)
	{
		Interval = TimeSpan.FromMilliseconds(33.0)
	};

	private readonly DispatcherTimer speech = new DispatcherTimer
	{
		Interval = TimeSpan.FromMilliseconds(2600.0)
	};

	private readonly System.Diagnostics.Stopwatch watch = new System.Diagnostics.Stopwatch();

	private readonly Random random = new Random();

	private readonly Action onOpenSettings;

	private readonly Action onHide;

	private PetState state = PetState.Idle;

	private double stateUntil;

	private double nextIdle = 30.0;

	private double nextSleepAt = 45.0;

	private double jumpVelocity;

	private double jumpHeight;

	private double glitchLeft;

	private double spinLeft;

	private const double SpinTotal = 0.55;

	private bool disposed;

	public DesktopPet(Action onOpenSettings, Action onHide)
	{
		this.onOpenSettings = onOpenSettings;
		this.onHide = onHide;
		BuildVisual();
		BuildWindow();
		RestorePosition();
		SetState(PetState.Idle);
		speech.Tick += delegate
		{
			speech.Stop();
			bubbleRoot.Visibility = Visibility.Collapsed;
			double now = watch.Elapsed.TotalSeconds;
			nextIdle = now + ((state == PetState.Sleep) ? (55.0 + random.NextDouble() * 40.0) : (50.0 + random.NextDouble() * 45.0));
		};
		frame.Tick += delegate
		{
			if (!disposed)
			{
				Frame(watch.Elapsed.TotalSeconds);
			}
		};
	}

	private static SolidColorBrush Paint(string hex)
	{
		return (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
	}

	private static FontFamily LoadDisplayFont(string family, string fallback)
	{
		try
		{
			return new FontFamily(new Uri("pack://application:,,,/Sideband;component/Assets/Fonts/"), "./#" + family);
		}
		catch (Exception)
		{
			return new FontFamily(fallback);
		}
	}

	private static string StateCode(PetState s)
	{
		return s switch
		{
			PetState.Happy => "SMILE",
			PetState.Hack => "HACK",
			PetState.Sleep => "SLEEP",
			PetState.Alert => "ALERT",
			_ => "IDLE",
		};
	}

	private static string StateName(PetState s)
	{
		return s switch
		{
			PetState.Happy => "开心",
			PetState.Hack => "入侵",
			PetState.Sleep => "休眠",
			PetState.Alert => "警戒",
			_ => "待机",
		};
	}

	private static BitmapImage LoadBitmap(string file)
	{
		try
		{
			BitmapImage bitmapImage = new BitmapImage();
			bitmapImage.BeginInit();
			bitmapImage.UriSource = new Uri("pack://application:,,,/Sideband;component/Assets/" + file, UriKind.Absolute);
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

	// 【美术改贴图映射】PetState -> Assets 下 PNG 文件（250x410 透明图，需在 Sideband.csproj 中列为 Resource）
	private void LoadSprites()
	{
		sprites[PetState.Idle] = LoadBitmap("capri-official.png");
		sprites[PetState.Happy] = LoadBitmap("capri-happy.png");
		sprites[PetState.Hack] = LoadBitmap("capri-glitch.png");
		sprites[PetState.Sleep] = LoadBitmap("capri-sleep.png");
		sprites[PetState.Alert] = LoadBitmap("capri-alert.png");
	}

	private void SetState(PetState next)
	{
		state = next;
		if (sprites.TryGetValue(next, out BitmapImage bitmap) && bitmap != null)
		{
			sprite.Source = bitmap;
		}
		string code = StateCode(next);
		bubbleState.Text = "/ " + code;
		bubbleState.Foreground = Paint((next == PetState.Alert) ? Green : Pink);
		menuState.Text = "CAPRI // " + code + " · " + StateName(next);
		shadow.Opacity = (next == PetState.Sleep) ? 0.55 : 0.95;
		if (next != PetState.Sleep)
		{
			for (int i = 0; i < zzz.Length; i++)
			{
				zzz[i].Visibility = Visibility.Collapsed;
			}
		}
	}

	// 【角色形象/桌宠 UI】构建桌宠视觉树：根 Canvas 196x300、立绘 Image 144x236.16、气泡、阴影、Zzz、故障条
	private void BuildVisual()
	{
		FontFamily tagFont = LoadDisplayFont("Blender Pro Bold", "Bahnschrift");
		LoadSprites();

		// 气泡：使用官网角色卡同款切角边框
		StackPanel bubblePanel = new StackPanel
		{
			Margin = new Thickness(11.0, 8.0, 11.0, 8.0)
		};
		Grid bubbleHeader = new Grid();
		bubbleHeader.ColumnDefinitions.Add(new ColumnDefinition());
		bubbleHeader.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		bubbleHeader.Children.Add(new TextBlock
		{
			Text = "CAPRI // カプリ",
			FontFamily = new FontFamily("Bahnschrift, Microsoft YaHei UI"),
			FontSize = 8.5,
			FontWeight = FontWeights.Bold,
			Foreground = Paint(Green),
			VerticalAlignment = VerticalAlignment.Center
		});
		bubbleState.Text = "/ IDLE";
		bubbleState.FontFamily = tagFont;
		bubbleState.FontSize = 8.5;
		bubbleState.Foreground = Paint(Pink);
		bubbleState.VerticalAlignment = VerticalAlignment.Center;
		bubbleState.HorizontalAlignment = System.Windows.HorizontalAlignment.Right;
		Grid.SetColumn(bubbleState, 1);
		bubbleHeader.Children.Add(bubbleState);
		bubblePanel.Children.Add(bubbleHeader);
		bubblePanel.Children.Add(new Border
		{
			Height = 1.0,
			Background = Paint("#66FF2B5A"),
			Margin = new Thickness(0.0, 4.0, 0.0, 5.0)
		});
		bubbleText.TextWrapping = TextWrapping.Wrap;
		bubbleText.TextAlignment = TextAlignment.Left;
		bubbleText.Foreground = Paint("#FFE6EC");
		bubbleText.FontSize = 12.5;
		bubbleText.LineHeight = 17.5;
		bubbleText.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
		bubbleText.FontFamily = new FontFamily("Bahnschrift, Microsoft YaHei UI");
		bubblePanel.Children.Add(bubbleText);
		bubblePanel.Children.Add(new TextBlock
		{
			Text = "ENGRAM ID // CAPRI · ERROR NO DATA",
			FontFamily = tagFont,
			FontSize = 7.0,
			Foreground = Paint("#B0626E"),
			Margin = new Thickness(0.0, 5.0, 0.0, 0.0)
		});
		bubble.Background = Paint("#F50C0509");
		bubble.BorderThickness = new Thickness(0.0);
		bubble.Child = bubblePanel;
		bubbleRoot.Width = 196.0;
		bubbleRoot.Children.Add(bubble);
		Canvas bubbleFrameLayer = new Canvas
		{
			IsHitTestVisible = false
		};
		Path bubbleFrame = new Path
		{
			Data = Geometry.Parse(CardFrameData),
			Stretch = Stretch.Fill,
			Stroke = Paint("#E6FF2B5A"),
			StrokeThickness = 1.15,
			Margin = new Thickness(0.5),
			IsHitTestVisible = false
		};
		BindingOperations.SetBinding(bubbleFrame, FrameworkElement.WidthProperty, new Binding("ActualWidth")
		{
			Source = bubbleRoot
		});
		BindingOperations.SetBinding(bubbleFrame, FrameworkElement.HeightProperty, new Binding("ActualHeight")
		{
			Source = bubbleRoot
		});
		bubbleFrameLayer.Children.Add(bubbleFrame);
		bubbleRoot.Children.Add(bubbleFrameLayer);
		bubbleRoot.Visibility = Visibility.Collapsed;
		Canvas.SetLeft(bubbleRoot, 0.0);
		Canvas.SetTop(bubbleRoot, 2.0);

		shadow.Width = 62.0;
		shadow.Height = 9.0;
		shadow.Fill = Paint("#77000000");
		Canvas.SetLeft(shadow, 67.0);
		Canvas.SetTop(shadow, 288.0);
		root.Children.Add(shadow);

		// 官网角色立绘 1:1 原图（cyberpunk.net · Cyberpunk: Edgerunners 2 · CAPRI）
		sprite.Width = 144.0;
		sprite.Height = 236.16;
		sprite.Stretch = Stretch.Uniform;
		sprite.RenderTransformOrigin = new System.Windows.Point(0.5, 0.55);
		RenderOptions.SetBitmapScalingMode(sprite, BitmapScalingMode.HighQuality);
		TransformGroup transformGroup = new TransformGroup();
		transformGroup.Children.Add(sway);
		transformGroup.Children.Add(breath);
		transformGroup.Children.Add(jolt);
		transformGroup.Children.Add(bob);
		sprite.RenderTransform = transformGroup;
		Canvas.SetLeft(sprite, 26.0);
		Canvas.SetTop(sprite, 60.0);
		root.Children.Add(sprite);

		glitchA.Fill = Paint("#D9FF2B5A");
		glitchB.Fill = Paint("#C42BFF7A");
		root.Children.Add(glitchA);
		root.Children.Add(glitchB);

		// 休眠 Zzz
		string[] zColors = new string[3] { Green, "#C8FF7A90", "#9FFFC8" };
		double[] zSizes = new double[3] { 12.0, 16.0, 10.0 };
		for (int i = 0; i < zzz.Length; i++)
		{
			zzz[i] = new TextBlock
			{
				Text = (i == 1) ? "Z" : "z",
				FontFamily = tagFont,
				FontSize = zSizes[i],
				FontWeight = FontWeights.Bold,
				Foreground = Paint(zColors[i]),
				Visibility = Visibility.Collapsed,
				IsHitTestVisible = false
			};
			root.Children.Add(zzz[i]);
		}

		// 气泡置于最上层，避免被立绘遮挡
		root.Children.Add(bubbleRoot);
	}

	private void AddMenuItem(StackPanel panel, string header, Action action)
	{
		TextBlock label = new TextBlock
		{
			Text = header,
			Foreground = Paint("#FFE6EC"),
			FontSize = 12.5,
			FontFamily = new FontFamily("Bahnschrift, Microsoft YaHei UI")
		};
		Border row = new Border
		{
			Background = System.Windows.Media.Brushes.Transparent,
			Padding = new Thickness(12.0, 7.0, 16.0, 7.0),
			Cursor = Cursors.Hand,
			Child = label
		};
		row.MouseEnter += delegate
		{
			row.Background = Paint("#33FF2B5A");
			label.Foreground = Paint(Pink);
		};
		row.MouseLeave += delegate
		{
			row.Background = System.Windows.Media.Brushes.Transparent;
			label.Foreground = Paint("#FFE6EC");
		};
		row.MouseLeftButtonUp += delegate
		{
			menu.IsOpen = false;
			action?.Invoke();
		};
		panel.Children.Add(row);
	}

	// 【桌宠右键菜单】增删菜单项在此；高度改动请同步 OpenMenu() 里的 menuHeight
	private void BuildMenu()
	{
		StackPanel panel = new StackPanel();
		menuState.Text = "CAPRI // IDLE · 待机";
		menuState.FontFamily = LoadDisplayFont("Blender Pro Bold", "Bahnschrift");
		menuState.FontSize = 8.5;
		menuState.Foreground = Paint(Green);
		menuState.Margin = new Thickness(12.0, 8.0, 16.0, 3.0);
		panel.Children.Add(menuState);
		panel.Children.Add(new Border
		{
			Height = 1.0,
			Background = Paint("#55FF2B5A"),
			Margin = new Thickness(10.0, 2.0, 10.0, 4.0)
		});
		AddMenuItem(panel, "和摩羯对话 · Claude / DeepSeek", delegate
		{
			CapriChatWindow.Show(this);
		});
		AddMenuItem(panel, "摩羯角色档案", CapriProfileWindow.Show);
		AddMenuItem(panel, "互动一下", React);
		AddMenuItem(panel, "隐藏桌宠（设置里可恢复）", onHide);
		AddMenuItem(panel, "打开荒坂终端设置", onOpenSettings);
		Grid frameHost = new Grid
		{
			Background = Paint("#F40A000A"),
			MinWidth = 212.0
		};
		frameHost.Children.Add(new Border
		{
			Padding = new Thickness(3.0),
			Child = panel
		});
		Canvas menuFrameLayer = new Canvas
		{
			IsHitTestVisible = false
		};
		Path menuFrame = new Path
		{
			Data = Geometry.Parse(CardFrameData),
			Stretch = Stretch.Fill,
			Stroke = Paint(Pink),
			StrokeThickness = 1.0,
			Margin = new Thickness(0.5),
			IsHitTestVisible = false
		};
		BindingOperations.SetBinding(menuFrame, FrameworkElement.WidthProperty, new Binding("ActualWidth")
		{
			Source = frameHost
		});
		BindingOperations.SetBinding(menuFrame, FrameworkElement.HeightProperty, new Binding("ActualHeight")
		{
			Source = frameHost
		});
		menuFrameLayer.Children.Add(menuFrame);
		frameHost.Children.Add(menuFrameLayer);
		RenderOptions.SetBitmapScalingMode(frameHost, BitmapScalingMode.NearestNeighbor);
		menu.Child = frameHost;
		menu.PlacementTarget = window;
	}

	private void OpenMenu(double x, double y)
	{
		Rect workArea = SystemParameters.WorkArea;
		const double menuWidth = 222.0;
		const double menuHeight = 204.0;
		double left = window.Left + x;
		double top = window.Top + y;
		if (left + menuWidth > workArea.Right)
		{
			left -= menuWidth;
		}
		if (top + menuHeight > workArea.Bottom)
		{
			top -= menuHeight;
		}
		left = Math.Max(workArea.Left, left);
		top = Math.Max(workArea.Top, top);
		menu.HorizontalOffset = left - window.Left;
		menu.VerticalOffset = top - window.Top;
		menu.IsOpen = true;
	}

	private void BuildWindow()
	{
		window.Width = 196.0;
		window.Height = 300.0;
		window.WindowStyle = WindowStyle.None;
		window.AllowsTransparency = true;
		window.Background = System.Windows.Media.Brushes.Transparent;
		window.Topmost = true;
		window.ShowInTaskbar = false;
		window.ShowActivated = false;
		window.ResizeMode = ResizeMode.NoResize;
		window.Title = "魔蝎 Capri";
		window.Content = root;
		window.ToolTip = "魔蝎 Capri · 荒坂“摩羯宫”计划意识体 · 单击开心互动 · 双击入侵 · 收到消息会警戒 · 久无操作会休眠 · 拖动移动 · 右键菜单";
		window.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
		{
			menu.IsOpen = false;
			if (e.ClickCount >= 2)
			{
				e.Handled = true;
				DoubleReact();
				return;
			}
			System.Windows.Point point = new System.Windows.Point(window.Left, window.Top);
			try
			{
				window.DragMove();
			}
			catch (InvalidOperationException)
			{
			}
			System.Windows.Point point2 = new System.Windows.Point(window.Left, window.Top);
			if ((point2 - point).Length > 0.5)
			{
				Clamp();
				SavePosition();
				TouchActivity();
			}
			else
			{
				React();
			}
			e.Handled = true;
		};
		BuildMenu();
		window.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e)
		{
			e.Handled = true;
			System.Windows.Point position = e.GetPosition(window);
			OpenMenu(position.X, position.Y);
		};
	}

	private void RestorePosition()
	{
		Rect workArea = SystemParameters.WorkArea;
		window.Left = workArea.Right - window.Width - 26.0;
		window.Top = workArea.Bottom - window.Height;
		try
		{
			if (File.Exists(PetFile))
			{
				string[] array = File.ReadAllText(PetFile, System.Text.Encoding.UTF8).Split(',');
				if (array.Length == 2 && double.TryParse(array[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var result) && double.TryParse(array[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var result2))
				{
					window.Left = result;
					window.Top = result2;
				}
			}
		}
		catch (Exception)
		{
		}
		Clamp();
	}

	private void Clamp()
	{
		Rect workArea = SystemParameters.WorkArea;
		window.Left = Math.Max(workArea.Left, Math.Min(window.Left, workArea.Right - window.Width));
		window.Top = Math.Max(workArea.Top, Math.Min(window.Top, workArea.Bottom - window.Height));
	}

	private void SavePosition()
	{
		try
		{
			Directory.CreateDirectory(System.IO.Path.GetDirectoryName(PetFile));
			File.WriteAllText(PetFile, $"{Math.Round(window.Left)},{Math.Round(window.Top)}");
		}
		catch (Exception)
		{
		}
	}

	public void Show()
	{
		if (disposed)
		{
			return;
		}
		window.Show();
		watch.Restart();
		nextIdle = 26.0 + random.NextDouble() * 18.0;
		nextSleepAt = 42.0 + random.NextDouble() * 25.0;
		SetState(PetState.Idle);
		if (!frame.IsEnabled)
		{
			frame.Start();
		}
	}

	private void Say(string text)
	{
		bubbleText.Text = text;
		bubbleRoot.Visibility = Visibility.Visible;
		speech.Stop();
		speech.Start();
	}

	private void TouchActivity()
	{
		double t = watch.Elapsed.TotalSeconds;
		nextSleepAt = t + 45.0 + random.NextDouble() * 35.0;
		if (state == PetState.Sleep)
		{
			SetState(PetState.Idle);
		}
	}

	private void React()
	{
		double t = watch.Elapsed.TotalSeconds;
		TouchActivity();
		SetState(PetState.Happy);
		stateUntil = t + 2.3;
		if (jumpVelocity == 0.0 && jumpHeight == 0.0)
		{
			jumpVelocity = -7.5;
		}
		Say(ClickLines[random.Next(ClickLines.Length)]);
	}

	private void DoubleReact()
	{
		double t = watch.Elapsed.TotalSeconds;
		TouchActivity();
		SetState(PetState.Hack);
		stateUntil = t + 2.6;
		jumpVelocity = -9.5;
		spinLeft = SpinTotal;
		glitchLeft = 0.28;
		Say(DoubleLines[random.Next(DoubleLines.Length)]);
	}

	public void AiReply(string text)
	{
		if (disposed)
		{
			return;
		}
		if (!window.Dispatcher.CheckAccess())
		{
			window.Dispatcher.BeginInvoke(new Action(delegate
			{
				AiReply(text);
			}));
			return;
		}
		string line = (text ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
		if (line.Length > 72)
		{
			line = line.Substring(0, 71) + "…";
		}
		double t = watch.Elapsed.TotalSeconds;
		TouchActivity();
		SetState(PetState.Happy);
		stateUntil = t + 3.2;
		if (jumpVelocity == 0.0 && jumpHeight == 0.0)
		{
			jumpVelocity = -5.8;
		}
		Say(line);
	}

	public void Alert(string sender)
	{
		if (disposed)
		{
			return;
		}
		if (!window.Dispatcher.CheckAccess())
		{
			window.Dispatcher.BeginInvoke(new Action(delegate
			{
				Alert(sender);
			}));
			return;
		}
		double t = watch.Elapsed.TotalSeconds;
		TouchActivity();
		SetState(PetState.Alert);
		stateUntil = t + 2.5;
		if (jumpVelocity == 0.0 && jumpHeight == 0.0)
		{
			jumpVelocity = -4.2;
		}
		string who = string.IsNullOrWhiteSpace(sender) ? "有人" : sender.Trim();
		if (who.Length > 10)
		{
			who = who.Substring(0, 10) + "…";
		}
		Say(string.Format(CultureInfo.InvariantCulture, AlertLines[random.Next(AlertLines.Length)], who));
	}

	// 【桌宠逐帧动画】33ms 定时器调用：状态过期、休眠计时、跳跃、旋转、呼吸、摇摆、故障条
	private void Frame(double t)
	{
		bool anim = SystemParameters.ClientAreaAnimation;
		if ((state == PetState.Happy || state == PetState.Hack || state == PetState.Alert) && t >= stateUntil)
		{
			SetState(PetState.Idle);
		}
		if (state == PetState.Idle && t >= nextSleepAt && bubbleRoot.Visibility != Visibility.Visible)
		{
			SetState(PetState.Sleep);
			nextIdle = t + 12.0 + random.NextDouble() * 14.0;
		}
		if (jumpHeight < 0.0 || jumpVelocity != 0.0)
		{
			if (anim)
			{
				jumpVelocity += 0.8;
				jumpHeight += jumpVelocity;
				if (jumpHeight >= 0.0)
				{
					jumpHeight = 0.0;
					jumpVelocity = 0.0;
				}
			}
			else
			{
				jumpHeight = 0.0;
				jumpVelocity = 0.0;
			}
		}
		double spinAngle = 0.0;
		if (spinLeft > 0.0)
		{
			spinLeft = (anim ? Math.Max(0.0, spinLeft - 0.033) : 0.0);
			double num3 = 1.0 - spinLeft / SpinTotal;
			spinAngle = 360.0 * (num3 * num3 * (3.0 - 2.0 * num3));
		}
		double bobY = 0.0;
		double swayAngle = spinAngle;
		double scale = 1.0;
		double opacity = 1.0;
		if (anim)
		{
			switch (state)
			{
			case PetState.Happy:
				bobY = Math.Sin(t * 4.6) * 4.2;
				swayAngle += Math.Sin(t * 4.4) * 3.2;
				scale = 1.0 + 0.02 * Math.Sin(t * 5.2);
				opacity = 1.0;
				break;
			case PetState.Hack:
				bobY = Math.Sin(t * 2.1) * 3.0;
				swayAngle += Math.Sin(t * 1.35) * 2.2;
				scale = 1.0 + 0.014 * Math.Sin(t * 3.1);
				opacity = 0.8 + 0.2 * Math.Abs(Math.Sin(t * 17.0) * Math.Sin(t * 5.3));
				break;
			case PetState.Sleep:
				bobY = Math.Sin(t * 1.05) * 1.6;
				swayAngle += Math.Sin(t * 0.8) * 1.0;
				scale = 1.0 + 0.02 * Math.Sin(t * 1.4);
				opacity = 0.66 + 0.1 * (0.5 + 0.5 * Math.Sin(t * 1.1));
				break;
			case PetState.Alert:
				bobY = Math.Sin(t * 5.2) * 2.4;
				swayAngle += Math.Sin(t * 6.2) * 1.8;
				scale = 1.0 + 0.02 * Math.Sin(t * 6.0);
				opacity = 1.0;
				break;
			default:
				bobY = Math.Sin(t * 2.1) * 3.0;
				swayAngle += Math.Sin(t * 1.35) * 2.2;
				scale = 1.0 + 0.014 * Math.Sin(t * 3.1);
				opacity = 0.93 + 0.07 * (0.5 + 0.5 * Math.Sin(t * 6.7) * Math.Sin(t * 2.9));
				break;
			}
		}
		else if (state == PetState.Sleep)
		{
			opacity = 0.78;
		}
		bob.Y = bobY + jumpHeight;
		sway.Angle = swayAngle;
		breath.ScaleX = scale;
		breath.ScaleY = scale;
		sprite.Opacity = opacity;

		bool bars = glitchLeft > 0.0 || state == PetState.Hack;
		if (bars)
		{
			if (glitchLeft > 0.0)
			{
				glitchLeft -= 0.033;
			}
			double range = (glitchLeft > 0.0) ? 5.0 : 2.2;
			jolt.X = (anim ? (random.NextDouble() * 2.0 - 1.0) * range : 0.0);
			glitchA.Visibility = Visibility.Visible;
			glitchB.Visibility = Visibility.Visible;
			glitchA.Width = 50.0 + random.NextDouble() * 100.0;
			glitchA.Height = 2.0 + random.NextDouble() * 5.0;
			Canvas.SetLeft(glitchA, 20.0 + random.NextDouble() * 100.0);
			Canvas.SetTop(glitchA, 80.0 + random.NextDouble() * 190.0);
			glitchB.Width = 40.0 + random.NextDouble() * 110.0;
			glitchB.Height = 1.0 + random.NextDouble() * 3.0;
			Canvas.SetLeft(glitchB, 10.0 + random.NextDouble() * 110.0);
			Canvas.SetTop(glitchB, 80.0 + random.NextDouble() * 190.0);
		}
		else if (state == PetState.Alert && anim)
		{
			jolt.X = random.NextDouble() * 1.4 - 0.7;
			glitchA.Visibility = Visibility.Collapsed;
			glitchB.Visibility = Visibility.Collapsed;
		}
		else if (glitchA.Visibility != Visibility.Collapsed || jolt.X != 0.0)
		{
			jolt.X = 0.0;
			glitchA.Visibility = Visibility.Collapsed;
			glitchB.Visibility = Visibility.Collapsed;
		}

		for (int i = 0; i < zzz.Length; i++)
		{
			if (state == PetState.Sleep)
			{
				zzz[i].Visibility = Visibility.Visible;
				if (anim)
				{
					double phase = (t * 0.26 + i * 0.33) % 1.0;
					Canvas.SetLeft(zzz[i], 142.0 + i * 12.0 + Math.Sin(t * 1.2 + i * 1.7) * 3.0);
					Canvas.SetTop(zzz[i], 100.0 - phase * 44.0 + i * 5.0);
					zzz[i].Opacity = Math.Sin(phase * Math.PI) * 0.92;
				}
				else
				{
					Canvas.SetLeft(zzz[i], 144.0 + i * 11.0);
					Canvas.SetTop(zzz[i], 96.0 - i * 12.0);
					zzz[i].Opacity = 0.85;
				}
			}
			else if (zzz[i].Visibility != Visibility.Collapsed)
			{
				zzz[i].Visibility = Visibility.Collapsed;
			}
		}

		if (t >= nextIdle && bubbleRoot.Visibility != Visibility.Visible)
		{
			if (state == PetState.Sleep)
			{
				nextIdle = t + 60.0 + random.NextDouble() * 45.0;
				Say(SleepLines[random.Next(SleepLines.Length)]);
			}
			else if (state == PetState.Idle)
			{
				nextIdle = t + 50.0 + random.NextDouble() * 45.0;
				Say(IdleLines[random.Next(IdleLines.Length)]);
			}
			else
			{
				nextIdle = t + 10.0;
			}
		}
	}

	public void Dispose()
	{
		if (!disposed)
		{
			disposed = true;
			frame.Stop();
			speech.Stop();
			menu.IsOpen = false;
			try
			{
				window.Close();
			}
			catch (Exception)
			{
			}
		}
	}
}
