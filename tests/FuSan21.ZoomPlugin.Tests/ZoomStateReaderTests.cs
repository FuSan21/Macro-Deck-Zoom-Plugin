using FuSan21.ZoomPlugin.Zoom;
using NUnit.Framework;

namespace FuSan21.ZoomPlugin.Tests;

[TestFixture]
public sealed class ZoomStateReaderTests
{
	private const int MeetingProcess = 20;
	private static readonly DateTimeOffset _start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
	private static readonly ZoomReading _notRunning = new();
	private static readonly ZoomReading _idle = new() { ZoomRunning = true, ProcessIds = new HashSet<int> { 10, MeetingProcess } };
	private static readonly ZoomReading _unreadable = _idle with { MeetingProcessId = MeetingProcess, Window = MeetingWindow.Visible };
	private static readonly ZoomReading _minimised = _unreadable with { Window = MeetingWindow.Minimised };
	private static readonly ZoomReading _failed = _unreadable with { ToolbarFailed = true };
	private static readonly ZoomReading _inCall = _unreadable with
	{
		ToolbarPresent = true,
		Muted = true,
		VideoOn = false,
		OwnTile = new OwnTile(false, false, false, false, ZoomFeedback.None),
	};

	private ZoomSnapshot _snapshot;
	private List<CallTransition> _transitions;
	private DateTimeOffset _now;

	[SetUp]
	public void Reset()
	{
		_snapshot = ZoomSnapshot.Initial;
		_transitions = [];
		_now = _start;
	}

	private void See(ZoomReading reading, double afterSeconds = 1)
	{
		_now += TimeSpan.FromSeconds(afterSeconds);
		(_snapshot, var transitions) = ZoomStateReader.Next(_snapshot, reading, _now);
		_transitions.AddRange(transitions);
	}

	[Test]
	public void Joining_starts_the_call_and_its_timer()
	{
		See(_idle);
		See(_inCall);

		Assert.Multiple(() =>
		{
			Assert.That(_transitions, Is.EqualTo(new CallTransition[] { new CallTransition.Started() }));
			Assert.That(_snapshot.Status, Is.EqualTo(ZoomStatus.InCall));
			Assert.That(_snapshot.Call!.StartedAt, Is.EqualTo(_now));
			Assert.That(_snapshot.Muted, Is.True);
		});
	}

	[Test]
	public void A_call_found_at_startup_publishes_nothing_and_has_no_known_start()
	{
		See(_failed);
		See(_inCall);

		Assert.That(_transitions, Is.Empty);
		Assert.That(_snapshot.Call!.StartedAt, Is.Null);
	}

	[Test]
	public void A_call_found_minimised_at_startup_is_not_a_join_when_restored()
	{
		See(_minimised);
		See(_inCall);

		Assert.That(_transitions, Is.Empty);
		Assert.That(_snapshot.Call!.StartedAt, Is.Null);
	}

	[Test]
	public void A_meeting_window_without_controls_is_not_a_call()
	{
		See(_idle);
		See(_unreadable);
		See(_unreadable, 60);

		Assert.That(_snapshot.Status, Is.EqualTo(ZoomStatus.Idle));
	}

	[Test]
	public void One_empty_reading_neither_ends_nor_restarts_the_call()
	{
		See(_idle);
		See(_inCall);
		var call = _snapshot.Call;
		See(_idle, 0.7);
		Assert.That(_snapshot, Has.Property(nameof(ZoomSnapshot.Stale)).True);
		See(_inCall, 0.7);

		Assert.That(_transitions, Has.Count.EqualTo(1));
		Assert.That(_snapshot.Call, Is.EqualTo(call));
		Assert.That(_snapshot.Stale, Is.False);
	}

	[Test]
	public void Fast_empty_readings_do_not_end_the_call()
	{
		See(_idle);
		See(_inCall);
		for (var i = 0; i < 10; i++)
		{
			See(_idle, 0.1);
		}

		Assert.That(_transitions, Has.Count.EqualTo(1));
	}

	[Test]
	public void The_call_ends_once_with_the_duration_up_to_its_last_sign()
	{
		See(_idle);
		See(_inCall);
		See(_inCall, 60);
		See(_idle, 1);
		See(_idle, 2);
		See(_idle, 2);

		Assert.That(_transitions, Is.EqualTo(new CallTransition[]
		{
			new CallTransition.Started(), new CallTransition.Ended(TimeSpan.FromSeconds(61)),
		}));
		Assert.That(_snapshot.Status, Is.EqualTo(ZoomStatus.Idle));
	}

	[Test]
	public void A_failed_reading_keeps_the_values_but_marks_them_stale()
	{
		See(_idle);
		See(_inCall);
		See(_failed, 30);
		See(_failed, 59);

		Assert.Multiple(() =>
		{
			Assert.That(_transitions, Has.Count.EqualTo(1));
			Assert.That(_snapshot.Status, Is.EqualTo(ZoomStatus.InCall));
			Assert.That(_snapshot.Muted, Is.True);
			Assert.That(_snapshot.Stale, Is.True);
		});
	}

	[Test]
	public void Values_unreadable_for_a_minute_become_unknown_but_the_call_goes_on()
	{
		See(_idle);
		See(_inCall);
		var call = _snapshot.Call;
		See(_failed);
		See(_failed, 60);
		Assert.Multiple(() =>
		{
			Assert.That(_snapshot.Status, Is.EqualTo(ZoomStatus.ControlsHidden));
			Assert.That(_snapshot.Muted, Is.Null);
		});

		See(_inCall);
		See(_failed, 30);
		Assert.Multiple(() =>
		{
			Assert.That(_snapshot.Muted, Is.True);
			Assert.That(_snapshot.Call, Is.EqualTo(call));
			Assert.That(_transitions, Has.Count.EqualTo(1));
		});
	}

	[Test]
	public void Minimising_hides_the_controls_after_the_hold_back_and_keeps_the_call()
	{
		See(_idle);
		See(_inCall);
		var call = _snapshot.Call;
		See(_minimised);
		Assert.That(_snapshot.Status, Is.EqualTo(ZoomStatus.InCall));
		See(_minimised, 5);
		Assert.Multiple(() =>
		{
			Assert.That(_snapshot.Status, Is.EqualTo(ZoomStatus.ControlsHidden));
			Assert.That(_snapshot.Muted, Is.Null);
		});

		See(_inCall);
		Assert.That(_snapshot.Call, Is.EqualTo(call));
		Assert.That(_transitions, Has.Count.EqualTo(1));
	}

	[Test]
	public void The_leave_prompt_does_not_count_as_hidden_controls()
	{
		See(_idle);
		See(_inCall);
		See(_unreadable with { LeavePromptOpen = true });
		See(_unreadable with { LeavePromptOpen = true }, 30);

		Assert.That(_snapshot.Status, Is.EqualTo(ZoomStatus.InCall));
		Assert.That(_transitions, Has.Count.EqualTo(1));
	}

	[Test]
	public void A_call_that_ends_while_minimised_is_reported_at_once()
	{
		See(_idle);
		See(_inCall);
		See(_minimised, 10);
		See(_minimised, 10);
		See(_idle with { ProcessIds = new HashSet<int> { 10 } });

		Assert.That(_transitions[^1], Is.EqualTo(new CallTransition.Ended(TimeSpan.FromSeconds(21))));
		Assert.That(_snapshot.Status, Is.EqualTo(ZoomStatus.Idle));
	}

	[Test]
	public void Quitting_zoom_ends_the_call_without_a_duration_when_the_start_is_unknown()
	{
		See(_inCall);
		See(_notRunning);

		Assert.That(_transitions, Is.EqualTo(new CallTransition[] { new CallTransition.Ended(null) }));
		Assert.That(_snapshot.Status, Is.EqualTo(ZoomStatus.NotRunning));
	}

	[Test]
	public void A_hidden_sharing_toolbar_does_not_look_like_a_stopped_share()
	{
		var speakerView = _inCall with { OwnTile = null };
		See(speakerView with { SharingToolbarVisible = true, SharingExtrasVisible = true });
		Assert.That(_snapshot.Sharing, Is.True);
		See(speakerView with { SharingExtrasVisible = true });
		Assert.That(_snapshot.Sharing, Is.Null);
		See(_inCall with { OwnTile = _inCall.OwnTile! with { Sharing = true } });
		Assert.That(_snapshot.Sharing, Is.True);
		See(speakerView);
		Assert.That(_snapshot.Sharing, Is.False);
	}

	[Test]
	public void A_paused_recording_is_never_reported_as_off()
	{
		var tile = _inCall.OwnTile!;
		See(_inCall);
		Assert.That(_snapshot.Recording, Is.False);
		See(_inCall with { OwnTile = tile with { Recording = true }, RecordingLabel = true });

		// Paused: the tile says nothing, first with the button on the toolbar, then without it.
		See(_inCall with { RecordingLabel = true });
		See(_inCall);
		Assert.That(_snapshot.Recording, Is.True);
		See(_minimised, 10);
		See(_minimised, 10);
		See(_inCall with { OwnTile = null });
		Assert.That(_snapshot.Recording, Is.True);

		See(_inCall with { RecordingLabel = false });
		See(_inCall with { OwnTile = null });
		Assert.That(_snapshot.Recording, Is.False);
	}

	[Test]
	public void Recording_is_unknown_when_nothing_was_seen_since_the_plugin_started_in_a_call()
	{
		See(_inCall with { OwnTile = null });
		Assert.That(_snapshot.Recording, Is.Null);
	}

	[Test]
	public void In_speaker_view_the_marker_tells_hand_and_feedback()
	{
		var speakerView = _inCall with { OwnTile = null, OwnMarker = OwnMarker.Nothing };
		See(_idle);
		See(speakerView);
		Assert.That((_snapshot.HandRaised, _snapshot.Feedback), Is.EqualTo(((bool?)false, (ZoomFeedback?)ZoomFeedback.None)));
		See(speakerView with { OwnMarker = new OwnMarker(true, ZoomFeedback.None) });
		Assert.That(_snapshot.HandRaised, Is.True);
		See(speakerView);
		Assert.That(_snapshot.HandRaised, Is.False);
	}

	[Test]
	public void A_lost_marker_stays_unknown_after_the_controls_were_hidden()
	{
		var speakerView = _inCall with { OwnTile = null, OwnMarker = OwnMarker.Nothing };
		See(_idle);
		See(speakerView with { OwnMarker = new OwnMarker(true, ZoomFeedback.None) });
		See(speakerView with { OwnMarker = null });
		See(_minimised, 10);
		See(_minimised, 10);
		See(speakerView);

		Assert.That(_snapshot.HandRaised, Is.Null);
	}

	[Test]
	public void In_a_call_found_late_a_missing_marker_proves_nothing()
	{
		See(_inCall with { OwnTile = null, OwnMarker = OwnMarker.Nothing });
		Assert.That(_snapshot.HandRaised, Is.Null);
	}

	[Test]
	public void A_share_with_all_windows_hidden_is_still_a_call()
	{
		See(_idle);
		See(_inCall with { SharingToolbarVisible = true, SharingExtrasVisible = true });
		var hidden = _inCall with { OwnTile = null, SharingExtrasVisible = true };
		See(hidden);
		See(hidden with { Window = MeetingWindow.None });
		See(hidden with { Window = MeetingWindow.None, Muted = false }, 10);

		Assert.Multiple(() =>
		{
			Assert.That(_transitions, Has.Count.EqualTo(1));
			Assert.That(_snapshot.Status, Is.EqualTo(ZoomStatus.InCall));
			Assert.That(_snapshot.Muted, Is.False);
			Assert.That(_snapshot.Stale, Is.False);
		});
	}

	[Test]
	public void Labels_that_outlive_the_meeting_do_not_keep_the_call()
	{
		See(_idle);
		See(_inCall with { SharingToolbarVisible = true, SharingExtrasVisible = true });
		See(_inCall with { Window = MeetingWindow.None });
		See(_inCall with { Window = MeetingWindow.None }, 2);

		Assert.That(_snapshot.Status, Is.EqualTo(ZoomStatus.Idle));
		Assert.That(_transitions, Has.Count.EqualTo(2));
	}

	[Test]
	public void A_leave_prompt_found_at_startup_is_not_a_reason_to_report_a_join()
	{
		See(_unreadable with { LeavePromptOpen = true });
		See(_inCall);

		Assert.That(_transitions, Is.Empty);
	}

	[Test]
	public void A_marker_lost_in_the_floating_view_does_not_look_like_a_lowered_hand()
	{
		var speakerView = _inCall with { OwnTile = null, OwnMarker = OwnMarker.Nothing };
		See(speakerView with { OwnMarker = new OwnMarker(true, ZoomFeedback.None) });
		See(speakerView with { OwnMarker = null });
		See(speakerView);
		Assert.That(_snapshot.HandRaised, Is.Null);

		See(_inCall);
		See(speakerView);
		Assert.That(_snapshot.HandRaised, Is.False);
	}
}
