using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

// ============================================================================
// 文件：CapriChat.cs —— 摩羯对话窗口 + 角色档案窗口 + 独立窗口主题
//   CapriTheme           新窗口专用资源字典（TextBox / ScrollBar / 按钮样式、色值工具 B()）
//   CapriWindowChrome    无边框窗口外壳：外发光描边 GlowBack、主边框 MainFrame、警示条 HazardLine、
//                        标题栏 BuildHeader（可拖动）、分节标题 SectionBar
//   CapriChatWindow      对话窗口（430x570）：消息气泡、输入框、Enter 发送、状态栏（RefreshStatus）
//                        Send() 按 AiSettings.UseClaude 分流 ClaudeCodeClient / DeepSeekClient
//   CapriProfileWindow   角色档案窗口（470x660）：官方角色卡、基础档案、剧集资料、状态贴图说明、AI 接入状态
// 【美术改窗口外观】标题/配色/卡片在 CapriTheme 的 XAML 与 CapriWindowChrome；角色档案文案在 Show() 内。
// 【注意】窗口需设置 window.Resources = CapriTheme.Resources，隐式 TextBox/ScrollBar 样式才会生效。
// ============================================================================
namespace Sideband;

internal static class CapriTheme
{
	private static ResourceDictionary resources;

	public static readonly FontFamily Body = new FontFamily("Microsoft YaHei UI");

	public static readonly FontFamily Head = new FontFamily("Bahnschrift, Microsoft YaHei UI");

	public static Brush B(string hex)
	{
		SolidColorBrush solidColorBrush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
		solidColorBrush.Freeze();
		return solidColorBrush;
	}

	public static ResourceDictionary Resources
	{
		get
		{
			if (resources != null)
			{
				return resources;
			}
			// 【美术改对话/档案窗口主题】CTInputBg/CTRedFill/CTGhost/CTPrimary/CTClose/ScrollBar 样式都在此 XAML
			resources = (ResourceDictionary)XamlReader.Parse("""
<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
 <LinearGradientBrush x:Key="CTInputBg" StartPoint="0,0" EndPoint="0,1">
  <GradientStop Offset="0" Color="#FF030203"/><GradientStop Offset="0.25" Color="#FF070204"/><GradientStop Offset="1" Color="#FF0C0206"/>
 </LinearGradientBrush>
 <LinearGradientBrush x:Key="CTRedFill" StartPoint="0,0" EndPoint="0,1">
  <GradientStop Offset="0" Color="#FFB8122E"/><GradientStop Offset="0.5" Color="#F2240310"/><GradientStop Offset="1" Color="#FF8A0016"/>
 </LinearGradientBrush>
 <LinearGradientBrush x:Key="CTRedHover" StartPoint="0,0" EndPoint="0,1">
  <GradientStop Offset="0" Color="#FFFF2B49"/><GradientStop Offset="0.5" Color="#FF4A0A20"/><GradientStop Offset="1" Color="#FFB8001F"/>
 </LinearGradientBrush>
 <Style TargetType="TextBox">
  <Setter Property="Background" Value="{StaticResource CTInputBg}"/>
  <Setter Property="Foreground" Value="#F5ECEA"/>
  <Setter Property="CaretBrush" Value="#FF2B5A"/>
  <Setter Property="SelectionBrush" Value="#CCFF1438"/>
  <Setter Property="BorderBrush" Value="#66FF1438"/>
  <Setter Property="BorderThickness" Value="1"/>
  <Setter Property="FontFamily" Value="Microsoft YaHei UI"/>
  <Setter Property="FontSize" Value="13"/>
  <Setter Property="Padding" Value="9,7"/>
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
 <Style x:Key="CTGhost" TargetType="Button">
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
 <Style x:Key="CTPrimary" TargetType="Button" BasedOn="{StaticResource CTGhost}">
  <Setter Property="Foreground" Value="#FFF6F2F2"/>
  <Setter Property="FontWeight" Value="Bold"/>
  <Setter Property="FontSize" Value="13"/>
  <Setter Property="Background" Value="{StaticResource CTRedFill}"/>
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
        <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
       </Grid>
      </Border>
     </Grid>
     <ControlTemplate.Triggers>
      <Trigger Property="IsMouseOver" Value="True">
       <Setter TargetName="Bd" Property="Background" Value="{StaticResource CTRedHover}"/>
       <Setter TargetName="Bd" Property="BorderBrush" Value="#FFFFC0C8"/>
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
 <Style x:Key="CTClose" TargetType="Button">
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
        <Thumb MinHeight="22">
         <Thumb.Template><ControlTemplate TargetType="Thumb">
          <Border Background="#CCFF1438" BorderBrush="#FFFF6C7E" BorderThickness="1" Margin="1"/>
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
			return resources;
		}
	}
}

internal static class CapriWindowChrome
{
	public static Border GlowBack(Thickness margin)
	{
		return new Border
		{
			Margin = margin,
			BorderBrush = CapriTheme.B("#38FF1438"),
			BorderThickness = new Thickness(5.0),
			IsHitTestVisible = false
		};
	}

	public static Border MainFrame(UIElement child)
	{
		LinearGradientBrush brush = new LinearGradientBrush();
		brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#FFFF6C7E"), 0.0));
		brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#E6FF1438"), 0.4));
		brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#998F0018"), 1.0));
		brush.StartPoint = new Point(0.0, 0.0);
		brush.EndPoint = new Point(1.0, 1.0);
		brush.Freeze();
		LinearGradientBrush bg = new LinearGradientBrush();
		bg.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#FD1F050A"), 0.0));
		bg.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#FB0D0206"), 0.45));
		bg.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#FA040103"), 1.0));
		bg.StartPoint = new Point(0.0, 0.0);
		bg.EndPoint = new Point(0.0, 1.0);
		bg.Freeze();
		return new Border
		{
			Background = bg,
			BorderBrush = brush,
			BorderThickness = new Thickness(1.3),
			Child = child
		};
	}

	public static Border HazardLine(double opacity)
	{
		DrawingBrush brush = new DrawingBrush
		{
			TileMode = TileMode.Tile,
			Viewport = new Rect(0.0, 0.0, 12.0, 4.0),
			ViewportUnits = BrushMappingMode.Absolute,
			Stretch = Stretch.None,
			Drawing = new GeometryDrawing(CapriTheme.B("#99FF1438"), null, Geometry.Parse("M0,4 L4,0 L7,0 L3,4 Z")),
			Opacity = opacity
		};
		brush.Freeze();
		return new Border
		{
			Height = 2.0,
			Background = brush
		};
	}

	public static Grid BuildHeader(Window win, string title, string caption, string badge, string badgeColor)
	{
		Grid header = new Grid
		{
			Height = 60.0,
			Background = CapriTheme.B("#F216030A")
		};
		header.Background = new LinearGradientBrush(new GradientStopCollection
		{
			new GradientStop((Color)ColorConverter.ConvertFromString("#F2380711"), 0.0),
			new GradientStop((Color)ColorConverter.ConvertFromString("#CC16030A"), 0.6),
			new GradientStop((Color)ColorConverter.ConvertFromString("#0016030A"), 1.0)
		}, new Point(0.0, 0.0), new Point(0.0, 1.0));
		header.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
		{
			if (e.ButtonState == MouseButtonState.Pressed)
			{
				try
				{
					win.DragMove();
				}
				catch (InvalidOperationException)
				{
				}
			}
		};
		DockPanel dock = new DockPanel
		{
			Margin = new Thickness(18.0, 0.0, 12.0, 0.0)
		};
		Button close = new Button
		{
			Content = "✕",
			Style = (Style)CapriTheme.Resources["CTClose"],
			VerticalAlignment = VerticalAlignment.Center,
			ToolTip = "关闭"
		};
		close.Click += delegate
		{
			win.Close();
		};
		DockPanel.SetDock(close, Dock.Right);
		dock.Children.Add(close);
		TextBlock badgeText = new TextBlock
		{
			Text = badge,
			FontFamily = CapriTheme.Head,
			FontSize = 9.0,
			Foreground = CapriTheme.B(badgeColor),
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0.0, 0.0, 10.0, 0.0)
		};
		DockPanel.SetDock(badgeText, Dock.Right);
		dock.Children.Add(badgeText);
		StackPanel titles = new StackPanel
		{
			VerticalAlignment = VerticalAlignment.Center
		};
		titles.Children.Add(new TextBlock
		{
			Text = title,
			FontFamily = CapriTheme.Head,
			FontWeight = FontWeights.Bold,
			FontSize = 17.0,
			Foreground = CapriTheme.B("#FF6C7C")
		});
		titles.Children.Add(new TextBlock
		{
			Text = caption,
			FontSize = 9.5,
			Foreground = CapriTheme.B("#B49A94"),
			Margin = new Thickness(0.0, 2.0, 0.0, 0.0)
		});
		dock.Children.Add(titles);
		header.Children.Add(dock);
		return header;
	}

	public static Border SectionBar(string text)
	{
		Grid grid = new Grid();
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition());
		grid.Children.Add(new Border
		{
			Width = 3.0,
			Height = 14.0,
			Background = CapriTheme.B("#FF1438"),
			Margin = new Thickness(0.0, 0.0, 9.0, 0.0),
			VerticalAlignment = VerticalAlignment.Center
		});
		TextBlock textBlock = new TextBlock
		{
			Text = text,
			FontSize = 14.0,
			FontWeight = FontWeights.Bold,
			Foreground = CapriTheme.B("#FF6E7D")
		};
		Grid.SetColumn(textBlock, 1);
		grid.Children.Add(textBlock);
		return new Border
		{
			Child = grid,
			Margin = new Thickness(0.0, 16.0, 0.0, 8.0)
		};
	}

	public static Window CreateWindow(double width, double height)
	{
		Window window = new Window
		{
			Width = width,
			Height = height,
			WindowStyle = WindowStyle.None,
			AllowsTransparency = true,
			Background = Brushes.Transparent,
			ResizeMode = ResizeMode.NoResize,
			ShowInTaskbar = true,
			Topmost = false,
			Title = "CAPRI // 荒坂 摩羯终端",
			FontFamily = CapriTheme.Body,
			Foreground = CapriTheme.B("#D2B8BB"),
			UseLayoutRounding = true,
			Resources = CapriTheme.Resources
		};
		return window;
	}

	public static Grid RootShell(Window win, UIElement main)
	{
		Grid grid = new Grid
		{
			Margin = new Thickness(12.0)
		};
		grid.Children.Add(GlowBack(new Thickness(-4.0)));
		grid.Children.Add(new Border
		{
			Margin = new Thickness(-2.0),
			BorderBrush = CapriTheme.B("#59FF1438"),
			BorderThickness = new Thickness(2.0),
			IsHitTestVisible = false
		});
		grid.Children.Add(MainFrame(main));
		win.Content = grid;
		return grid;
	}
}

internal sealed class CapriChatWindow
{
	private static readonly List<DeepSeekClient.Turn> History = new List<DeepSeekClient.Turn>();

	private static CapriChatWindow current;

	private readonly DesktopPet pet;

	private readonly Window window;

	private readonly StackPanel feed = new StackPanel();

	private readonly ScrollViewer scroll = new ScrollViewer();

	private readonly TextBox input = new TextBox();

	private readonly Button send;

	private readonly TextBlock status = new TextBlock();

	private bool busy;

	private CapriChatWindow(DesktopPet pet)
	{
		this.pet = pet;
		window = CapriWindowChrome.CreateWindow(430.0, 570.0);
		window.Title = "CAPRI // 摩羯对话终端";
		window.MinHeight = 420.0;
		window.MaxHeight = SystemParameters.WorkArea.Height - 20.0;
		window.Activated += delegate
		{
			RefreshStatus();
		};
		Grid root = new Grid();
		root.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		root.RowDefinitions.Add(new RowDefinition
		{
			Height = new GridLength(1.0, GridUnitType.Star)
		});
		root.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		Grid headerWrap = new Grid();
		headerWrap.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		headerWrap.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		headerWrap.Children.Add(CapriWindowChrome.BuildHeader(window, "CAPRI  //  摩羯对话终端", "アラサカ重工 · PROJECT CAPRICORN · DEEPSEEK LINK", "● LINK", "#2BFF7A"));
		Border hazard = CapriWindowChrome.HazardLine(0.6);
		Grid.SetRow(hazard, 1);
		headerWrap.Children.Add(hazard);
		root.Children.Add(headerWrap);
		Grid body = new Grid
		{
			Margin = new Thickness(16.0, 10.0, 12.0, 8.0)
		};
		body.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		body.RowDefinitions.Add(new RowDefinition
		{
			Height = new GridLength(1.0, GridUnitType.Star)
		});
		status.FontFamily = CapriTheme.Head;
		status.FontSize = 10.5;
		status.Foreground = CapriTheme.B("#B49A94");
		status.TextWrapping = TextWrapping.Wrap;
		status.Margin = new Thickness(2.0, 0.0, 2.0, 8.0);
		body.Children.Add(status);
		feed.Margin = new Thickness(0.0, 0.0, 4.0, 0.0);
		scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
		scroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
		scroll.Content = feed;
		scroll.Padding = new Thickness(0.0, 0.0, 8.0, 0.0);
		Grid.SetRow(scroll, 1);
		body.Children.Add(scroll);
		Grid.SetRow(body, 1);
		root.Children.Add(body);
		Grid footer = new Grid
		{
			Margin = new Thickness(16.0, 0.0, 16.0, 14.0)
		};
		footer.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		footer.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		footer.Children.Add(CapriWindowChrome.HazardLine(0.5));
		Grid inputRow = new Grid
		{
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
		};
		inputRow.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		inputRow.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		input.AcceptsReturn = false;
		input.TextWrapping = TextWrapping.Wrap;
		input.MaxLength = 1000;
		input.Height = 56.0;
		input.VerticalContentAlignment = VerticalAlignment.Center;
		input.ToolTip = "给摩羯发消息（Enter 发送）";
		input.KeyDown += delegate(object s, KeyEventArgs e)
		{
			if (e.Key == Key.Enter && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
			{
				e.Handled = true;
				Send();
			}
		};
		inputRow.Children.Add(input);
		send = new Button
		{
			Content = "发送 ▸",
			Width = 82.0,
			Height = 56.0,
			Margin = new Thickness(10.0, 0.0, 0.0, 0.0),
			Style = (Style)CapriTheme.Resources["CTPrimary"]
		};
		send.Click += delegate
		{
			Send();
		};
		Grid.SetColumn(send, 1);
		inputRow.Children.Add(send);
		Grid.SetRow(inputRow, 1);
		footer.Children.Add(inputRow);
		Grid.SetRow(footer, 2);
		root.Children.Add(footer);
		CapriWindowChrome.RootShell(window, root);
		window.Closed += delegate
		{
			current = null;
		};
		RenderHistory();
		RefreshStatus();
	}

	public static void Show(DesktopPet pet)
	{
		if (current != null)
		{
			current.window.Activate();
			current.input.Focus();
			return;
		}
		CapriChatWindow capriChatWindow = new CapriChatWindow(pet);
		current = capriChatWindow;
		capriChatWindow.window.Show();
		capriChatWindow.window.Activate();
		capriChatWindow.input.Focus();
	}

	private void RefreshStatus()
	{
		AiSettings aiSettings = AiSettings.Load();
		string model = string.IsNullOrWhiteSpace(aiSettings.Model) ? "deepseek-chat" : aiSettings.Model;
		string baseUrl = string.IsNullOrWhiteSpace(aiSettings.BaseUrl) ? "https://api.deepseek.com" : aiSettings.BaseUrl;
		if (!aiSettings.Enabled)
		{
			status.Text = "● 摩羯 AI 对话已在设置中关闭 · 仍可使用本地台词互动";
			status.Foreground = CapriTheme.B("#FFB45E");
		}
		else if (aiSettings.UseClaude)
		{
			if (busy)
			{
				status.Text = "● CLAUDE LINKING… 本机 Claude Code 正在处理，拥有电脑控制权限";
				status.Foreground = CapriTheme.B("#2BFF7A");
			}
			else
			{
				status.Text = "● 已就绪 · 本机 Claude Code（全权限 · 可控制电脑）";
				status.Foreground = CapriTheme.B("#2BFF7A");
			}
		}
		else if (string.IsNullOrWhiteSpace(aiSettings.ApiKey))
		{
			status.Text = "● 未配置 API Key · 请到托盘“荒坂终端设置 → 摩羯 AI 对话”填写 DeepSeek API Key";
			status.Foreground = CapriTheme.B("#FFB45E");
		}
		else if (busy)
		{
			status.Text = "● LINKING… 正在从 " + baseUrl + " 读取 " + model + " 的回应";
			status.Foreground = CapriTheme.B("#2BFF7A");
		}
		else
		{
			status.Text = "● 已就绪 · " + model + " @ " + baseUrl + " · API Key 已加密保存";
			status.Foreground = CapriTheme.B("#2BFF7A");
		}
	}

	private void RenderHistory()
	{
		feed.Children.Clear();
		if (History.Count == 0)
		{
			AppendNotice("数据链路已打开。CAPRI 在这头听着呢，D——想聊什么？");
			return;
		}
		foreach (DeepSeekClient.Turn turn in History)
		{
			AppendBubble(turn.Role == "user", turn.Content);
		}
		ScrollEnd();
	}

	private void AppendNotice(string text)
	{
		feed.Children.Add(new Border
		{
			Background = CapriTheme.B("#66160308"),
			BorderBrush = CapriTheme.B("#55FF1438"),
			BorderThickness = new Thickness(1.0),
			Padding = new Thickness(10.0, 7.0, 10.0, 7.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0),
			Child = new TextBlock
			{
				Text = text,
				TextWrapping = TextWrapping.Wrap,
				FontSize = 12.0,
				LineHeight = 18.0,
				Foreground = CapriTheme.B("#D9B8A6")
			}
		});
	}

	private void AppendBubble(bool mine, string text)
	{
		bool flag = mine;
		Border card = new Border
		{
			Background = flag ? CapriTheme.B("#E6140510") : CapriTheme.B("#F20A0206"),
			BorderBrush = flag ? CapriTheme.B("#99FF1438") : CapriTheme.B("#FF2B5A"),
			BorderThickness = flag ? new Thickness(1.0, 1.0, 2.0, 1.0) : new Thickness(2.0, 1.0, 1.0, 1.0),
			Padding = new Thickness(10.0, 7.0, 10.0, 8.0),
			Margin = new Thickness(flag ? 46.0 : 0.0, 0.0, flag ? 0.0 : 46.0, 9.0),
			HorizontalAlignment = flag ? HorizontalAlignment.Right : HorizontalAlignment.Left
		};
		StackPanel stack = new StackPanel();
		stack.Children.Add(new TextBlock
		{
			Text = flag ? "D // 你" : "CAPRI // カプリ",
			FontFamily = CapriTheme.Head,
			FontWeight = FontWeights.Bold,
			FontSize = 9.5,
			Foreground = flag ? CapriTheme.B("#8A9599") : CapriTheme.B("#FF2B5A"),
			Margin = new Thickness(0.0, 0.0, 0.0, 4.0)
		});
		stack.Children.Add(new TextBlock
		{
			Text = text,
			TextWrapping = TextWrapping.Wrap,
			FontSize = 13.0,
			LineHeight = 20.0,
			Foreground = CapriTheme.B("#F5ECEA")
		});
		card.Child = stack;
		feed.Children.Add(card);
	}

	private void ScrollEnd()
	{
		scroll.UpdateLayout();
		scroll.ScrollToEnd();
	}

	private async void Send()
	{
		if (busy)
		{
			return;
		}
		string text = (input.Text ?? "").Trim();
		if (text.Length == 0)
		{
			return;
		}
		AiSettings settings = AiSettings.Load();
		input.Text = "";
		History.Add(new DeepSeekClient.Turn("user", text));
		TrimHistory();
		AppendBubble(true, text);
		ScrollEnd();
		if (!settings.Enabled)
		{
			AppendNotice("摩羯 AI 对话已在设置中关闭。请到“荒坂终端设置 → 摩羯 AI 对话”勾选启用并保存。");
			ScrollEnd();
			return;
		}
		if (settings.UseClaude)
		{
			if (ClaudeCodeClient.Discover(settings.ClaudePath) == null)
			{
				AppendNotice("找不到本机 Claude Code CLI。请先安装 Claude Code，或在“荒坂终端设置 → 摩羯 AI 对话”里填写 claude.exe 完整路径，或取消勾选 Claude Code 改用 DeepSeek API。");
				ScrollEnd();
				return;
			}
		}
		else if (string.IsNullOrWhiteSpace(settings.ApiKey))
		{
			AppendNotice("尚未配置 API Key。请打开托盘菜单的“荒坂终端设置”，在“摩羯 AI 对话（DeepSeek API）”里填入 Key 并保存。");
			ScrollEnd();
			return;
		}
		busy = true;
		send.IsEnabled = false;
		RefreshStatus();
		try
		{
			string reply;
			if (settings.UseClaude)
			{
				ClaudeCodeClient.Result result = await ClaudeCodeClient.RunAsync(settings, text, testOnly: false, System.Threading.CancellationToken.None);
				if (!string.IsNullOrEmpty(result.SessionId))
				{
					settings.ClaudeSession = result.SessionId;
					AiSettings.Save(settings);
				}
				if (result.IsError)
				{
					throw new AiException(result.Text);
				}
				reply = result.Text;
			}
			else
			{
				List<DeepSeekClient.Turn> turns = new List<DeepSeekClient.Turn>();
				int start = Math.Max(0, History.Count - 12);
				for (int i = start; i < History.Count; i++)
				{
					turns.Add(History[i]);
				}
				reply = await DeepSeekClient.ChatAsync(settings, CapriProfile.SystemPrompt, turns, System.Threading.CancellationToken.None);
			}
			reply = reply.Replace("\r", "").Trim();
			History.Add(new DeepSeekClient.Turn("assistant", reply));
			TrimHistory();
			AppendBubble(false, reply);
			ScrollEnd();
			pet?.AiReply(reply);
			RefreshStatus();
			window.Activate();
		}
		catch (Exception ex)
		{
			AppendNotice(ex is AiException ? ex.Message : ("发送失败：" + ex.Message));
			ScrollEnd();
			RefreshStatus();
		}
		finally
		{
			busy = false;
			send.IsEnabled = true;
			RefreshStatus();
		}
	}

	private static void TrimHistory()
	{
		while (History.Count > 40)
		{
			History.RemoveAt(0);
		}
	}
}

internal static class CapriProfileWindow
{
	private static Window current;

	// 【角色档案文案/排版】官方角色卡、基础档案、剧集解读、状态说明、AI 状态都在这里组装
	public static void Show()
	{
		if (current != null)
		{
			current.Activate();
			return;
		}
		Window window = CapriWindowChrome.CreateWindow(470.0, 660.0);
		window.Title = "CAPRI // 角色档案";
		current = window;
		window.Closed += delegate
		{
			current = null;
		};
		Grid root = new Grid();
		root.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		root.RowDefinitions.Add(new RowDefinition
		{
			Height = new GridLength(1.0, GridUnitType.Star)
		});
		Grid headerWrap = new Grid();
		headerWrap.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		headerWrap.RowDefinitions.Add(new RowDefinition
		{
			Height = GridLength.Auto
		});
		headerWrap.Children.Add(CapriWindowChrome.BuildHeader(window, "CAPRI  //  角色档案", "アラサカ重工 · PROJECT CAPRICORN · SUBJECT FILE", "ENGRAM", "#FF2B5A"));
		Border hazard = CapriWindowChrome.HazardLine(0.6);
		Grid.SetRow(hazard, 1);
		headerWrap.Children.Add(hazard);
		root.Children.Add(headerWrap);
		StackPanel stack = new StackPanel
		{
			Margin = new Thickness(20.0, 14.0, 14.0, 18.0)
		};
		StackPanel titleRow = new StackPanel();
		titleRow.Children.Add(new TextBlock
		{
			Text = "CAPRI",
			FontFamily = CapriTheme.Head,
			FontWeight = FontWeights.Bold,
			FontSize = 40.0,
			Foreground = CapriTheme.B("#FF2B5A")
		});
		titleRow.Children.Add(new TextBlock
		{
			Text = "カプリ  ·  魔蝎 / 摩羯",
			FontSize = 15.0,
			Foreground = CapriTheme.B("#F5ECEA"),
			Margin = new Thickness(2.0, -4.0, 0.0, 6.0)
		});
		titleRow.Children.Add(new TextBlock
		{
			Text = "荒坂公司「摩羯宫」计划意识体 · 灵魂杀手技术分支产物",
			FontSize = 12.0,
			Foreground = CapriTheme.B("#B49A94")
		});
		stack.Children.Add(titleRow);
		stack.Children.Add(new Border
		{
			Height = 1.0,
			Background = CapriTheme.B("#55FF2B5A"),
			Margin = new Thickness(0.0, 12.0, 0.0, 2.0)
		});
		stack.Children.Add(CapriWindowChrome.SectionBar("官方角色卡"));
		stack.Children.Add(Card(new TextBlock
		{
			Text = "“Born from Arasaka's 'Capricorn' project — an offshoot of Soulkiller — Capri is an engram pieced together from soul-killed netrunners.”",
			TextWrapping = TextWrapping.Wrap,
			FontSize = 12.5,
			FontStyle = FontStyles.Italic,
			LineHeight = 19.0,
			Foreground = CapriTheme.B("#FFE6EC")
		}));
		stack.Children.Add(Card(new TextBlock
		{
			Text = "译：诞生于荒坂的“摩羯宫”计划——灵魂杀手（Soulkiller）的一条分支；摩羯是由被灵魂杀手数字化的网行者灵魂拼合而成的意识体（engram）。",
			TextWrapping = TextWrapping.Wrap,
			FontSize = 12.0,
			LineHeight = 19.0,
			Foreground = CapriTheme.B("#C9B0B3"),
			Margin = new Thickness(0.0, 7.0, 0.0, 0.0)
		}));
		stack.Children.Add(CapriWindowChrome.SectionBar("基础档案"));
		StackPanel rows = new StackPanel();
		AddRow(rows, "代号", "CAPRI（カプリ）· 中文俗称 魔蝎 / 摩羯");
		AddRow(rows, "所属", "荒坂公司「摩羯宫」计划（Project Capricorn / カプリコーン計画）");
		AddRow(rows, "本质", "意识体（Engram）——拼合自被灵魂杀手数字化的网行者灵魂");
		AddRow(rows, "技术来源", "灵魂杀手（Soulkiller）技术的分支");
		AddRow(rows, "创造者", "KYOKO（隐居的前荒坂工程师，“意识复制”研究的核心人物）");
		AddRow(rows, "生日", "ERROR NO DATA", "#FFB45E");
		AddRow(rows, "血型", "ERROR NO DATA", "#FFB45E");
		AddRow(rows, "日语声优", "古賀葵（Aoi Koga）");
		stack.Children.Add(Card(rows));
		stack.Children.Add(CapriWindowChrome.SectionBar("档案解读 · 剧集资料"));
		StackPanel lore = new StackPanel();
		AddPara(lore, "《赛博朋克：边缘行者 2》为 CD PROJEKT RED 与 Studio Trigger 制作的 2026 年十集动画，故事发生在 2078 年的夜之城。摩羯是荒坂“摩羯宫”计划封存于实验室中的意识体：计划出事后项目被冻结，承载她的生物芯片被偷出荒坂工业园，又经由 KYOKO 之手来到宿主 D 身边。");
		AddPara(lore, "她需要与兼容的宿主共生，能够覆盖宿主意识，也会在相处中与 D 建立联结。她具备网行者级的入侵能力，设定中甚至被拿来与黑墙级别的威胁相提并论；她能逆转神经退化，也可以被宿主主动提取出来。");
		AddPara(lore, "性格关键词：爱调侃、肆意、精力旺盛、带着操纵欲，真实目的暧昧不明——嘴上不饶人，却会护着认可的人。");
		stack.Children.Add(Card(lore));
		stack.Children.Add(CapriWindowChrome.SectionBar("状态 / 表情档案"));
		StackPanel states = new StackPanel();
		AddRow(states, "IDLE 待机", "官方立绘 1:1，悬浮呼吸。");
		AddRow(states, "SMILE 开心", "单击互动：白色爱心眼 + 粉红瞳芯 + 腮红，嘴部保持官方原样。");
		AddRow(states, "HACK 入侵", "双击互动：X 形翠绿眼、故障切片、色散与乱码。");
		AddRow(states, "ALERT 警戒", "收到新消息：发光大眼、棋盘 X 瞳孔与警示碎片。");
		AddRow(states, "SLEEP 休眠", "长时间无操作：闭眼弧线、低光淡色与飘起的 Zzz。");
		stack.Children.Add(Card(states));
		stack.Children.Add(CapriWindowChrome.SectionBar("AI 接入状态"));
		AiSettings ai = AiSettings.Load();
		bool claudeExeFound = ai.UseClaude && ClaudeCodeClient.Discover(ai.ClaudePath) != null;
		bool ready = ai.Enabled && (ai.UseClaude ? claudeExeFound : !string.IsNullOrWhiteSpace(ai.ApiKey));
		StackPanel aiPanel = new StackPanel();
		AddRow(aiPanel, "后端", ai.UseClaude ? "本机 Claude Code CLI（全权限 · 可控制电脑）" : "DeepSeek / OpenAI 兼容 API", ai.UseClaude ? "#FFB45E" : "#F5ECEA");
		if (ai.UseClaude)
		{
			AddRow(aiPanel, "可执行文件", string.IsNullOrWhiteSpace(ai.ClaudePath) ? (ClaudeCodeClient.Discover(null) ?? "未找到（请安装 Claude Code 或在设置中填写路径）") : ai.ClaudePath, claudeExeFound ? "#2BFF7A" : "#FFB45E");
			AddRow(aiPanel, "权限", "--dangerously-skip-permissions（可读写文件、执行命令）", "#FFB45E");
			AddRow(aiPanel, "会话", string.IsNullOrWhiteSpace(ai.ClaudeSession) ? "尚未开始（首条消息将新建会话）" : ai.ClaudeSession);
		}
		else
		{
			AddRow(aiPanel, "接口", "OpenAI 兼容 /chat/completions（默认 DeepSeek）");
			AddRow(aiPanel, "端点", string.IsNullOrWhiteSpace(ai.BaseUrl) ? "https://api.deepseek.com" : ai.BaseUrl);
			AddRow(aiPanel, "模型", string.IsNullOrWhiteSpace(ai.Model) ? "deepseek-chat" : ai.Model);
			AddRow(aiPanel, "API Key", string.IsNullOrWhiteSpace(ai.ApiKey) ? "未配置（请在荒坂终端设置中填写）" : "已配置 · DPAPI 加密存储于本机", string.IsNullOrWhiteSpace(ai.ApiKey) ? "#FFB45E" : "#2BFF7A");
		}
		AddRow(aiPanel, "人格档案", ready ? "已加载官方设定人格提示词" : "等待完成配置", ready ? "#2BFF7A" : "#FFB45E");
		AddRow(aiPanel, "隐私", "对话内容仅在发送时发往你填写的接口地址；历史仅保存在本次运行内存中。");
		stack.Children.Add(Card(aiPanel));
		stack.Children.Add(new TextBlock
		{
			Text = "资料来源：《赛博朋克：边缘行者 2》官网角色页（cyberpunk.net）与公开剧集资料。角色及立绘版权归 CD PROJEKT RED / Studio Trigger 所有。",
			TextWrapping = TextWrapping.Wrap,
			FontSize = 10.5,
			LineHeight = 16.0,
			Foreground = CapriTheme.B("#8A7477"),
			Margin = new Thickness(0.0, 14.0, 4.0, 0.0)
		});
		ScrollViewer scroll = new ScrollViewer
		{
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
			Content = stack,
			Padding = new Thickness(0.0, 0.0, 8.0, 0.0)
		};
		Grid.SetRow(scroll, 1);
		root.Children.Add(scroll);
		CapriWindowChrome.RootShell(window, root);
		window.Show();
		window.Activate();
	}

	private static Border Card(UIElement child)
	{
		return new Border
		{
			Background = CapriTheme.B("#CC0C0205"),
			BorderBrush = CapriTheme.B("#66FF1438"),
			BorderThickness = new Thickness(1.0),
			Padding = new Thickness(12.0, 10.0, 12.0, 10.0),
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0),
			Child = child
		};
	}

	private static void AddPara(StackPanel panel, string text)
	{
		panel.Children.Add(new TextBlock
		{
			Text = text,
			TextWrapping = TextWrapping.Wrap,
			FontSize = 12.0,
			LineHeight = 19.0,
			Foreground = CapriTheme.B("#C9B0B3"),
			Margin = new Thickness(0.0, 0.0, 0.0, 8.0)
		});
	}

	private static void AddRow(Panel panel, string key, string value, string valueColor = "#F5ECEA")
	{
		Grid grid = new Grid
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 6.0)
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(78.0)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		TextBlock textBlock = new TextBlock
		{
			Text = key,
			FontSize = 11.5,
			Foreground = CapriTheme.B("#FF6C7C"),
			FontFamily = CapriTheme.Head
		};
		grid.Children.Add(textBlock);
		TextBlock textBlock2 = new TextBlock
		{
			Text = value,
			FontSize = 12.0,
			TextWrapping = TextWrapping.Wrap,
			LineHeight = 18.0,
			Foreground = CapriTheme.B(valueColor)
		};
		Grid.SetColumn(textBlock2, 1);
		grid.Children.Add(textBlock2);
		panel.Children.Add(grid);
	}
}
