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

	private bool _contentLoaded;

	protected override void OnStartup(StartupEventArgs e)
	{
		base.OnStartup(e);
		instance = new Mutex(initiallyOwned: true, "Local\\AWAC.Native.ControlCenter", out var createdNew);
		if (!createdNew)
		{
			Shutdown();
			return;
		}
		Window window = (base.MainWindow = new Dashboard());
		Dashboard dashboard = (Dashboard)window;
		if (!Array.Exists(e.Args, (string a) => a == "--tray"))
		{
			if (Array.Exists(e.Args, (string a) => a == "--minimized"))
			{
				dashboard.WindowState = WindowState.Minimized;
			}
			dashboard.Show();
		}
	}

	protected override void OnExit(ExitEventArgs e)
	{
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
