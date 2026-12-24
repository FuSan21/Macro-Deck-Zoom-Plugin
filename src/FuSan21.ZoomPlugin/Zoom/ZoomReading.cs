namespace FuSan21.ZoomPlugin.Zoom;

public enum ZoomFeedback
{
	None,
	Yes,
	No,
	SlowDown,
	SpeedUp,
	Away,
	BeRightBack,
}

/// <summary>What the user's own video tile says. It carries no names.</summary>
public sealed record OwnTile(bool HandRaised, bool Sharing, bool Recording, bool ReactionShown, ZoomFeedback Feedback);

/// <summary>
/// The marker Zoom floats over the meeting while a hand is raised or feedback is on. The feedback is null when
/// its label fits more than one.
/// </summary>
public sealed record OwnMarker(bool HandRaised, ZoomFeedback? Feedback)
{
	public static readonly OwnMarker Nothing = new(false, ZoomFeedback.None);
}

public enum MeetingWindow
{
	None,
	Minimised,
	Visible,
}

/// <summary>One observation of Zoom, before any history is applied.</summary>
public sealed record ZoomReading
{
	/// <summary>Zoom is running, with or without a meeting.</summary>
	public bool ZoomRunning { get; init; }

	/// <summary>The process that owns the meeting windows, or null when no meeting window was found.</summary>
	public int? MeetingProcessId { get; init; }

	/// <summary>Processes named Zoom that are alive, to notice that a call's process is gone.</summary>
	public IReadOnlySet<int> ProcessIds { get; init; } = new HashSet<int>();

	public MeetingWindow Window { get; init; }

	/// <summary>The toolbar could not be read. This is not evidence that it is gone.</summary>
	public bool ToolbarFailed { get; init; }

	/// <summary>A label carrying the microphone, camera or leave accelerator was found.</summary>
	public bool ToolbarPresent { get; init; }

	/// <summary>Zoom takes the toolbar away while it asks how to leave.</summary>
	public bool LeavePromptOpen { get; init; }

	public bool? Muted { get; init; }

	public bool? VideoOn { get; init; }

	public bool? RecordingLabel { get; init; }

	public bool? ChatOpen { get; init; }

	public bool? PeopleOpen { get; init; }

	public bool SharingToolbarVisible { get; init; }

	/// <summary>Windows that Zoom only shows while the user shares, apart from the sharing toolbar.</summary>
	public bool SharingExtrasVisible { get; init; }

	/// <summary>Null in speaker view with other people, where Zoom only describes the person it shows.</summary>
	public OwnTile? OwnTile { get; init; }

	/// <summary>Null when the full meeting window is not showing, because the marker is hidden then.</summary>
	public OwnMarker? OwnMarker { get; init; }
}

public enum ZoomStatus
{
	NotRunning,
	Idle,
	InCall,
	ControlsHidden,
}

/// <summary>The call being followed. The start is unknown when the plugin did not see the user join.</summary>
public sealed record CallRecord(int ProcessId, DateTimeOffset? StartedAt);

/// <summary>What the plugin currently believes. A null value means unknown.</summary>
public sealed record ZoomSnapshot
{
	public static readonly ZoomSnapshot Initial = new();

	public bool Observed { get; init; }

	public ZoomStatus Status { get; init; }

	public CallRecord? Call { get; init; }

	/// <summary>The values are from an earlier reading and must not be used to decide a press.</summary>
	public bool Stale { get; init; }

	/// <summary>Since when Zoom's controls could not be read, for the limit on old values.</summary>
	public DateTimeOffset? UnreadableSince { get; init; }

	public bool? Muted { get; init; }

	public bool? VideoOn { get; init; }

	public bool? HandRaised { get; init; }

	public bool? Sharing { get; init; }

	public bool? Recording { get; init; }

	/// <summary>The recording state last shown in this call. Changing it always brings the Record button back.</summary>
	public bool? LastRecording { get; init; }

	/// <summary>The marker can be missing although a hand or feedback is on: Zoom loses it in the floating view.</summary>
	public bool MarkerMayBeLost { get; init; }

	public bool? ChatOpen { get; init; }

	public bool? PeopleOpen { get; init; }

	public ZoomFeedback? Feedback { get; init; }

	/// <summary>A reaction is showing on the user's own tile right now.</summary>
	public bool? ReactionShown { get; init; }

	/// <summary>Since when the controls have been out of reach, for the hold-back time.</summary>
	public DateTimeOffset? HiddenSince { get; init; }

	/// <summary>Since when neither the microphone nor the camera label was recognised, for the language hint.</summary>
	public DateTimeOffset? UnrecognisedSince { get; init; }

	/// <summary>Since when nothing of the call has been visible, for the end-of-call time.</summary>
	public DateTimeOffset? GoneSince { get; init; }
}

public abstract record CallTransition
{
	public sealed record Started : CallTransition;

	public sealed record Ended(TimeSpan? Duration) : CallTransition;
}
