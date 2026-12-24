using System.Diagnostics;
using System.Runtime.InteropServices;

namespace FuSan21.ZoomPlugin.Zoom.Uia;

internal sealed record ZoomWindow(nint Handle, string ClassName, int ProcessId, bool Visible, bool Minimised);

[StructLayout(LayoutKind.Sequential)]
internal struct NativePoint
{
	public int X;
	public int Y;
}

internal static unsafe partial class NativeMethods
{
	private const nint PerMonitorAwareV2 = -4;
	private const uint RootAncestor = 2;
	private const int SwapButton = 23;
	private const uint InputMouse = 0;
	private const int VirtualLeft = 76;
	private const int VirtualTop = 77;
	private const int VirtualWidth = 78;
	private const int VirtualHeight = 79;

	/// <summary>Move, absolute, over all monitors.</summary>
	private const uint MoveOnVirtualDesktop = 0x0001 | 0x8000 | 0x4000;

	/// <summary>Mouse buttons, Shift, Ctrl, Alt and the Windows keys.</summary>
	private static readonly int[] _busyKeys = [0x01, 0x02, 0x04, 0x05, 0x06, 0x10, 0x11, 0x12, 0x5B, 0x5C];

	public static void UseRealPixels() => SetThreadDpiAwarenessContext(PerMonitorAwareV2);

	public static HashSet<int> ZoomProcessIds()
	{
		var ids = new HashSet<int>();
		foreach (var process in Process.GetProcessesByName("Zoom"))
		{
			using (process)
			{
				ids.Add(process.Id);
			}
		}

		return ids;
	}

	/// <summary>All top-level and child windows of the given processes, in z-order.</summary>
	public static List<ZoomWindow> WindowsOf(IReadOnlySet<int> processIds)
	{
		var search = new Search(processIds);
		var handle = GCHandle.Alloc(search);
		try
		{
			if (EnumWindows(&OnTopLevelWindow, GCHandle.ToIntPtr(handle)) == 0)
			{
				// An incomplete list must not look like a closed meeting.
				throw new ZoomAutomationException("Windows could not list the open windows.");
			}
		}
		finally
		{
			handle.Free();
		}

		return search.Found;
	}

	public static bool IsInputHeld() => Array.Exists(_busyKeys, key => (GetAsyncKeyState(key) & 0x8000) != 0);

	public static bool IsPointIn(NativePoint point, nint window)
	{
		var under = WindowFromPoint(point);
		return under != 0 && GetAncestor(under, RootAncestor) == GetAncestor(window, RootAncestor);
	}

	/// <summary>Sends Escape to one window only. It does not touch the keyboard or the focus.</summary>
	public static void SendEscape(nint window)
	{
		_ = PostMessageW(window, 0x0100, 0x1B, 0x00010001);
		_ = PostMessageW(window, 0x0101, 0x1B, unchecked((nint)0xC0010001));
	}

	/// <summary>Moves to a point and clicks the primary button there, as one input. False when Windows refused it.</summary>
	public static bool ClickAt(NativePoint point)
	{
		var (left, top) = (GetSystemMetrics(VirtualLeft), GetSystemMetrics(VirtualTop));
		var (width, height) = (GetSystemMetrics(VirtualWidth), GetSystemMetrics(VirtualHeight));
		if (width <= 1 || height <= 1)
		{
			return false;
		}

		var swapped = GetSystemMetrics(SwapButton) != 0;
		Span<Input> inputs =
		[
			new Input
			{
				Type = InputMouse,
				X = (int)Math.Round((point.X - left) * 65535.0 / (width - 1)),
				Y = (int)Math.Round((point.Y - top) * 65535.0 / (height - 1)),
				Flags = MoveOnVirtualDesktop,
			},
			new Input { Type = InputMouse, Flags = swapped ? 0x0008u : 0x0002u },
			new Input { Type = InputMouse, Flags = swapped ? 0x0010u : 0x0004u },
		];
		fixed (Input* first = inputs)
		{
			return SendInput((uint)inputs.Length, first, sizeof(Input)) == inputs.Length;
		}
	}

	[LibraryImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool IsWindow(nint window);

	[LibraryImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool GetCursorPos(out NativePoint point);

	[LibraryImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	public static partial bool SetCursorPos(int x, int y);

	[UnmanagedCallersOnly]
	private static int OnTopLevelWindow(nint window, nint state)
	{
		var search = (Search)GCHandle.FromIntPtr(state).Target!;
		if (search.Add(window))
		{
			_ = EnumChildWindows(window, &OnChildWindow, state);
		}

		return 1;
	}

	[UnmanagedCallersOnly]
	private static int OnChildWindow(nint window, nint state)
	{
		((Search)GCHandle.FromIntPtr(state).Target!).Add(window);
		return 1;
	}

	private sealed class Search(IReadOnlySet<int> processIds)
	{
		public List<ZoomWindow> Found { get; } = [];

		public bool Add(nint window)
		{
			_ = GetWindowThreadProcessId(window, out var processId);
			if (!processIds.Contains(processId))
			{
				return false;
			}

			Span<char> name = stackalloc char[256];
			fixed (char* buffer = name)
			{
				var length = GetClassNameW(window, buffer, name.Length);
				Found.Add(new ZoomWindow(window, name[..length].ToString(), processId, IsWindowVisible(window), IsIconic(window)));
			}

			return true;
		}
	}

	// The 64-bit INPUT layout; the plugin only targets win-x64.
	[StructLayout(LayoutKind.Explicit, Size = 40)]
	private struct Input
	{
		[FieldOffset(0)] public uint Type;
		[FieldOffset(8)] public int X;
		[FieldOffset(12)] public int Y;
		[FieldOffset(20)] public uint Flags;
	}

	[LibraryImport("user32.dll")]
	private static partial int EnumWindows(delegate* unmanaged<nint, nint, int> callback, nint state);

	[LibraryImport("user32.dll")]
	private static partial int EnumChildWindows(nint parent, delegate* unmanaged<nint, nint, int> callback, nint state);

	[LibraryImport("user32.dll")]
	private static partial int GetClassNameW(nint window, char* name, int capacity);

	[LibraryImport("user32.dll")]
	private static partial uint GetWindowThreadProcessId(nint window, out int processId);

	[LibraryImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool IsWindowVisible(nint window);

	[LibraryImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static partial bool IsIconic(nint window);

	[LibraryImport("user32.dll")]
	private static partial nint WindowFromPoint(NativePoint point);

	[LibraryImport("user32.dll")]
	private static partial nint GetAncestor(nint window, uint flags);

	[LibraryImport("user32.dll")]
	private static partial int PostMessageW(nint window, uint message, nint wParam, nint lParam);

	[LibraryImport("user32.dll")]
	private static partial short GetAsyncKeyState(int key);

	[LibraryImport("user32.dll")]
	private static partial int GetSystemMetrics(int index);

	[LibraryImport("user32.dll")]
	private static partial uint SendInput(uint count, Input* inputs, int size);

	[LibraryImport("user32.dll")]
	private static partial nint SetThreadDpiAwarenessContext(nint context);
}
