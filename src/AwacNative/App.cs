using System;
using System.CodeDom.Compiler;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;

namespace AwacNative;

public class App : Application
{
	private Mutex? instance;
	private System.Windows.Forms.NotifyIcon? idleTray;
	private EventWaitHandle? activation;
	private RegisteredWaitHandle? listener;

	private bool _contentLoaded;

	protected override void OnStartup(StartupEventArgs e)
	{
		base.OnStartup(e);
		instance = new Mutex(initiallyOwned: true, "Local\\AWAC.Native.ControlCenter", out var createdNew);
		bool tray = Array.Exists(e.Args, a => a == "--tray");
		bool minimized = Array.Exists(e.Args, a => a == "--minimized");
		activation = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\AWAC.Native.Open");
		if (!createdNew)
		{
			if (!tray && !minimized) activation.Set();
			Shutdown();
			return;
		}
		listener = ThreadPool.RegisterWaitForSingleObject(activation, (_, _) =>
			Dispatcher.BeginInvoke(new Action(OpenDashboard)), null, Timeout.Infinite, false);
		using var options = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Dashboard.OptionsKey);
		if (tray && options?.GetValue("LiveTray") is not 1)
		{
			using var stream = Dashboard.OpenIcon("awac");
			idleTray = new System.Windows.Forms.NotifyIcon {
				Icon = new System.Drawing.Icon(stream, System.Windows.Forms.SystemInformation.SmallIconSize),
				Text = "AWAC | Open to refresh model status",
				ContextMenuStrip = new System.Windows.Forms.ContextMenuStrip()
			};
			idleTray.ContextMenuStrip.Items.Add("Open dashboard", null, (_, _) => OpenDashboard());
			idleTray.ContextMenuStrip.Items.Add("Exit application", null, (_, _) => Shutdown());
			idleTray.DoubleClick += (_, _) => OpenDashboard();
			idleTray.Visible = true;
			return;
		}
		var dashboard = new Dashboard();
		if (minimized) dashboard.WindowState = WindowState.Minimized;
		if (!tray) dashboard.Show();
	}

	private void ReleaseTray()
	{
		if (idleTray == null) return;
		idleTray.Visible = false;
		idleTray.Icon?.Dispose();
		idleTray.ContextMenuStrip?.Dispose();
		idleTray.Dispose();
		idleTray = null;
	}

	private void OpenDashboard()
	{
		ReleaseTray();
		var dashboard = MainWindow as Dashboard ?? new Dashboard();
		dashboard.ShowDashboard();
	}

	protected override void OnExit(ExitEventArgs e)
	{
		listener?.Unregister(null);
		activation?.Dispose();
		ReleaseTray();
		instance?.Dispose();
		base.OnExit(e);
	}

	[DebuggerNonUserCode]
	[GeneratedCode("PresentationBuildTasks", "8.0.34.0")]
	public void InitializeComponent()
	{
		if (!_contentLoaded)
		{
			_contentLoaded = true;
			Uri resourceLocator = new Uri("/AWAC;component/app.xaml", UriKind.Relative);
			Application.LoadComponent(this, resourceLocator);
		}
	}

	[STAThread]
	[DebuggerNonUserCode]
	[GeneratedCode("PresentationBuildTasks", "8.0.34.0")]
	public static void Main()
	{
		if (Array.Exists(Environment.GetCommandLineArgs(), (string a) => a == "--verify-ui-theme"))
		{
			string path = Path.Combine(AppContext.BaseDirectory, "ui-theme-check.txt");
			try
			{
				ResidencyTheme.Verify();
				ModePresentation.Verify();
				File.WriteAllText(path, "PASS: dark dropdown, progress templates and operating-mode presentation");
				Environment.ExitCode = 0;
				return;
			}
			catch (Exception ex)
			{
				File.WriteAllText(path, ex.ToString());
				Environment.ExitCode = 1;
				return;
			}
		}
		App app = new App();
		app.InitializeComponent();
		app.Run();
	}
}
