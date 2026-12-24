namespace FuSan21.ZoomPlugin.Zoom;

/// <summary>A place in Zoom's user interface that can hold a control.</summary>
public enum ZoomArea
{
	Toolbar,
	More,
	Palette,
	RecordingMenu,
	LeavePrompt,
	SharePicker,

	/// <summary>A question or notice, for example that the host has to allow something.</summary>
	Message,
}

public enum LabelMatch
{
	Token,
	Exact,
	Prefix,
}

/// <summary>Names one control by its place and label.</summary>
public sealed record ZoomTarget(ZoomArea Area, LabelMatch Match, params IReadOnlyList<string> Labels);

public enum PressOutcome
{
	/// <summary>Zoom took the press. Whether it had an effect must be read back.</summary>
	Pressed,
	NotFound,
	Disabled,
	Refused,

	/// <summary>The press may have happened, so it must not be repeated.</summary>
	Uncertain,
}

public enum StopShareOutcome
{
	Clicked,
	ToolbarHidden,
	UserBusy,
	Covered,
	InputRefused,
}

/// <summary>The only way the plugin touches Zoom.</summary>
public interface IZoomSurface
{
	/// <param name="followedProcessId">The process of the current call, preferred when two meetings are open.</param>
	Task<ZoomReading> ReadAsync(int? followedProcessId, CancellationToken cancellationToken);

	Task<PressOutcome> PressAsync(ZoomTarget target, CancellationToken cancellationToken);

	Task<bool> IsOpenAsync(ZoomArea area, CancellationToken cancellationToken);

	Task<bool> ExistsAsync(ZoomTarget target, CancellationToken cancellationToken);

	/// <summary>Closes an open menu without a choice. Zoom's own buttons do not always close them.</summary>
	Task CloseAsync(ZoomArea area, CancellationToken cancellationToken);

	/// <summary>Clicks Zoom's "Stop share" button with the mouse, the only input it accepts.</summary>
	Task<StopShareOutcome> ClickStopShareAsync(CancellationToken cancellationToken);
}

/// <summary>Zoom could not be read or driven for a technical reason.</summary>
public sealed class ZoomAutomationException : Exception
{
	public ZoomAutomationException()
	{
	}

	public ZoomAutomationException(string message)
		: base(message)
	{
	}

	public ZoomAutomationException(string message, Exception innerException)
		: base(message, innerException)
	{
	}
}
