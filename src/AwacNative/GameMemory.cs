using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace AwacNative;

internal sealed class GameMemory
{
	private const int Query = 0x1000, SetInfo = 0x0200, Synchronize = 0x100000;
	private const int MemoryPriority = 0, Low = 2;
	private static readonly HashSet<string> Background = new(StringComparer.OrdinalIgnoreCase)
	{
		"opera", "Discord", "ChatGPT", "steamwebhelper", "wallpaper64"
	};

	private readonly Dictionary<int, (SafeProcessHandle Handle, int Original)> changed = new();
	private long nextScan;

	// Use the controller's game list, including concurrent games, on each residency frame.
	public void Update(string? games)
	{
		if (string.IsNullOrEmpty(games) || !GameFocused(games))
		{
			Restore();
			return;
		}
		if (Environment.TickCount64 < nextScan) return;
		nextScan = Environment.TickCount64 + 10_000;
		foreach (var (pid, saved) in changed)
		{
			if (WaitForSingleObject(saved.Handle, 0) != 0) continue;
			saved.Handle.Dispose();
			changed.Remove(pid);
		}

		Process[] processes;
		try { processes = Process.GetProcesses(); }
		catch (Win32Exception) { return; }
		using var desktop = Process.GetCurrentProcess();
		int session = desktop.SessionId;
		foreach (var process in processes)
		{
			using (process)
			{
				if (changed.ContainsKey(process.Id) || !Background.Contains(process.ProcessName) || process.SessionId != session)
					continue;
				var handle = OpenProcess(Query | SetInfo | Synchronize, false, process.Id);
				if (!handle.IsInvalid && Background.Contains(ImageName(handle)) &&
					GetProcessInformation(handle, MemoryPriority, out int original, sizeof(int)) && original > Low &&
					SetProcessInformation(handle, MemoryPriority, Low, sizeof(int)))
				{
					// Keep the handle so PID reuse cannot redirect restoration to another app.
					changed.Add(process.Id, (handle, original));
				}
				else handle.Dispose();
			}
		}
	}

	public void Restore()
	{
		nextScan = 0;
		foreach (var (handle, original) in changed.Values)
		{
			if (GetProcessInformation(handle, MemoryPriority, out int current, sizeof(int)) && current == Low)
				SetProcessInformation(handle, MemoryPriority, original, sizeof(int));
			handle.Dispose();
		}
		changed.Clear();
	}

	private static bool GameFocused(string games)
	{
		if (GetWindowThreadProcessId(GetForegroundWindow(), out int pid) == 0) return false;
		using var handle = OpenProcess(Query, false, pid);
		return !handle.IsInvalid && games.Split(", ").Contains(ImageName(handle), StringComparer.OrdinalIgnoreCase);
	}

	private static string ImageName(SafeProcessHandle handle)
	{
		int size = 1024;
		var path = new StringBuilder(size);
		return QueryFullProcessImageName(handle, 0, path, ref size) ? Path.GetFileNameWithoutExtension(path.ToString()) : "";
	}

	[DllImport("user32.dll")]
	private static extern nint GetForegroundWindow();
	[DllImport("user32.dll")]
	private static extern uint GetWindowThreadProcessId(nint window, out int pid);
	[DllImport("kernel32.dll")]
	private static extern SafeProcessHandle OpenProcess(int access, bool inherit, int pid);
	[DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
	private static extern bool QueryFullProcessImageName(SafeProcessHandle handle, int flags, StringBuilder path, ref int size);
	[DllImport("kernel32.dll")]
	private static extern uint WaitForSingleObject(SafeProcessHandle handle, uint milliseconds);
	[DllImport("kernel32.dll")]
	private static extern bool GetProcessInformation(SafeProcessHandle handle, int kind, out int value, int size);
	[DllImport("kernel32.dll")]
	private static extern bool SetProcessInformation(SafeProcessHandle handle, int kind, in int value, int size);
}
