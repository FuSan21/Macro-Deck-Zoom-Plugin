namespace FuSan21.ZoomPlugin.Zoom.Uia;

internal readonly record struct ScreenRectangle(int Left, int Top, int Right, int Bottom)
{
	public NativePoint Center => new() { X = (Left + Right) / 2, Y = (Top + Bottom) / 2 };

	public bool Contains(NativePoint point) => point.X >= Left && point.X < Right && point.Y >= Top && point.Y < Bottom;
}

/// <summary>The real mouse, replaced in tests.</summary>
internal interface IMouse
{
	/// <summary>A mouse button or modifier key is held down.</summary>
	bool IsBusy { get; }

	NativePoint? Position { get; }

	bool MoveTo(NativePoint point);

	/// <summary>The window, or a part of it, is the one that would receive a click at the point.</summary>
	bool IsOver(NativePoint point, nint window);

	/// <summary>Moves to the point and clicks there as one input, so no other movement can come between.</summary>
	bool ClickAt(NativePoint point);
}

/// <summary>Clicks Zoom's "Stop share" button, and nothing else.</summary>
internal static class ShareClicker
{
	/// <param name="findButton">Reads the button's current rectangle, or null when it is not there.</param>
	/// <param name="settle">Waits until Zoom has handled the click, which it places by the cursor.</param>
	public static StopShareOutcome Click(IMouse mouse, nint window, Func<ScreenRectangle?> findButton, Action settle)
	{
		if (mouse.IsBusy)
		{
			return StopShareOutcome.UserBusy;
		}

		if (findButton() is not { } button)
		{
			return StopShareOutcome.ToolbarHidden;
		}

		if (mouse.Position is not { } before)
		{
			return StopShareOutcome.InputRefused;
		}

		var target = button.Center;
		try
		{
			if (!mouse.MoveTo(target) || !IsAt(target))
			{
				return StopShareOutcome.InputRefused;
			}

			// The toolbar slides, so the button is read again now that the pointer is on it.
			if (findButton() is not { } again || !again.Contains(target))
			{
				return StopShareOutcome.Covered;
			}

			// Reading takes time in which the user can move the mouse. Nothing slow may follow these checks.
			if (mouse.IsBusy || !IsAt(target))
			{
				return StopShareOutcome.UserBusy;
			}

			if (!mouse.IsOver(target, window))
			{
				return StopShareOutcome.Covered;
			}

			if (!mouse.ClickAt(target))
			{
				return StopShareOutcome.InputRefused;
			}

			settle();
			return StopShareOutcome.Clicked;
		}
		finally
		{
			if (IsAt(target))
			{
				mouse.MoveTo(before);
			}
		}

		// One pixel of tolerance, because Windows rounds the coordinates of a combined move and click.
		bool IsAt(NativePoint point) => mouse.Position is { } now
			&& Math.Abs(now.X - point.X) <= 1 && Math.Abs(now.Y - point.Y) <= 1;
	}
}

internal sealed class Mouse : IMouse
{
	public bool IsBusy => NativeMethods.IsInputHeld();

	public NativePoint? Position => NativeMethods.GetCursorPos(out var point) ? point : null;

	public bool MoveTo(NativePoint point) => NativeMethods.SetCursorPos(point.X, point.Y);

	public bool IsOver(NativePoint point, nint window) => NativeMethods.IsPointIn(point, window);

	public bool ClickAt(NativePoint point) => NativeMethods.ClickAt(point);
}
