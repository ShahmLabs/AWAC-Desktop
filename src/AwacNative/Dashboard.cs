using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using Point = System.Windows.Point;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Win32;

namespace AwacNative;

public sealed class Dashboard : Window
{
	private static readonly System.Windows.Media.Brush Ink = B("#E6EDF7");

	private static readonly System.Windows.Media.Brush Muted = B("#9CAFC5");

	private static readonly System.Windows.Media.Brush Panel = B("#192331");

	private static readonly System.Windows.Media.Brush Green = B("#70DDB0");

	private static readonly System.Windows.Media.Brush Blue = B("#83BCFF");

	private static readonly System.Windows.Media.Brush Amber = B("#F2BD77");

	private static readonly System.Windows.Media.Brush Red = B("#FF8793");

	private readonly string baseDir = AppContext.BaseDirectory;

	private readonly DispatcherTimer timer = new DispatcherTimer
	{
		Interval = TimeSpan.FromSeconds(2.5)
	};

	private readonly NotifyIcon tray = new NotifyIcon();

	private readonly Dictionary<string, TextBlock> details = new Dictionary<string, TextBlock>();

	private readonly Dictionary<string, System.Windows.Controls.Button> commands = new Dictionary<string, System.Windows.Controls.Button>();

	private readonly List<(TextBlock value, Canvas plot, Queue<double> history, double max, System.Windows.Media.Brush color)> graphs = new List<(TextBlock, Canvas, Queue<double>, double, System.Windows.Media.Brush)>();

	private readonly TextBlock state = new TextBlock();

	private readonly TextBlock subtitle = new TextBlock();

	private readonly TextBlock connection = new TextBlock();

	private readonly TextBlock lease = new TextBlock();

	private readonly TextBlock headerState = new TextBlock();

	private readonly TextBlock version = new TextBlock();

	private readonly TextBlock activeVersion = new TextBlock();

	private readonly TextBlock stagedVersion = new TextBlock();

	private readonly TextBlock recordedLauncher = new TextBlock();

	private string stageRecord = "No staging evidence copied";

	private string launcherRecord = "No staging evidence copied";

	private string liveBackend = "Unavailable";

	private string aiPhase = "Unavailable";

	private readonly TextBlock aiStatus = new TextBlock();

	private readonly System.Windows.Controls.ProgressBar modeProgress = new System.Windows.Controls.ProgressBar
	{
		Style = ResidencyTheme.ProgressStyle(),
		Height = 6.0,
		Maximum = 100.0,
		Visibility = Visibility.Collapsed,
		Margin = new Thickness(0.0, 9.0, 0.0, 0.0)
	};

	private readonly TextBlock modeProgressText = new TextBlock
	{
		Foreground = Muted,
		FontSize = 12.0,
		TextWrapping = TextWrapping.Wrap,
		Visibility = Visibility.Collapsed,
		Margin = new Thickness(0.0, 4.0, 0.0, 0.0)
	};

	private readonly TextBlock modeFeedback = new TextBlock
	{
		Foreground = Muted,
		FontSize = 12.0,
		TextWrapping = TextWrapping.Wrap,
		Visibility = Visibility.Collapsed,
		Margin = new Thickness(0.0, 5.0, 0.0, 0.0)
	};

	private bool needsFreshObservation;

	private string verificationAction = "";

	private long observationGeneration;

	private readonly WrapPanel gameControls = new WrapPanel { Visibility = Visibility.Collapsed };
	private readonly TextBlock gameStatus = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 12, 8) };
	private readonly System.Windows.Controls.Button gameButton = MakeResidencyButton("Allow large models");
	private bool gameBlocked;
	private bool gameOverride;
	private readonly GameMemory gameMemory = new();

	private readonly System.Windows.Controls.Button residencyButton = MakeResidencyButton("Load 27B");

	private readonly WrapPanel rpControls = new WrapPanel
	{
		Visibility = Visibility.Collapsed
	};

	private readonly System.Windows.Controls.Button roleplayButton = MakeResidencyButton("Load 12B");

	private readonly System.Windows.Controls.ComboBox draftSelector = new System.Windows.Controls.ComboBox
	{
		ItemsSource = new string[5] { "Standard", "MTP · 1 token", "MTP · 2 tokens", "MTP · 3 tokens", "MTP · 4 tokens" },
		SelectedIndex = 2,
		Style = ResidencyTheme.DraftStyle(),
		Width = 144.0,
		MinHeight = 34.0,
		Margin = new Thickness(4.0, 0.0, 8.0, 8.0),
		VerticalAlignment = VerticalAlignment.Center
	};

	private readonly TextBlock residencyFeedback = new TextBlock
	{
		TextWrapping = TextWrapping.Wrap,
		Visibility = Visibility.Collapsed
	};

	private readonly StackPanel residencyContext = new StackPanel
	{
		Orientation = System.Windows.Controls.Orientation.Horizontal,
		VerticalAlignment = VerticalAlignment.Center,
		Width = 144.0,
		Margin = new Thickness(4.0, 0.0, 8.0, 8.0),
		Visibility = Visibility.Collapsed
	};

	private readonly System.Windows.Controls.RadioButton context64 = new System.Windows.Controls.RadioButton
	{
		Content = "64K",
		Foreground = Ink
	};

	private readonly System.Windows.Controls.RadioButton context128 = new System.Windows.Controls.RadioButton
	{
		Content = "128K",
		Foreground = Ink,
		IsChecked = true,
		Margin = new Thickness(8.0, 0.0, 8.0, 0.0)
	};

	private readonly StackPanel qwenContext = new StackPanel
	{
		Orientation = System.Windows.Controls.Orientation.Horizontal,
		VerticalAlignment = VerticalAlignment.Center,
		Width = 144.0,
		Margin = new Thickness(4.0, 0.0, 8.0, 8.0),
		Visibility = Visibility.Collapsed
	};

	private readonly System.Windows.Controls.RadioButton qwen64 = new System.Windows.Controls.RadioButton
	{
		Content = "64K",
		Foreground = Ink
	};

	private readonly System.Windows.Controls.RadioButton qwen128 = new System.Windows.Controls.RadioButton
	{
		Content = "128K",
		Foreground = Ink,
		IsChecked = true,
		Margin = new Thickness(8.0, 0.0, 8.0, 0.0)
	};

	private readonly TextBlock residencyStatus = new TextBlock();

	private readonly System.Windows.Controls.ProgressBar residencyProgress = new System.Windows.Controls.ProgressBar
	{
		Style = ResidencyTheme.ProgressStyle(),
		Height = 6.0,
		Maximum = 100.0,
		Visibility = Visibility.Collapsed,
		Margin = new Thickness(0.0, 7.0, 0.0, 0.0)
	};

	private bool residencyWillUnload;

	private int liveContext;

	private bool residencyCanChange;
	private string cancelLoadId = "";
	private bool cancelRoleplay;

	private readonly System.Windows.Controls.Button qwenButton = MakeResidencyButton("Load 35B");

	private readonly WrapPanel qwenControls = new WrapPanel { Visibility = Visibility.Collapsed };

	private bool qwenActive;

	private readonly Dictionary<string, TextBlock> workloadBadges = new Dictionary<string, TextBlock>();

	private readonly System.Windows.Controls.ListBox activity = new System.Windows.Controls.ListBox();

	private string pendingAction = "";


	private bool sending;

	private bool exiting;

	private string current = "Starting";

	private string last = "";

	private string iconState = "";

	private bool ready;

	private string mode = "";

	private string localLease = "";

	private bool roleplayUnload;

	private static System.Windows.Media.Brush B(string s)
	{
		return (System.Windows.Media.Brush)new BrushConverter().ConvertFromString(s);
	}

	private static string RequestIcon(string action)
	{
		return action switch
		{
			"maintenance" => "draining", 
			"normal" => "restoring", 
			"acquire" => "preparing", 
			"release" => "releasing", 
			_ => "transition", 
		};
	}

	private static string IconFor(string state)
	{
		return state switch
		{
			"Normal" => "normal", 
			"Maintenance" => "maintenance", 
			"Training" => "training", 
			"Fault" => "fault", 
			"Disconnected" => "offline", 
			"Draining" => "draining", 
			"Preparing training" => "preparing", 
			"Releasing training" => "releasing", 
			"Restoring" => "restoring", 
			"Starting" => "starting", 
			"Recovering" => "recovering", 
			"Reconnecting" => "reconnecting", 
			"Not ready" => "notready", 
			_ => "transition", 
		};
	}

	[DllImport("dwmapi.dll")]
	private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);

	private static void SetCaption(nint hwnd)
	{
		int value = 1;
		int value2 = 5322014;
		int value3 = 16314344;
		int value4 = 7951930;
		DwmSetWindowAttribute(hwnd, 20, ref value, 4);
		DwmSetWindowAttribute(hwnd, 35, ref value2, 4);
		DwmSetWindowAttribute(hwnd, 36, ref value3, 4);
		DwmSetWindowAttribute(hwnd, 34, ref value4, 4);
	}

	private static Stream OpenIcon(string key)
	{
		return typeof(Dashboard).Assembly.GetManifestResourceStream("AWAC.Icons." + key + ".ico") ?? throw new InvalidOperationException("AWAC icon resource is missing for '" + key + "'.");
	}

	private static ImageSource StateImage(string key)
	{
		using Stream bitmapStream = OpenIcon(key);
		BitmapFrame bitmapFrame = new IconBitmapDecoder(bitmapStream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames.OrderByDescending((BitmapFrame f) => f.PixelWidth).First();
		((Freezable)bitmapFrame).Freeze();
		return bitmapFrame;
	}

	private static FrameworkElement BrandLogo()
	{
		Canvas obj = new Canvas
		{
			Width = 48.0,
			Height = 48.0,
			Children = 
			{
				(UIElement)new System.Windows.Shapes.Rectangle
				{
					Width = 48.0,
					Height = 48.0,
					RadiusX = 12.0,
					RadiusY = 12.0,
					Fill = B("#182D43"),
					Stroke = B("#365D86"),
					StrokeThickness = 1.0
				},
				(UIElement)new System.Windows.Shapes.Path
				{
					Data = Geometry.Parse("M 10,35 L 23,11 L 37,35 M 16,26 L 30,26"),
					Stroke = B("#84C5FF"),
					StrokeThickness = 3.5,
					StrokeStartLineCap = PenLineCap.Round,
					StrokeEndLineCap = PenLineCap.Round,
					StrokeLineJoin = PenLineJoin.Round
				}
			}
		};
		Ellipse element = new Ellipse
		{
			Width = 5.0,
			Height = 5.0,
			Fill = B("#C5E6FF")
		};
		Canvas.SetLeft(element, 36.0);
		Canvas.SetTop(element, 35.0);
		obj.Children.Add(element);
		return obj;
	}

	public Dashboard()
	{
		//IL_000c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0011: Unknown result type (might be due to invalid IL or missing references)
		//IL_002a: Expected O, but got Unknown
		//IL_0b6e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0b79: Expected O, but got Unknown
		base.Title = "AWAC • Workload Control Center";
		base.Width = 1040.0;
		base.Height = 850.0;
		base.MinWidth = 720.0;
		base.MinHeight = 520.0;
		base.Background = B("#101720");
		base.Foreground = Ink;
		base.FontFamily = new System.Windows.Media.FontFamily("Segoe UI");
		base.WindowStartupLocation = WindowStartupLocation.CenterScreen;
		base.Icon = StateImage("awac");
		base.TaskbarItemInfo = new TaskbarItemInfo();
		base.SourceInitialized += delegate
		{
			SetCaption(new WindowInteropHelper(this).Handle);
		};
		base.UseLayoutRounding = true;
		base.SnapsToDevicePixels = true;
		DockPanel obj = new DockPanel
		{
			Cursor = System.Windows.Input.Cursors.Arrow,
			Margin = new Thickness(22.0, 18.0, 22.0, 14.0)
		};
		object obj2 = obj;
		base.Content = obj;
		DockPanel obj3 = (DockPanel)obj2;
		DockPanel dockPanel = new DockPanel
		{
			Margin = new Thickness(0.0, 0.0, 0.0, 16.0)
		};
		DockPanel.SetDock(dockPanel, Dock.Top);
		obj3.Children.Add(dockPanel);
		Border element = new Border
		{
			CornerRadius = new CornerRadius(8.0),
			Padding = new Thickness(12.0, 7.0, 12.0, 7.0),
			Background = B("#1B2937"),
			VerticalAlignment = VerticalAlignment.Center,
			Child = headerState
		};
		headerState.Text = "Connecting…";
		headerState.Foreground = Muted;
		headerState.FontWeight = FontWeights.SemiBold;
		DockPanel.SetDock(element, Dock.Right);
		dockPanel.Children.Add(element);
		DockPanel dockPanel2 = new DockPanel();
		FrameworkElement frameworkElement = BrandLogo();
		frameworkElement.Margin = new Thickness(0.0, 0.0, 12.0, 0.0);
		frameworkElement.VerticalAlignment = VerticalAlignment.Center;
		DockPanel.SetDock(frameworkElement, Dock.Left);
		dockPanel2.Children.Add(frameworkElement);
		StackPanel element2 = new StackPanel
		{
			Children = 
			{
				(UIElement)T("AWAC", 28.0, Ink, bold: true),
				(UIElement)T("WORKLOAD CONTROL CENTER  /  PRODUCTION", 11.0, Muted)
			}
		};
		dockPanel2.Children.Add(element2);
		dockPanel.Children.Add(dockPanel2);
		DockPanel dockPanel3 = new DockPanel
		{
			Margin = new Thickness(0.0, 10.0, 0.0, 0.0)
		};
		DockPanel.SetDock(dockPanel3, Dock.Bottom);
		obj3.Children.Add(dockPanel3);
		version.Text = "Desktop R11 RP1 UI3  |  Backend unavailable";
		version.FontSize = 11.0;
		version.Foreground = Muted;
		DockPanel.SetDock(version, Dock.Right);
		dockPanel3.Children.Add(version);
		dockPanel3.Children.Add(connection);
		connection.Foreground = Muted;
		connection.Text = "Connecting…";
		System.Windows.Controls.TabControl tabControl = new System.Windows.Controls.TabControl
		{
			Background = base.Background,
			BorderThickness = new Thickness(0.0),
			Foreground = Ink
		};
		obj3.Children.Add(tabControl);
		StackPanel stackPanel = Page(tabControl, "Overview");
		StackPanel stackPanel2 = Page(tabControl, "Workloads");
		StackPanel stackPanel3 = Page(tabControl, "Updates & activity");
		StackPanel stackPanel4 = Page(tabControl, "Settings");
		StackPanel stackPanel5 = Card(stackPanel);
		stackPanel5.Children.Add(T("OPERATING MODE", 12.0, Muted, bold: true));
		state.FontSize = 29.0;
		state.FontWeight = FontWeights.SemiBold;
		state.Foreground = Blue;
		state.Text = current;
		stackPanel5.Children.Add(state);
		subtitle.Foreground = Muted;
		subtitle.Text = "Waiting for verified controller telemetry";
		subtitle.TextWrapping = TextWrapping.Wrap;
		stackPanel5.Children.Add(subtitle);
		AutomationProperties.SetName((DependencyObject)(object)modeProgress, "Operating mode transition progress");
		stackPanel5.Children.Add(modeProgress);
		stackPanel5.Children.Add(modeProgressText);
		stackPanel5.Children.Add(modeFeedback);
		WrapPanel wrapPanel = new WrapPanel
		{
			Margin = new Thickness(0.0, 9.0, 0.0, 0.0)
		};
		stackPanel5.Children.Add(wrapPanel);
		(string, string)[] array = new(string, string)[4]
		{
			("normal", "Restore normal"),
			("maintenance", "Drain for maintenance"),
			("acquire", "Acquire training"),
			("release", "Release training")
		};
		for (int num = 0; num < array.Length; num++)
		{
			(string, string) tuple = array[num];
			string key = tuple.Item1;
			System.Windows.Controls.Button button = MakeButton(tuple.Item2);
			button.IsEnabled = false;
			button.Click += async delegate
			{
				await Request(key);
			};
			System.Windows.Controls.Button button2 = button;
			System.Windows.Controls.ToolTip toolTip = new System.Windows.Controls.ToolTip();
			System.Windows.Controls.ToolTip toolTip2 = toolTip;
			toolTip2.Content = key switch
			{
				"normal" => "Restore managed admission from stable maintenance mode.", 
				"maintenance" => "Drain workloads through the controller before maintenance.", 
				"acquire" => "Acquire training ownership from stable maintenance mode.", 
				_ => "Release only the training lease owned by this client.", 
			};
			button2.ToolTip = toolTip;
			ToolTipService.SetShowOnDisabled((DependencyObject)button, value: true);
			commands.Add(key, button);
			wrapPanel.Children.Add(button);
		}
		lease.Foreground = Muted;
		lease.Margin = new Thickness(0.0, 8.0, 0.0, 0.0);
		stackPanel5.Children.Add(lease);
		StackPanel stackPanel6 = Card(stackPanel);
		stackPanel6.Children.Add(T("AI AVAILABILITY", 12.0, Muted, bold: true));
		aiStatus.Text = "Unavailable";
		aiStatus.FontSize = 18.0;
		aiStatus.FontWeight = FontWeights.SemiBold;
		aiStatus.Foreground = Muted;
		stackPanel6.Children.Add(aiStatus);
		stackPanel6.Children.Add(T("Inference controls are available only in Normal mode. The AI enable preference is preserved through Maintenance.", 13.0, Muted));
		WrapPanel wrapPanel2 = new WrapPanel
		{
			Margin = new Thickness(0.0, 7.0, 0.0, 0.0)
		};
		stackPanel6.Children.Add(wrapPanel2);
		array = new(string, string)[2]
		{
			("ai-disable", "Disable AI"),
			("ai-enable", "Enable AI")
		};
		for (int num2 = 0; num2 < array.Length; num2++)
		{
			(string, string) tuple2 = array[num2];
			string key2 = tuple2.Item1;
			System.Windows.Controls.Button button3 = MakeButton(tuple2.Item2);
			button3.IsEnabled = false;
			button3.Click += async delegate
			{
				await Request(key2);
			};
			commands.Add(key2, button3);
			wrapPanel2.Children.Add(button3);
		}
		residencyButton.IsEnabled = false;
		residencyButton.Click += async delegate
		{
			await RequestResidency(roleplay: false);
		};
		gameButton.Width = double.NaN;
		gameButton.ToolTip = "Allow 12B, 27B and 35B for this game session. Memory limits stay active. No model loads automatically.";
		gameButton.Click += async delegate
		{
			await SendResidency(gameOverride ? "residency-game-protect" : "residency-game-allow");
		};
		gameControls.Children.Add(gameStatus);
		gameControls.Children.Add(gameButton);
		stackPanel6.Children.Add(gameControls);
		WrapPanel wrapPanel3 = new WrapPanel
		{
			Children = { (UIElement)ResidencyLabel("Coding · DavidAU 27B") }
		};
		stackPanel6.Children.Add(wrapPanel3);
		AutomationProperties.SetName((DependencyObject)(object)residencyContext, "27B context length");
		context64.Click += async delegate { await ChangeContext(65536); };
		context128.Click += async delegate { await ChangeContext(131072); };
		residencyContext.Children.Add(context64);
		residencyContext.Children.Add(context128);
		wrapPanel3.Children.Add(residencyContext);
		wrapPanel3.Children.Add(residencyButton);
		qwenButton.IsEnabled = false;
		qwenButton.Click += async delegate { await RequestResidency(roleplay: false, qwen: true); };
		qwenControls.Children.Add(ResidencyLabel("Coding · Qwen4 Heretic 35B-A3B"));
		AutomationProperties.SetName(qwenContext, "Qwen4 context length");
		qwen64.Click += async delegate { await ChangeContext(65536); };
		qwen128.Click += async delegate { await ChangeContext(131072); };
		qwenContext.Children.Add(qwen64);
		qwenContext.Children.Add(qwen128);
		qwenContext.Visibility = Visibility.Visible;
		qwenControls.Children.Add(qwenContext);
		qwenControls.Children.Add(qwenButton);
		stackPanel6.Children.Add(qwenControls);
		AutomationProperties.SetName((DependencyObject)(object)draftSelector, "Gemma 4 12B speculative decoding");
		roleplayButton.IsEnabled = false;
		roleplayButton.Click += async delegate
		{
			await RequestResidency(roleplay: true);
		};
		rpControls.Children.Add(ResidencyLabel("Roleplay · Gemma 4 12B · 256K"));
		rpControls.Children.Add(draftSelector);
		rpControls.Children.Add(roleplayButton);
		stackPanel6.Children.Add(rpControls);
		residencyStatus.Foreground = Muted;
		residencyStatus.Text = "Model status unavailable";
		residencyStatus.TextWrapping = TextWrapping.Wrap;
		stackPanel6.Children.Add(residencyStatus);
		stackPanel6.Children.Add(residencyProgress);
		stackPanel6.Children.Add(residencyFeedback);
		stackPanel.Children.Add(T("GPU resources  /  RTX 3090 · 24 GiB", 19.0, Ink, bold: true));
		UniformGrid uniformGrid = new UniformGrid
		{
			Columns = 2,
			Margin = new Thickness(0.0, 8.0, 0.0, 0.0)
		};
		stackPanel.Children.Add(uniformGrid);
		AddGraph(uniformGrid, "GPU utilization", 100.0, Blue);
		AddGraph(uniformGrid, "VRAM allocation (GiB)", 24.0, B("#B6A4FF"));
		AddGraph(uniformGrid, "GPU power (W)", 400.0, Green);
		AddGraph(uniformGrid, "GPU temperature (°C)", 100.0, Amber);
		stackPanel.Children.Add(T("Managed workloads", 19.0, Ink, bold: true));
		StackPanel p = Card(stackPanel);
		string[] array2 = new string[6] { "Ollama", "PocketRisu", "WhisperSubs", "HEVC encoding", "PhotoPrism", "Nextcloud" };
		foreach (string name in array2)
		{
			AddWorkloadRow(p, name);
		}
		stackPanel2.Children.Add(T("Admission and workload status", 23.0, Ink, bold: true));
		stackPanel2.Children.Add(T("AI availability is controlled separately in Normal mode on R11. Other workload boundaries remain managed by the operating mode.", 14.0, Muted));
		array2 = new string[10] { "Ollama", "PocketRisu", "WhisperSubs", "HEVC encoding", "PhotoPrism", "Nextcloud", "Training lease", "Transition", "Controller health", "AI availability" };
		foreach (string name2 in array2)
		{
			AddDetail(stackPanel2, name2, "work:");
		}
		stackPanel3.Children.Add(T("Update coordination", 23.0, Ink, bold: true));
		array2 = new string[4] { "Ollama update", "Monitoring", "Last event", "Transition" };
		foreach (string name3 in array2)
		{
			AddDetail(stackPanel3, name3, "update:");
		}
		stackPanel3.Children.Add(T("Observed state changes • current session", 18.0, Ink, bold: true));
		activity.Background = Panel;
		activity.Foreground = Ink;
		activity.BorderThickness = new Thickness(0.0);
		activity.MinHeight = 160.0;
		stackPanel3.Children.Add(activity);
		stackPanel4.Children.Add(T("Application preferences", 23.0, Ink, bold: true));
		ReadVersionReceipt();
		StackPanel stackPanel7 = Card(stackPanel4);
		stackPanel7.Children.Add(T("Component versions", 19.0, Ink, bold: true));
		stackPanel7.Children.Add(T("Desktop: 1.0.4 / R11 RP1 UI3", 14.0, Ink));
		TextBlock[] array3 = new TextBlock[3] { activeVersion, stagedVersion, recordedLauncher };
		foreach (TextBlock textBlock in array3)
		{
			textBlock.Foreground = Muted;
			textBlock.FontSize = 13.0;
			textBlock.TextWrapping = TextWrapping.Wrap;
			textBlock.Margin = new Thickness(0.0, 3.0, 0.0, 3.0);
			stackPanel7.Children.Add(textBlock);
		}
		UpdateVersions("Unavailable", "Unavailable", connected: false);
		stackPanel7.Children.Add(T("Live backend identity comes from the authenticated controller. A copied staging record is historical, not proof of a running revision.", 12.0, Muted));
		StackPanel stackPanel8 = Card(stackPanel4);
		stackPanel8.Children.Add(T("Controller reliability", 19.0, Ink, bold: true));
		stackPanel8.Children.Add(T("SYSTEM controller • highest privileges. Startup and crash recovery policy changes require Windows administrator approval.", 14.0, Muted));
		System.Windows.Controls.Button configure = MakeButton("Configure controller reliability  •  UAC");
		stackPanel8.Children.Add(configure);
		configure.Click += async delegate
		{
			configure.IsEnabled = false;
			try
			{
				await ConfigureController();
			}
			finally
			{
				configure.IsEnabled = true;
			}
		};
		StackPanel stackPanel9 = Card(stackPanel4);
		stackPanel9.Children.Add(T("Desktop startup", 19.0, Ink, bold: true));
		System.Windows.Controls.CheckBox startup = new System.Windows.Controls.CheckBox
		{
			Content = "Launch AWAC at Windows sign-in",
			Foreground = Ink,
			Margin = new Thickness(0.0, 12.0, 0.0, 12.0)
		};
		StackPanel choices = new StackPanel();
		System.Windows.Controls.RadioButton trayMode = new System.Windows.Controls.RadioButton
		{
			Content = "Notification area only",
			Foreground = Ink,
			GroupName = "LaunchMode",
			Margin = new Thickness(0.0, 4.0, 0.0, 4.0)
		};
		System.Windows.Controls.RadioButton taskbarMode = new System.Windows.Controls.RadioButton
		{
			Content = "Minimized to taskbar",
			Foreground = Ink,
			GroupName = "LaunchMode",
			Margin = new Thickness(0.0, 4.0, 0.0, 4.0)
		};
		System.Windows.Controls.RadioButton radioButton = new System.Windows.Controls.RadioButton
		{
			Content = "Open dashboard",
			Foreground = Ink,
			GroupName = "LaunchMode",
			Margin = new Thickness(0.0, 4.0, 0.0, 4.0)
		};
		choices.Children.Add(trayMode);
		choices.Children.Add(taskbarMode);
		choices.Children.Add(radioButton);
		void RestoreStartup()
		{
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run");
			string text = registryKey?.GetValue("AWAC.Native") as string;
			startup.IsChecked = !string.IsNullOrWhiteSpace(text);
			trayMode.IsChecked = text?.EndsWith(" --tray", StringComparison.Ordinal) ?? true;
			taskbarMode.IsChecked = text?.EndsWith(" --minimized", StringComparison.Ordinal) ?? false;
			radioButton.IsChecked = text != null && trayMode.IsChecked != true && taskbarMode.IsChecked != true;
			choices.IsEnabled = startup.IsChecked == true;
		}
		RestoreStartup();
		stackPanel9.Children.Add(startup);
		stackPanel9.Children.Add(choices);
		stackPanel9.Children.Add(T("The desktop is independent of the SYSTEM controller. Startup points to the current desktop executable.", 13.0, Muted));
		System.Windows.Controls.Button button4 = MakeButton("Apply desktop startup preference");
		var cancelStartup = MakeButton("Cancel");
		cancelStartup.Click += delegate
		{
			RestoreStartup();
			tabControl.SelectedIndex = 0;
		};
		stackPanel9.Children.Add(new WrapPanel { Children = { button4, cancelStartup } });
		startup.Click += delegate
		{
			choices.IsEnabled = startup.IsChecked == true;
		};
		button4.Click += delegate
		{
			try
			{
				using RegistryKey registryKey2 = Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run");
				if (startup.IsChecked == true)
				{
					registryKey2.SetValue("AWAC.Native", StartupCommand((trayMode.IsChecked == true) ? " --tray" : ((taskbarMode.IsChecked == true) ? " --minimized" : "")));
				}
				else
				{
					registryKey2.DeleteValue("AWAC.Native", throwOnMissingValue: false);
				}
				System.Windows.MessageBox.Show(this, "Desktop startup preference saved.", "AWAC");
			}
			catch (Exception ex)
			{
				System.Windows.MessageBox.Show(this, ex.Message, "Startup setting failed");
			}
		};
		stackPanel4.Children.Add(T("Live controller stream. Closing the dashboard hides it in the notification area. Exiting the application does not release training leases or modify the backend.", 14.0, Muted));
		System.Windows.Controls.Button button5 = MakeButton("Exit AWAC application");
		button5.Click += delegate
		{
			Quit();
		};
		stackPanel4.Children.Add(button5);
		ContextMenuStrip contextMenuStrip = new ContextMenuStrip
		{
			Items = 
			{
				{
					"Open dashboard",
					(System.Drawing.Image?)null,
					(EventHandler?)delegate
					{
						ShowDashboard();
					}
				},
				{
					"Refresh",
					(System.Drawing.Image?)null,
					(EventHandler?)delegate
					{
						RequestSnapshot();
					}
				},
				(ToolStripItem)new ToolStripSeparator(),
				{
					"Exit application",
					(System.Drawing.Image?)null,
					(EventHandler?)delegate
					{
						Quit();
					}
				}
			}
		};
		tray.ContextMenuStrip = contextMenuStrip;
		tray.DoubleClick += delegate
		{
			ShowDashboard();
		};
		SetIcon("starting");
		tray.Visible = true;
		System.Windows.Application.Current.SessionEnding += (_, _) => StopPolling();
		base.Closing += delegate(object? _, CancelEventArgs e)
		{
			if (!exiting && !SessionEnding)
			{
				e.Cancel = true;
				Hide();
			}
		};
		timer.Tick += async (_, _) => await SampleGpu();
		timer.Start();
		_ = SampleGpu();
		_ = ReadFeed();
	}

	private void ReadVersionReceipt()
	{
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllText(System.IO.Path.Combine(baseDir, "Client", "version_receipt.json")));
			JsonElement rootElement = jsonDocument.RootElement;
			string text = S(rootElement, "staged");
			string text2 = S(rootElement, "launcher");
			string input = S(rootElement, "utc");
			if ((!(text != "R9") || !(text != "R10") || !(text != "R11")) && (!(text2 != "R7") || !(text2 != "R9") || !(text2 != "R10") || !(text2 != "R11")) && DateTimeOffset.TryParse(input, CultureInfo.InvariantCulture, DateTimeStyles.None, out var result))
			{
				stageRecord = text + " (last staging record, " + result.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + ")";
				launcherRecord = text2 + " (at staging, not live)";
			}
		}
		catch
		{
		}
	}

	private void UpdateVersions(string backend, string staged, bool connected)
	{
		liveBackend = backend;
		bool flag;
		switch (backend)
		{
		case "R9":
		case "R10":
		case "R11":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		string text = (flag ? backend : (connected ? "Legacy (revision not reported)" : "Unavailable"));
		version.Text = "Desktop R11 RP1 UI3  |  Backend " + text;
		activeVersion.Text = "Active backend: " + text;
		stagedVersion.Text = "Staged backend: " + ((staged.StartsWith("R9 (", StringComparison.Ordinal) || staged.StartsWith("R10 (", StringComparison.Ordinal) || staged.StartsWith("R11 (", StringComparison.Ordinal)) ? staged : stageRecord);
		recordedLauncher.Text = "Last observed launcher: " + launcherRecord;
	}

	private string StartupCommand(string arg)
	{
		return "\"" + Environment.ProcessPath + "\"" + arg;
	}

	private async Task ConfigureController()
	{
		try
		{
			string s = File.ReadAllText(System.IO.Path.Combine(baseDir, "Set-ControllerPolicy.ps1"));
			string text = Convert.ToBase64String(Encoding.Unicode.GetBytes(s));
			string fileName = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");
			using Process p = Process.Start(new ProcessStartInfo(fileName, "-NoProfile -NoLogo -STA -WindowStyle Hidden -EncodedCommand " + text)
			{
				UseShellExecute = true,
				Verb = "runas"
			});
			if (p == null)
			{
				throw new InvalidOperationException("Could not start administrator configuration.");
			}
			await p.WaitForExitAsync();
			if (p.ExitCode != 0)
			{
				System.Windows.MessageBox.Show(this, "Controller configuration was not applied. See the administrator dialog for details.", "AWAC");
			}
		}
		catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
		{
			System.Windows.MessageBox.Show(this, "Administrator approval cancelled. No settings changed.", "AWAC");
		}
		catch (Exception ex2)
		{
			System.Windows.MessageBox.Show(this, ex2.Message, "Controller configuration failed");
		}
	}

	private static TextBlock T(string text, double size, System.Windows.Media.Brush color, bool bold = false)
	{
		return new TextBlock
		{
			Text = text,
			FontSize = size,
			Foreground = color,
			FontWeight = (bold ? FontWeights.SemiBold : FontWeights.Normal),
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0.0, 2.0, 0.0, 3.0)
		};
	}

	private static System.Windows.Controls.Button MakeButton(string text)
	{
		return new System.Windows.Controls.Button
		{
			Content = text,
			Padding = new Thickness(12.0, 8.0, 12.0, 8.0),
			Margin = new Thickness(0.0, 0.0, 8.0, 8.0),
			Background = B("#2C4058"),
			BorderBrush = B("#405975"),
			FontSize = 13.0
		};
	}

	private static TextBlock ResidencyLabel(string text)
	{
		TextBlock textBlock = T(text, 14.0, Ink, bold: true);
		textBlock.Width = 260.0;
		textBlock.Margin = new Thickness(0.0, 0.0, 8.0, 8.0);
		textBlock.VerticalAlignment = VerticalAlignment.Center;
		return textBlock;
	}

	private static System.Windows.Controls.Button MakeResidencyButton(string text)
	{
		System.Windows.Controls.Button button = MakeButton(text);
		button.MinWidth = 90.0;
		button.MinHeight = 34.0;
		button.VerticalAlignment = VerticalAlignment.Center;
		return button;
	}

	private static StackPanel Page(System.Windows.Controls.TabControl tabs, string name)
	{
		StackPanel stackPanel = new StackPanel
		{
			Cursor = System.Windows.Input.Cursors.Arrow,
			Margin = new Thickness(0.0, 3.0, 10.0, 4.0),
			HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch
		};
		tabs.Items.Add(new TabItem
		{
			Header = name,
			HorizontalContentAlignment = System.Windows.HorizontalAlignment.Stretch,
			VerticalContentAlignment = VerticalAlignment.Stretch,
			Content = new ScrollViewer
			{
				Content = stackPanel,
				HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch,
				HorizontalContentAlignment = System.Windows.HorizontalAlignment.Stretch,
				VerticalAlignment = VerticalAlignment.Stretch,
				VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
				HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
			}
		});
		return stackPanel;
	}

	private static StackPanel Card(System.Windows.Controls.Panel parent)
	{
		StackPanel stackPanel = new StackPanel();
		parent.Children.Add(new Border
		{
			Background = Panel,
			CornerRadius = new CornerRadius(12.0),
			Padding = new Thickness(14.0),
			Margin = new Thickness(0.0, 0.0, 8.0, 8.0),
			Child = stackPanel
		});
		return stackPanel;
	}

	private void AddDetail(System.Windows.Controls.Panel p, string name, string prefix = "")
	{
		StackPanel stackPanel = Card(p);
		stackPanel.Children.Add(T(name, 15.0, Ink, bold: true));
		TextBlock textBlock = T("Awaiting telemetry", 13.0, Muted);
		stackPanel.Children.Add(textBlock);
		details.Add(prefix + name, textBlock);
	}

	private void AddWorkloadRow(StackPanel p, string name)
	{
		Grid grid = new Grid
		{
			Margin = new Thickness(0.0, 2.0, 0.0, 6.0)
		};
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(32.0)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = new GridLength(1.0, GridUnitType.Star)
		});
		grid.ColumnDefinitions.Add(new ColumnDefinition
		{
			Width = GridLength.Auto
		});
		TextBlock textBlock = T(name switch
		{
			"Ollama" => "\ue945", 
			"WhisperSubs" => "\ue720", 
			"HEVC encoding" => "\ue714", 
			"PhotoPrism" => "\ueb9f", 
			_ => "\ue753", 
		}, 17.0, Blue);
		textBlock.FontFamily = new System.Windows.Media.FontFamily("Segoe MDL2 Assets");
		textBlock.VerticalAlignment = VerticalAlignment.Center;
		grid.Children.Add(textBlock);
		StackPanel stackPanel = new StackPanel();
		stackPanel.Children.Add(T(name, 14.0, Ink, bold: true));
		TextBlock textBlock2 = T("Awaiting telemetry", 12.0, Muted);
		stackPanel.Children.Add(textBlock2);
		details.Add(name, textBlock2);
		Grid.SetColumn(stackPanel, 1);
		grid.Children.Add(stackPanel);
		TextBlock textBlock3 = T("Unknown", 12.0, Muted, bold: true);
		textBlock3.VerticalAlignment = VerticalAlignment.Center;
		textBlock3.Margin = new Thickness(10.0, 0.0, 0.0, 0.0);
		Grid.SetColumn(textBlock3, 2);
		grid.Children.Add(textBlock3);
		workloadBadges.Add(name, textBlock3);
		p.Children.Add(grid);
	}

	private void RefreshWorkloads()
	{
		foreach (KeyValuePair<string, TextBlock> workloadBadge in workloadBadges)
		{
			string text = details[workloadBadge.Key].Text;
			string text2 = "Unknown";
			System.Windows.Media.Brush foreground = Muted;
			if (workloadBadge.Key == "PocketRisu")
			{
				if (text.StartsWith("Online", StringComparison.Ordinal))
				{
					text2 = "Online";
					foreground = Green;
				}
				else if (text.StartsWith("Unreachable", StringComparison.Ordinal) || text.StartsWith("HTTP ", StringComparison.Ordinal))
				{
					text2 = "Unavailable";
					foreground = Red;
				}
			}
			else if (text.StartsWith("Gateway Open", StringComparison.Ordinal) || text.StartsWith("Open", StringComparison.Ordinal))
			{
				text2 = "Open";
				foreground = Green;
			}
			else if (text.StartsWith("Gateway Closed", StringComparison.Ordinal) || text.StartsWith("Closed", StringComparison.Ordinal))
			{
				text2 = "Closed";
				foreground = Amber;
			}
			else if (text.StartsWith("Draining", StringComparison.Ordinal))
			{
				text2 = "Draining";
				foreground = Amber;
			}
			else if (text.StartsWith("Recovery fenced", StringComparison.Ordinal))
			{
				text2 = "Recovering";
				foreground = Amber;
			}
			workloadBadge.Value.Text = text2;
			workloadBadge.Value.Foreground = foreground;
		}
	}

	private void AddGraph(System.Windows.Controls.Panel p, string name, double max, System.Windows.Media.Brush color)
	{
		StackPanel stackPanel = Card(p);
		stackPanel.Children.Add(T(name, 13.0, Muted));
		TextBlock textBlock = T("Unavailable", 23.0, color, bold: true);
		stackPanel.Children.Add(textBlock);
		Canvas canvas = new Canvas
		{
			Height = 40.0,
			ClipToBounds = true
		};
		stackPanel.Children.Add(canvas);
		stackPanel.Children.Add(T("Up to 60 samples · 0–" + max.ToString(CultureInfo.InvariantCulture), 10.0, Muted));
		graphs.Add((textBlock, canvas, new Queue<double>(), max, color));
	}

	private void ShowDashboard()
	{
		Show();
		base.WindowState = WindowState.Normal;
		Activate();
	}

	private void Quit()
	{
		if (sending)
		{
			System.Windows.MessageBox.Show(this, "A controller request is still pending. Wait for its outcome.");
			return;
		}
		StopPolling();
		System.Windows.Application.Current.Shutdown();
	}

	[DllImport("user32.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	private static extern int GetSystemMetrics(int index);

	private static bool SessionEnding => GetSystemMetrics(0x2000) != 0; // SM_SHUTTINGDOWN

	private void StopPolling()
	{
		if (exiting) return;
		exiting = true;
		timer.Stop();
		gameMemory.Restore();
		try { feed?.StandardInput.Close(); } catch (IOException) { }
		tray.Visible = false;
		tray.Dispose();
	}

	private void SetIcon(string key)
	{
		if (iconState == key)
		{
			return;
		}
		ImageSource icon = StateImage(key);
		using Stream stream = OpenIcon(key);
		using Icon icon2 = new Icon(stream, SystemInformation.SmallIconSize);
		Icon? icon3 = tray.Icon;
		tray.Icon = (Icon)icon2.Clone();
		icon3?.Dispose();
		base.Icon = icon;
		base.TaskbarItemInfo.Overlay = null;
		base.TaskbarItemInfo.Description = "AWAC | " + key;
		iconState = key;
	}

	private static async Task<(int code, string output)> Run(string file, IEnumerable<string> args, int seconds)
	{
		using Process p = new Process
		{
			StartInfo = new ProcessStartInfo(file)
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true
			}
		};
		foreach (string arg in args)
		{
			p.StartInfo.ArgumentList.Add(arg);
		}
		if (SessionEnding) return (-1, "Windows is closing this session.");
		p.Start();
		Task<string> output = p.StandardOutput.ReadToEndAsync();
		Task<string> error = p.StandardError.ReadToEndAsync();
		using CancellationTokenSource timeout = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
		try
		{
			await p.WaitForExitAsync(timeout.Token);
		}
		catch
		{
			try
			{
				p.Kill(entireProcessTree: true);
			}
			catch
			{
			}
			throw;
		}
		await error;
		int exitCode = p.ExitCode;
		int item2 = exitCode;
		return (code: item2, output: await output);
	}

	private Task<(int code, string output)> Command(string command)
	{
		List<string> list = new List<string>
		{
			"-I",
			"-B",
			System.IO.Path.Combine(baseDir, "Client", "bridge.py"),
			"command", command
		};
		IEnumerable<string> args = list;
		int seconds = command == "ai-disable" || command == "ai-enable" ? 615 : (ModePresentation.IsModeAction(command) ? 375 : 105);
		return Run("C:\\Program Files\\HomeLab\\AWAC\\Runtime\\Scripts\\python.exe", args, seconds);
	}

	private static string S(JsonElement e, string key)
	{
		if (!e.TryGetProperty(key, out var value) || value.ValueKind != JsonValueKind.String)
		{
			return "Unavailable";
		}
		return value.GetString();
	}

	private Process? feed;
	private long lastVerified;
	private bool gpuBusy;

	private async Task SampleGpu()
	{
		if (gpuBusy || exiting || SessionEnding) return;
		gpuBusy = true;
		try { await Gpu(); }
		finally { gpuBusy = false; }
	}

	private void RequestSnapshot()
	{
		observationGeneration++;
		try { feed?.StandardInput.WriteLine(observationGeneration); }
		catch (IOException) { } // The next connection requests the same generation.
	}

	private async Task ReadFeed()
	{
		while (!exiting)
		{
			if (SessionEnding)
			{
				await Task.Delay(1000);
				continue;
			}
			using var process = new Process {
				StartInfo = new ProcessStartInfo(@"C:\Program Files\HomeLab\AWAC\Runtime\Scripts\python.exe") {
					UseShellExecute = false, CreateNoWindow = true,
					RedirectStandardOutput = true, RedirectStandardInput = true,
					StandardInputEncoding = new UTF8Encoding(false),
					ArgumentList = { "-I", "-B", "-u", System.IO.Path.Combine(baseDir, "Client", "bridge.py"), "stream" }
				}
			};
			try
			{
				process.Start();
				feed = process;
				RequestSnapshot();
				while (!exiting)
				{
					var line = await process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5));
					if (exiting) return;
					if (line == null) throw new EndOfStreamException();
					using var doc = JsonDocument.Parse(line);
					var frame = doc.RootElement;
					if (frame.GetProperty("generation").GetInt64() != observationGeneration) continue;
					ApplyFrame(frame);
				}
			}
			catch (Exception) { if (!exiting) Delayed(); }
			finally
			{
				if (feed == process)
				{
					feed = null;
					try { process.StandardInput.Close(); } catch (IOException) { }
					if (!exiting && !process.HasExited)
					{
						try { process.Kill(); } catch (InvalidOperationException) { }
					}
				}
			}
			if (!exiting) await Task.Delay(1000);
		}
	}

	private void Delayed()
	{
		gameMemory.Restore();
		ready = false;
		current = "Reconnecting";
		cancelLoadId = "";
		residencyCanChange = false;
		long age = (Environment.TickCount64 - lastVerified) / 1000;
		connection.Text = lastVerified == 0 ? "Waiting for controller" : $"Last verified {age}s ago";
		subtitle.Text = "Waiting for fresh controller data · controls locked";
		if (lastVerified == 0 || age >= 15)
		{
			current = "Disconnected";
			mode = "";
			aiPhase = "Unavailable";
			localLease = "Unavailable";
			lease.Text = "Training ownership unavailable";
			foreach (var value in details.Values) value.Text = "Unavailable";
			UpdateVersions("Unavailable", "Unavailable", false);
			UpdateResidency(default);
		}
		RefreshWorkloads();
		RefreshControls();
	}

	private void ApplyFrame(JsonElement rootElement)
	{
		if (!rootElement.GetProperty("verified").GetBoolean())
		{
			bool modelLive = rootElement.TryGetProperty("residency", out var model);
			if (modelLive)
			{
				ready = false;
				current = S(model, "state") switch
				{
					"loading" or "unloading" or "recovering" => "Model " + S(model, "state"),
					_ => "Partial status"
				};
				needsFreshObservation = false;
				verificationAction = "";
				UpdateResidency(rootElement);
				connection.Text = "Live model status  ·  " + DateTime.Now.ToString("HH:mm:ss");
				subtitle.Text = "Waiting for full controller status";
				RefreshControls();
				return;
			}
			Delayed();
			return;
		}
		lastVerified = Environment.TickCount64;
		current = S(rootElement, "state");
		mode = S(rootElement, "mode");
		localLease = S(rootElement, "localLease");
		ready = rootElement.GetProperty("ready").GetBoolean();
		needsFreshObservation = false;
		verificationAction = "";
		if (!sending && ready && modeFeedback.Text.StartsWith("Request acknowledged.", StringComparison.Ordinal))
			modeFeedback.Visibility = Visibility.Collapsed;
		var property = rootElement.GetProperty("details");
		UpdateVersions(S(property, "Backend version"), S(property, "Staged backend"), true);
		aiPhase = S(property, "AI availability");
		UpdateResidency(rootElement);
		foreach (var detail in details)
		{
			string key = detail.Key.Split(':').Last();
			detail.Value.Text = key == "AI availability" ? ModePresentation.AiLabel(mode, current, aiPhase, ready, sending ? pendingAction : "", needsFreshObservation) : S(property, key);
		}
		lease.Text = "Training ownership: " + localLease;
		subtitle.Text = ready && !sending ? "Verified controller state • " + S(property, "Transition") : "Transition or incomplete readiness • controls locked";
		connection.Text = "Live stream  ·  " + DateTime.Now.ToString("HH:mm:ss");
		if (last != current)
		{
			activity.Items.Insert(0, DateTime.Now.ToString("HH:mm:ss") + "  •  " + current);
			if (activity.Items.Count > 100) activity.Items.RemoveAt(100);
			last = current;
		}
		RefreshWorkloads();
		RefreshControls();
	}

	private void RefreshModePresentation()
	{
		string action = (sending ? pendingAction : "");
		bool flag = needsFreshObservation && ModePresentation.IsModeAction(verificationAction);
		bool flag2 = ModePresentation.IsBusy(current, action, flag);
		string text = ModePresentation.ModeLabel(current, action, flag);
		state.Text = text;
		if (sending || needsFreshObservation)
		{
			subtitle.Text = "Controller request in progress · controls locked until verified";
		}
		string text2;
		if (ModePresentation.UseRequestIcon(current, action))
		{
			text2 = RequestIcon(action);
		}
		else
		{
			bool flag3 = flag;
			if (flag3)
			{
				bool flag4;
				switch (current)
				{
				case "Normal":
				case "Maintenance":
				case "Training":
					flag4 = true;
					break;
				default:
					flag4 = false;
					break;
				}
				flag3 = flag4;
			}
			text2 = (flag3 ? "transition" : IconFor(current));
		}
		string icon = text2;
		SetIcon(icon);
		TextBlock textBlock = state;
		System.Windows.Media.Brush foreground;
		if (current == "Fault")
		{
			foreground = Red;
		}
		else
		{
			System.Windows.Media.Brush brush;
			if (flag2)
			{
				brush = Blue;
			}
			else
			{
				System.Windows.Media.Brush brush2;
				switch (current)
				{
				case "Normal":
					if (ready && !sending)
					{
						brush2 = Green;
						break;
					}
					goto default;
				case "Maintenance":
					brush2 = Amber;
					break;
				case "Training":
					brush2 = B("#B6A4FF");
					break;
				default:
					brush2 = Muted;
					break;
				}
				brush = brush2;
			}
			foreground = brush;
		}
		textBlock.Foreground = foreground;
		modeProgress.Visibility = ((!flag2) ? Visibility.Collapsed : Visibility.Visible);
		modeProgress.IsIndeterminate = flag2;
		modeProgressText.Visibility = modeProgress.Visibility;
		modeProgressText.Text = (flag2 ? ModePresentation.ProgressLabel(current, action, flag) : "");
		headerState.Text = ((current == "Fault") ? "Fault" : (sending ? "Request pending" : (needsFreshObservation ? "Verifying state" : (ready ? "Controller ready" : current))));
		headerState.Foreground = ((ready && !sending && !needsFreshObservation) ? Green : state.Foreground);
		tray.Text = ("AWAC | " + text).Substring(0, Math.Min(63, 7 + text.Length));
	}

	private static void SetEnabled(FrameworkElement control, bool enabled)
	{
		control.IsEnabled = enabled;
		control.Opacity = (enabled ? 1.0 : 0.48);
	}

	private void RefreshControls()
	{
		RefreshModePresentation();
		bool flag = needsFreshObservation && (ModePresentation.IsModeAction(verificationAction) || verificationAction.StartsWith("ai-", StringComparison.Ordinal));
		string text = ModePresentation.AiLabel(mode, current, aiPhase, ready, sending ? pendingAction : "", flag);
		aiStatus.Text = text;
		TextBlock textBlock = aiStatus;
		System.Windows.Media.Brush foreground;
		System.Windows.Media.Brush brush2;
		System.Windows.Media.Brush brush;
		bool flag2;
		switch (text)
		{
		case "Enabled":
			foreground = Green;
			break;
		case "Fault":
			brush2 = Red;
			goto IL_0155;
		case "Maintenance":
		case "Training":
		case "Disabled":
		case "Disabling":
		case "Enabling":
		case "Draining":
			flag2 = true;
			goto IL_0103;
		default:
			{
				flag2 = false;
				goto IL_0103;
			}
			IL_0103:
			if (flag2)
			{
				brush = Amber;
			}
			else
			{
				bool flag3;
				switch (text)
				{
				case "Restoring":
				case "Recovering":
				case "Verifying state":
					flag3 = true;
					break;
				default:
					flag3 = false;
					break;
				}
				brush = (flag3 ? Blue : Muted);
			}
			brush2 = brush;
			goto IL_0155;
			IL_0155:
			foreground = brush2;
			break;
		}
		textBlock.Foreground = foreground;
		if (details.TryGetValue("work:AI availability", out TextBlock value))
		{
			value.Text = text;
		}
		bool flag4 = !sending && !needsFreshObservation;
		string text2 = details["update:Ollama update"].Text;
		flag2 = ((text2 == "No transaction database" || text2 == "No pending intent") ? true : false);
		bool flag5 = flag2;
		string text3 = details["work:Training lease"].Text;
		bool gate = flag4 && ready && flag5 && (liveBackend != "R11" || aiPhase == "Enabled");
		bool flag6 = localLease == "None" && text3 == "None recorded";
		string[] array = new string[4] { "normal", "maintenance", "acquire", "release" };
		foreach (string text4 in array)
		{
			SetEnabled(commands[text4], ModePresentation.ModeActionAllowed(text4, mode, gate, localLease, text3));
		}
		bool flag7 = ModePresentation.NormalReady(mode, current, ready, flag4);
		bool flag8 = ModePresentation.AiRetry(mode, current, aiPhase, flag4);
		bool flag9 = liveBackend == "R11" && flag6 && flag5 && (flag7 || flag8);
		FrameworkElement control = commands["ai-disable"];
		flag2 = flag9;
		if (flag2)
		{
			text2 = aiPhase;
			bool flag3 = ((text2 == "Enabled" || text2 == "Disabling") ? true : false);
			flag2 = flag3;
		}
		SetEnabled(control, flag2);
		control = commands["ai-enable"];
		flag2 = flag9;
		if (flag2)
		{
			text2 = aiPhase;
			bool flag3 = ((text2 == "Disabled" || text2 == "Enabling") ? true : false);
			flag2 = flag3;
		}
		SetEnabled(control, flag2);
		bool flag10 = liveBackend == "R11" && flag6 && flag5 && flag7 && aiPhase == "Enabled" && residencyCanChange;
		bool canCancel = flag4 && cancelLoadId != "";
		SetEnabled(gameButton, flag10 && !canCancel && gameControls.Visibility == Visibility.Visible);
		SetEnabled(qwenButton, canCancel ? qwenActive : flag10 && (!gameBlocked || residencyWillUnload) && (!residencyWillUnload || qwenActive));
		SetEnabled(residencyButton, !qwenActive && (canCancel ? !cancelRoleplay : flag10 && (!gameBlocked || residencyWillUnload) && (!residencyWillUnload || !roleplayUnload)));
		SetEnabled(qwenContext, !gameBlocked && !canCancel && qwenButton.IsEnabled && (!residencyWillUnload || liveContext != 0));
		SetEnabled(residencyContext, !gameBlocked && !canCancel && residencyButton.IsEnabled && (!residencyWillUnload || liveContext != 0));
		SetEnabled(roleplayButton, canCancel ? cancelRoleplay : flag10 && (!gameBlocked || residencyWillUnload) && rpControls.Visibility == Visibility.Visible && (!residencyWillUnload || roleplayUnload));
		SetEnabled(draftSelector, !canCancel && roleplayButton.IsEnabled && !residencyWillUnload);
		if (mode == "maintenance" || mode == "training" || ModePresentation.IsModeAction(sending ? pendingAction : "") || ModePresentation.IsTransition(current) || flag)
		{
			residencyStatus.Text = "Model controls unavailable · " + text;
			residencyProgress.Visibility = Visibility.Collapsed;
			residencyProgress.IsIndeterminate = false;
		}
		else if (needsFreshObservation && verificationAction.StartsWith("residency-", StringComparison.Ordinal))
		{
			residencyStatus.Text = "Checking model residency…";
			residencyProgress.Visibility = Visibility.Visible;
			residencyProgress.IsIndeterminate = true;
		}
	}

	private void UpdateResidency(JsonElement observation)
	{
		gameBlocked = gameOverride = false;
		gameControls.Visibility = Visibility.Collapsed;
		residencyCanChange = false;
		cancelLoadId = "";
		residencyWillUnload = false;
		qwenActive = false;
		qwenControls.Visibility = Visibility.Collapsed;
		liveContext = 0;
		roleplayUnload = false;
		if (observation.ValueKind != JsonValueKind.Object || !observation.TryGetProperty("residency", out var value) || value.ValueKind != JsonValueKind.Object)
		{
			gameMemory.Restore();
			residencyContext.Visibility = Visibility.Visible;
			rpControls.Visibility = Visibility.Visible;
			residencyButton.Content = "Load 27B";
			roleplayButton.Content = "Load 12B";
			residencyStatus.Text = "Model status unavailable";
			residencyProgress.Visibility = Visibility.Collapsed;
			residencyProgress.IsIndeterminate = false;
			return;
		}
		string text = S(value, "state");
		string? games = value.TryGetProperty("game_name", out var game) && game.ValueKind == JsonValueKind.String ? game.GetString() : null;
		gameMemory.Update(games);
		if (games != null)
		{
			gameOverride = value.TryGetProperty("game_override", out var enabled) && enabled.ValueKind == JsonValueKind.True;
			gameBlocked = !gameOverride;
			bool eligible = value.TryGetProperty("game_can_override", out var allowed) && allowed.ValueKind == JsonValueKind.True;
			gameControls.Visibility = Visibility.Visible;
			gameButton.Visibility = eligible ? Visibility.Visible : Visibility.Collapsed;
			gameButton.Content = gameOverride ? "Restore protection" : "Allow large models";
			gameStatus.Foreground = gameOverride ? Green : Muted;
			gameStatus.Text = $"Game Mode · {games}\n" + (gameOverride
				? "Large models allowed this session. Memory limits remain active."
				: "New 12B, 27B and 35B loads paused to save GPU memory.");
		}
		string text2 = S(value, "action");
		string text3 = S(value, "profile");
		bool flag = ((text3 == "rp" || text3 == "rp-intel") ? true : false);
		bool flag2 = flag;
		bool flag3 = S(value, "target") == "rp";
		cancelRoleplay = flag3;
		if (value.TryGetProperty("qwen4_available", out var available) && available.ValueKind == JsonValueKind.True)
		{
			qwenControls.Visibility = Visibility.Visible;
			qwenActive = value.TryGetProperty("qwen4", out var qwen) && qwen.ValueKind == JsonValueKind.True;
		}
		if (text == "loading" && value.TryGetProperty("cancel_id", out var id))
		{
			cancelLoadId = id.GetString() ?? "";
		}
		JsonElement value2;
		bool flag4 = value.TryGetProperty("rp_selection", out value2) && value2.ValueKind == JsonValueKind.True;
		residencyWillUnload = text2 == "unload";
		roleplayUnload = residencyWillUnload && (flag2 || (text3 != "large" && flag3));
		flag = ((text2 == "load" || text2 == "unload") ? true : false);
		residencyCanChange = flag && value.GetProperty("can_change").GetBoolean();
		residencyContext.Visibility = ((!value.TryGetProperty("context_selection", out var value3) || value3.ValueKind != JsonValueKind.True) ? Visibility.Collapsed : Visibility.Visible);
		WrapPanel wrapPanel = rpControls;
		flag = flag4;
		if (!flag)
		{
			string text4 = mode;
			bool flag5 = ((text4 == "maintenance" || text4 == "training") ? true : false);
			flag = flag5;
		}
		wrapPanel.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		qwenButton.Content = qwenActive && cancelLoadId != "" ? "Cancel load" : (qwenActive && residencyWillUnload ? "Unload 35B" : "Load 35B");
		residencyButton.Content = qwenActive ? "Load 27B" : cancelLoadId != "" && !cancelRoleplay ? "Cancel load" : ((residencyWillUnload && !roleplayUnload) ? "Unload 27B" : "Load 27B");
		roleplayButton.Content = cancelLoadId != "" && cancelRoleplay ? "Cancel load" : (roleplayUnload ? "Unload 12B" : "Load 12B");
		string text5 = text3 switch
		{
			"rp" => "RTX 3090 · 12B + 4B",
			"rp-intel" => "RTX 3090 · 12B / Intel · 4B",
			"compact" => "RTX 3090 · 4B (4K)",
			"large" when qwenActive => "RTX 3090 · Qwen4 35B / Intel · 4B",
			"large" when value.TryGetProperty("compact_4b", out var compact) && compact.ValueKind == JsonValueKind.True
				=> "RTX 3090 · 27B + 4B (4K)",
			"large" => "RTX 3090 · 27B / Intel · 4B", 
			"normal" => "RTX 3090 · 4B", 
			"intel" => "Intel · 4B", 
			_ => "", 
		};
		if ((!(text == "unloaded") && !(text == "loaded")) || 1 == 0)
		{
			text5 = "";
		}
		string text6 = "";
		if ((flag2 || flag3) && value.TryGetProperty("draft", out var value4))
		{
			int @int = value4.GetInt32();
			text6 = ((@int == 0) ? "Standard" : $"MTP {@int}");
			if (@int >= 0 && @int < draftSelector.Items.Count)
			{
				draftSelector.SelectedIndex = @int;
			}
		}
		string text7 = ((flag3 || flag2) ? "12B" : qwenActive ? "35B" : "27B");
		string text8 = ((flag4 && text == "unloaded") ? "" : (text7 + " " + text));
		string text9 = ((text == "loaded") ? "Unload before switching models." : "");
		JsonElement value5;
		string text10 = (value.TryGetProperty("stage", out value5) ? (value5.GetString() ?? "") : "");
		var stage = text10.Split(':', 2);
		if (stage[0] is "restore" or "rollback")
		{
			text8 = "";
			text6 = "";
		}
		if (stage.Length == 2)
		{
			if (qwenActive && stage[1] == "rtx-27b")
			{
				stage[1] = "Qwen4 35B";
			}
			text10 = stage[0] switch
			{
				"drain" => "Waiting for active requests",
				"load" => "Loading " + stage[1],
				"verify" => "Verifying " + stage[1],
				"route" => "Switching to " + stage[1],
				"release" => "Releasing " + stage[1],
				"rollback" => "Restoring 4B",
				"restore" => "Restoring normal placement",
				_ => text10
			};
		}
		JsonElement value6;
		string text11 = (value.TryGetProperty("blocker", out value6) ? (value6.GetString() ?? "") : "");
		JsonElement value7;
		string text12 = (value.TryGetProperty("elapsed_seconds", out value7) ? $" · {value7.GetDouble():0}s" : "");
		JsonElement value8;
		string text13 = (value.TryGetProperty("context", out value8) && text8 != "" ? $"{value8.GetInt32() / 1024}K" : "");
		if (text3 == "large" && text == "loaded")
		{
			if (value.TryGetProperty("quick_context", out var quick) && quick.ValueKind == JsonValueKind.True)
			{
				liveContext = value8.GetInt32();
			}
			if (text13 == "64K")
			{
				(qwenActive ? qwen64 : context64).IsChecked = true;
			}
			if (text13 == "128K")
			{
				(qwenActive ? qwen128 : context128).IsChecked = true;
			}
		}
		residencyStatus.Text = string.Join(" · ", new string[7] { text5, text8, text13, text6, text10, text11, text9 }.Where((string value10) => !string.IsNullOrWhiteSpace(value10))) + text12;
		switch (text)
		{
		case "loading":
		case "unloading":
		case "recovering":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag)
		{
			residencyProgress.Visibility = Visibility.Visible;
			residencyProgress.IsIndeterminate = !value.TryGetProperty("progress", out var value9);
			if (!residencyProgress.IsIndeterminate)
			{
				residencyProgress.Value = value9.GetDouble();
				residencyStatus.Text += $" · {residencyProgress.Value:0.#}%";
			}
			residencyCanChange = false;
		}
		else
		{
			residencyProgress.Visibility = Visibility.Collapsed;
			residencyProgress.IsIndeterminate = false;
		}
	}

	private async Task ChangeContext(int context)
	{
		if (sending || !(qwenActive ? qwenContext : residencyContext).IsEnabled || liveContext == 0 || liveContext == context)
		{
			return;
		}
		await SendResidency(context == 65536 ? "residency-context-64k" : "residency-context-128k");
	}

	private async Task RequestResidency(bool roleplay, bool qwen = false)
	{
		if (sending || !(roleplay ? roleplayButton : qwen ? qwenButton : residencyButton).IsEnabled)
		{
			return;
		}
		string action;
		if (cancelLoadId != "")
		{
			await SendResidency("residency-cancel-" + cancelLoadId);
			return;
		}
		if (residencyWillUnload)
		{
			action = "residency-unload";
		}
		else if (qwen)
		{
			action = qwen64.IsChecked == true ? "residency-load-qwen4-64k" : "residency-load-qwen4";
		}
		else if (roleplay)
		{
			int selectedIndex = draftSelector.SelectedIndex;
			if (selectedIndex < 0 || selectedIndex > 4)
			{
				return;
			}
			action = ((selectedIndex == 0) ? "residency-load-rp" : $"residency-load-rp-mtp{selectedIndex}");
		}
		else
		{
			action = ((residencyContext.Visibility != Visibility.Visible) ? "residency-load" : ((context128.IsChecked == true) ? "residency-load-128k" : "residency-load-64k"));
		}
		await SendResidency(action);
	}

	private async Task SendResidency(string action)
	{
		pendingAction = action;
		sending = true;
		RequestSnapshot();
		residencyFeedback.Visibility = Visibility.Collapsed;
		RefreshControls();
		try
		{
			(int, string) tuple = await Command(pendingAction);
			using JsonDocument jsonDocument = JsonDocument.Parse(tuple.Item2);
			if (tuple.Item1 != 0 || !jsonDocument.RootElement.GetProperty("ok").GetBoolean())
			{
				residencyFeedback.Foreground = Red;
				residencyFeedback.Text = S(jsonDocument.RootElement, "message");
				residencyFeedback.Visibility = Visibility.Visible;
			}
		}
		catch
		{
			residencyFeedback.Foreground = Red;
			residencyFeedback.Text = "Request outcome unknown. Check live residency before retrying.";
			residencyFeedback.Visibility = Visibility.Visible;
		}
		finally
		{
			needsFreshObservation = true;
			verificationAction = pendingAction;
			sending = false;
			pendingAction = "";
			RefreshControls();
			RequestSnapshot();
		}
	}

	private async Task Request(string action)
	{
		if (sending || !commands[action].IsEnabled || System.Windows.MessageBox.Show(this, (action == "ai-disable") ? "Disable AI inference, drain existing requests, unload approved models and suspend AI producers? HEVC and WhisperSubs are not changed." : ((action == "ai-enable") ? "Restore AWAC-owned AI resources? This does not explicitly load a model." : ("Request " + action + " through AWAC? This may drain or restore managed workloads. Never bypass an active lease.")), "Confirm controller request", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes || sending || !commands[action].IsEnabled)
		{
			return;
		}
		sending = true;
		pendingAction = action;
		RequestSnapshot();
		modeFeedback.Visibility = Visibility.Collapsed;
		RefreshControls();
		try
		{
			(int, string) tuple = await Command(action);
			using JsonDocument jsonDocument = JsonDocument.Parse(tuple.Item2);
			JsonElement value;
			bool flag = tuple.Item1 == 0 && jsonDocument.RootElement.TryGetProperty("ok", out value) && value.ValueKind == JsonValueKind.True;
			modeFeedback.Foreground = (flag ? Muted : Red);
			modeFeedback.Text = (flag ? "Request acknowledged. Verifying live controller state." : "Request not confirmed. Inspect the live state before retrying.");
			modeFeedback.Visibility = Visibility.Visible;
		}
		catch
		{
			modeFeedback.Foreground = Red;
			modeFeedback.Text = "Outcome unknown. Inspect live state before retrying.";
			modeFeedback.Visibility = Visibility.Visible;
		}
		finally
		{
			needsFreshObservation = true;
			verificationAction = pendingAction;
			sending = false;
			pendingAction = "";
			RefreshControls();
			RequestSnapshot();
		}
	}

	private static class GpuSensor
	{
		[StructLayout(LayoutKind.Sequential)]
		private struct Memory { public ulong Total, Free, Used; }

		[StructLayout(LayoutKind.Sequential)]
		private struct Usage { public uint Gpu, Memory; }

		[DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
		private static extern int nvmlInit_v2();
		[DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
		private static extern int nvmlShutdown();
		[DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
		private static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);
		[DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
		private static extern int nvmlDeviceGetUtilizationRates(IntPtr device, out Usage rates);
		[DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
		private static extern int nvmlDeviceGetMemoryInfo(IntPtr device, out Memory memory);
		[DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
		private static extern int nvmlDeviceGetPowerUsage(IntPtr device, out uint milliwatts);
		[DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
		private static extern int nvmlDeviceGetTemperature(IntPtr device, uint sensor, out uint degrees);

		internal static double[] Read()
		{
			if (nvmlInit_v2() != 0) throw new InvalidOperationException();
			try
			{
				if (nvmlDeviceGetHandleByIndex_v2(0, out var device) != 0 ||
					nvmlDeviceGetUtilizationRates(device, out var rates) != 0 ||
					nvmlDeviceGetMemoryInfo(device, out var memory) != 0 ||
					nvmlDeviceGetPowerUsage(device, out var power) != 0 ||
					nvmlDeviceGetTemperature(device, 0, out var temperature) != 0)
					throw new InvalidOperationException();
				return new double[] { rates.Gpu, memory.Used / 1073741824.0, power / 1000.0, temperature };
			}
			finally { nvmlShutdown(); }
		}
	}

	private async Task Gpu()
	{
		if (exiting || Dispatcher.HasShutdownStarted || System.Windows.Application.Current == null) return;
		try
		{
			double[] array = await Task.Run(GpuSensor.Read);
			for (int num = 0; num < 4; num++)
			{
				(TextBlock, Canvas, Queue<double>, double, System.Windows.Media.Brush) tuple = graphs[num];
				tuple.Item1.Text = array[num].ToString("0.0", CultureInfo.InvariantCulture) + (new string[4] { " %", " GiB", " W", " °C" })[num];
				tuple.Item3.Enqueue(array[num]);
				while (tuple.Item3.Count > 60)
				{
					tuple.Item3.Dequeue();
				}
				tuple.Item2.Children.Clear();
				double num2 = Math.Max(1.0, tuple.Item2.ActualWidth);
				double height = tuple.Item2.Height;
				double[] array2 = new double[3] { 0.25, 0.5, 0.75 };
				foreach (double num4 in array2)
				{
					tuple.Item2.Children.Add(new Line
					{
						X1 = 0.0,
						X2 = num2,
						Y1 = height * num4,
						Y2 = height * num4,
						Stroke = B("#2B3949"),
						StrokeThickness = 1.0,
						StrokeDashArray = new DoubleCollection { 3.0, 4.0 }
					});
				}
				Polyline polyline = new Polyline
				{
					Stroke = tuple.Item5,
					StrokeThickness = 1.8,
					StrokeLineJoin = PenLineJoin.Round
				};
				int num5 = 60 - tuple.Item3.Count;
				foreach (double item in tuple.Item3)
				{
					polyline.Points.Add(new Point(num2 * (double)num5++ / 59.0, height * (1.0 - Math.Clamp(item / tuple.Item4, 0.0, 1.0))));
				}
				if (polyline.Points.Count > 1)
				{
					Polygon polygon = new Polygon
					{
						Fill = tuple.Item5,
						Opacity = 0.1
					};
					PointCollection points = polygon.Points;
					Point val = polyline.Points[0];
					points.Add(new Point(val.X, height));
					foreach (Point point in polyline.Points)
					{
						polygon.Points.Add(point);
					}
					PointCollection points2 = polygon.Points;
					val = polyline.Points[polyline.Points.Count - 1];
					points2.Add(new Point(val.X, height));
					tuple.Item2.Children.Add(polygon);
				}
				tuple.Item2.Children.Add(polyline);
			}
		}
		catch
		{
			foreach (var graph in graphs)
			{
				graph.value.Text = "Unavailable";
				graph.history.Clear();
				graph.plot.Children.Clear();
			}
		}
	}
}
