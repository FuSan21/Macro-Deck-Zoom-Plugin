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
				LastRecording = previous.LastRecording,
				MarkerMayBeLost = MarkerMayBeLost(previous),
			};
	}

	private static (ZoomSnapshot, IReadOnlyList<CallTransition>) ContinueCall(
		ZoomSnapshot previous, CallRecord call, ZoomReading reading, DateTimeOffset now, List<CallTransition> transitions)
	{
		var sameMeeting = reading.MeetingProcessId == call.ProcessId;
		if (reading.ToolbarFailed || (sameMeeting && reading is { LeavePromptOpen: true, ToolbarPresent: false }))
		{
			return (Unreadable(previous with { HiddenSince = null, GoneSince = null }, now), transitions);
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
					LastRecording = previous.LastRecording,
					MarkerMayBeLost = MarkerMayBeLost(previous),
				}
				: previous with { Stale = true, HiddenSince = hiddenSince, GoneSince = null }, transitions);
		}

		if (sameMeeting && reading.ToolbarPresent && previous.Sharing == true)
		{
			// All of Zoom's windows can be hidden while the user shares.
			return (previous with { Stale = true, HiddenSince = null, GoneSince = null }, transitions);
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

		if (reading.ToolbarFailed || reading is { LeavePromptOpen: true, ToolbarPresent: false })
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

			// In a call found late, a hand can be up although its marker was lost earlier.
			var fresh = new ZoomSnapshot { MarkerMayBeLost = !joined };
			return InCall(fresh, reading, new CallRecord(processId, joined ? now : null)) with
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

	private static bool MarkerMayBeLost(ZoomSnapshot previous) =>
		previous.MarkerMayBeLost || previous.HandRaised == true || previous.Feedback is not (null or ZoomFeedback.None);

	private static ZoomSnapshot InCall(ZoomSnapshot previous, ZoomReading reading, CallRecord call)
	{
		var tile = reading.OwnTile;
		var recording = reading.RecordingLabel
			?? (tile?.Recording == true ? true
			// The tile drops a paused recording, so its silence does not end one that was seen.
			: previous.LastRecording ?? (tile is not null || call.StartedAt is not null ? false : null));

		var marker = reading.OwnMarker;
		var markerMayBeLost = tile is null
			&& marker is null or { HandRaised: false, Feedback: ZoomFeedback.None }
			&& (previous.MarkerMayBeLost || (marker is null && MarkerMayBeLost(previous)));
		if (markerMayBeLost)
		{
			marker = null;
		}

		return new ZoomSnapshot
		{
			Observed = true,
			Status = ZoomStatus.InCall,
			Call = call,
			Muted = reading.Muted,
			VideoOn = reading.VideoOn,
			HandRaised = tile?.HandRaised ?? marker?.HandRaised,
			Feedback = tile?.Feedback ?? marker?.Feedback,
			ReactionShown = tile?.ReactionShown,
			// A hidden sharing toolbar alone must not look like a stopped share.
			Sharing = reading.SharingToolbarVisible || tile?.Sharing == true ? true
				: tile is null && reading.SharingExtrasVisible ? null
				: false,
			Recording = recording,
			LastRecording = recording,
			MarkerMayBeLost = markerMayBeLost,
			ChatOpen = reading.ChatOpen,
			PeopleOpen = reading.PeopleOpen,
		};
	}

	private static CallTransition.Ended End(CallRecord call, DateTimeOffset at) =>
		new(call.StartedAt is { } started ? at - started : null);
}
