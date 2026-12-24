namespace FuSan21.ZoomPlugin.Zoom;

/// <summary>Applies one reading to the previous snapshot. Pure, so every call rule is testable without Zoom.</summary>
public static class ZoomStateReader
{
	/// <summary>How long hidden controls are held back before they are reported.</summary>
	public static readonly TimeSpan HiddenHoldBack = TimeSpan.FromSeconds(5);

	/// <summary>How long values are kept while Zoom cannot be read. The Teams plugin uses the same limit.</summary>
	public static readonly TimeSpan UnreadableLimit = TimeSpan.FromSeconds(60);

	/// <summary>How long a call must be invisible before it counts as ended.</summary>
	public static readonly TimeSpan EndConfirmation = TimeSpan.FromSeconds(1.5);

	public static (ZoomSnapshot Snapshot, IReadOnlyList<CallTransition> Transitions) Next(
		ZoomSnapshot previous, ZoomReading reading, DateTimeOffset now)
	{
		var transitions = new List<CallTransition>();
		if (previous.Call is { } call)
		{
			if (!reading.ProcessIds.Contains(call.ProcessId))
			{
				transitions.Add(End(call, previous.GoneSince ?? now));

				// Another meeting may already be open, so the same reading is judged again without the old call.
				previous = previous with { Call = null, Status = ZoomStatus.Idle, HiddenSince = null, GoneSince = null };
			}
			else
			{
				return ContinueCall(previous, call, reading, now, transitions);
			}
		}

		return (WithoutCall(previous, reading, now, transitions), transitions);
	}

	/// <summary>Keeps a call through a failed reading, but gives up its values once they are too old to trust.</summary>
	public static ZoomSnapshot Unreadable(ZoomSnapshot previous, DateTimeOffset now)
	{
		var since = previous.UnreadableSince ?? now;
		return previous.Call is null || now - since < UnreadableLimit
			? previous with { Stale = true, UnreadableSince = since }
			: new ZoomSnapshot
			{
				Observed = true,
				Status = ZoomStatus.ControlsHidden,
				Call = previous.Call,
				Stale = true,
				UnreadableSince = since,
				RecordingMayBePaused = previous.RecordingMayBePaused,
			};
	}

	private static (ZoomSnapshot, IReadOnlyList<CallTransition>) ContinueCall(
		ZoomSnapshot previous, CallRecord call, ZoomReading reading, DateTimeOffset now, List<CallTransition> transitions)
	{
		var sameMeeting = reading.MeetingProcessId == call.ProcessId;
		if (reading.ToolbarFailed)
		{
			return (Unreadable(previous with { GoneSince = null }, now), transitions);
		}

		previous = previous with { UnreadableSince = null };
		if (sameMeeting && reading.ToolbarPresent && reading.Window != MeetingWindow.None)
		{
			return (InCall(previous, reading, call) with { UnrecognisedSince = UnrecognisedSince(previous, reading, now) }, transitions);
		}

		if (sameMeeting && reading.Window != MeetingWindow.None)
		{
			var hiddenSince = previous.HiddenSince ?? now;
			return (now - hiddenSince >= HiddenHoldBack
				? new ZoomSnapshot
				{
					Observed = true,
					Status = ZoomStatus.ControlsHidden,
					Call = call,
					HiddenSince = hiddenSince,
					RecordingMayBePaused = previous.RecordingMayBePaused,
				}
				: previous with { Stale = true, HiddenSince = hiddenSince, GoneSince = null }, transitions);
		}

		var goneSince = previous.GoneSince ?? now;
		if (now - goneSince < EndConfirmation)
		{
			return (previous with { Stale = true, GoneSince = goneSince }, transitions);
		}

		transitions.Add(End(call, goneSince));
		return (new ZoomSnapshot { Observed = true, Status = ZoomStatus.Idle }, transitions);
	}

	private static ZoomSnapshot WithoutCall(
		ZoomSnapshot previous, ZoomReading reading, DateTimeOffset now, List<CallTransition> transitions)
	{
		if (!reading.ZoomRunning)
		{
			return new ZoomSnapshot { Observed = true, Status = ZoomStatus.NotRunning };
		}

		if (reading.ToolbarFailed)
		{
			// Nothing was learned. Staying unobserved keeps a call found next from looking like a join.
			return Unreadable(previous, now);
		}

		if (reading is { ToolbarPresent: true, MeetingProcessId: { } processId } && reading.Window != MeetingWindow.None)
		{
			// A minimised window may already have been in the call, so coming back from it is not a join.
			var joined = previous is { Observed: true, HiddenSince: null }
				&& previous.Status is ZoomStatus.Idle or ZoomStatus.NotRunning;
			if (joined)
			{
				transitions.Add(new CallTransition.Started());
			}

			return InCall(previous with { RecordingMayBePaused = false }, reading, new CallRecord(processId, joined ? now : null)) with
			{
				UnrecognisedSince = UnrecognisedSince(previous, reading, now),
			};
		}

		if (reading.Window != MeetingWindow.Minimised)
		{
			return new ZoomSnapshot { Observed = true, Status = ZoomStatus.Idle };
		}

		var hiddenSince = previous.HiddenSince ?? now;
		return new ZoomSnapshot
		{
			Observed = true,
			Status = now - hiddenSince >= HiddenHoldBack ? ZoomStatus.ControlsHidden : ZoomStatus.Idle,
			HiddenSince = hiddenSince,
		};
	}

	// One label alone can be unknown for other reasons, such as audio that is not connected.
	private static DateTimeOffset? UnrecognisedSince(ZoomSnapshot previous, ZoomReading reading, DateTimeOffset now) =>
		reading is { Muted: null, VideoOn: null } ? previous.UnrecognisedSince ?? now : null;

	private static ZoomSnapshot InCall(ZoomSnapshot previous, ZoomReading reading, CallRecord call)
	{
		var recording = reading.RecordingLabel == true || reading.OwnTile?.Recording == true ? true
			: reading.RecordingLabel == false ? false
			// The tile drops a paused recording, and the button may have left the toolbar.
			: previous.RecordingMayBePaused ? null
			: reading.OwnTile?.Recording;
		return new ZoomSnapshot
		{
			Observed = true,
			Status = ZoomStatus.InCall,
			Call = call,
			Muted = reading.Muted,
			VideoOn = reading.VideoOn,
			HandRaised = reading.OwnTile?.HandRaised,
			Feedback = reading.OwnTile?.Feedback,
			ReactionShown = reading.OwnTile?.ReactionShown,
			// A hidden sharing toolbar must not look like a stopped share, so "off" needs the tile's word.
			Sharing = reading.SharingToolbarVisible ? true : reading.OwnTile?.Sharing,
			Recording = recording,
			RecordingMayBePaused = recording ?? previous.RecordingMayBePaused,
			ChatOpen = reading.ChatOpen,
			PeopleOpen = reading.PeopleOpen,
		};
	}

	private static CallTransition.Ended End(CallRecord call, DateTimeOffset at) =>
		new(call.StartedAt is { } started ? at - started : null);
}
