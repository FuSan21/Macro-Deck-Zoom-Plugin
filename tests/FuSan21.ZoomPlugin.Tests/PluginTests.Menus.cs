using FuSan21.ZoomPlugin.Zoom;
using MacroDeck.Plugin.Testing;
using MacroDeck.Sdk.Actions;
using NUnit.Framework;

namespace FuSan21.ZoomPlugin.Tests;

/// <summary>Actions that go through Zoom's menus, panels and palette.</summary>
public sealed partial class PluginTests
{
	private Task<CapabilityInvocationOutcome> FeedbackAsync(string feedback, string mode) => _harness.Actions.ExecuteAsync(
		"feedback", new Dictionary<string, object?> { ["feedback"] = feedback, ["mode"] = mode });

	private static void AssertWorked(CapabilityInvocationOutcome outcome) =>
		Assert.That(outcome.Succeeded, Is.True, outcome.Error?.ToString());

	[TestCase("toggle", false, true)]
	[TestCase("raise", false, true)]
	[TestCase("lower", true, false)]
	[TestCase("toggle", true, false)]
	public async Task The_hand_reaches_the_wanted_state(string mode, bool before, bool after)
	{
		await JoinAsync();
		_zoom.Tile = _zoom.Tile with { HandRaised = before };

		AssertWorked(await RunAsync("raise-hand", "mode", mode));
		Assert.That(_zoom.Tile.HandRaised, Is.EqualTo(after));
	}

	[Test]
	public async Task A_raised_hand_is_not_raised_again()
	{
		await JoinAsync();
		_zoom.Tile = _zoom.Tile with { HandRaised = true };

		AssertWorked(await RunAsync("raise-hand", "mode", "raise"));
		Assert.That(_zoom.Presses, Is.Empty);
	}

	[Test]
	public async Task Without_the_own_tile_the_palette_tells_the_hand_state()
	{
		await JoinAsync();
		_zoom.ShowsOwnTile = false;
		_zoom.Tile = _zoom.Tile with { HandRaised = true };

		AssertWorked(await RunAsync("raise-hand", "mode", "raise"));
		Assert.Multiple(() =>
		{
			Assert.That(_zoom.Tile.HandRaised, Is.True);
			Assert.That(_zoom.Open, Does.Not.Contain(ZoomArea.Palette));
		});
	}

	[TestCase("yes")]
	[TestCase("speed-up")]
	[TestCase("away")]
	[TestCase("be-right-back")]
	public async Task Feedback_can_be_turned_on_and_off(string feedback)
	{
		await JoinAsync();

		AssertWorked(await FeedbackAsync(feedback, "on"));
		Assert.That(_zoom.Tile.Feedback, Is.Not.EqualTo(ZoomFeedback.None));
		AssertWorked(await FeedbackAsync(feedback, "off"));
		Assert.That(_zoom.Tile.Feedback, Is.EqualTo(ZoomFeedback.None));
	}

	[Test]
	public async Task Turning_one_feedback_off_leaves_another_alone()
	{
		await JoinAsync();
		_zoom.Tile = _zoom.Tile with { Feedback = ZoomFeedback.BeRightBack };

		AssertWorked(await FeedbackAsync("away", "off"));
		Assert.That(_zoom.Presses, Is.Empty);
	}

	[Test]
	public async Task Away_is_not_guessed_without_the_own_tile()
	{
		await JoinAsync();
		_zoom.ShowsOwnTile = false;

		AssertFailed(await FeedbackAsync("away", "toggle"), ActionErrorCodes.Unavailable);
		Assert.That(_zoom.Presses, Is.Empty);
	}

	[Test]
	public async Task A_reaction_opens_the_palette_once()
	{
		await JoinAsync();

		Assert.That(StatusOf(await RunAsync("reaction", "reaction", "thumbs-up")), Is.EqualTo("succeeded"));
		Assert.That(_zoom.PressLog, Is.EqualTo("Ctrl+Shift+Y > Alt+Shift+5"));
	}

	[Test]
	public async Task An_effect_without_the_camera_is_explained_and_opens_nothing()
	{
		await JoinAsync();

		AssertFailed(await RunAsync("reaction-effect", "effect", "rocket"), ActionErrorCodes.ProviderRejected);
		Assert.That(_zoom.Presses, Is.Empty);
	}

	[Test]
	public async Task The_palette_is_closed_when_zoom_has_disabled_the_effect()
	{
		await JoinAsync();
		_zoom.Reading = _zoom.Reading with { VideoOn = null };

		AssertFailed(await RunAsync("reaction-effect", "effect", "rocket"), ActionErrorCodes.ProviderRejected);
		Assert.That(_zoom.Open, Does.Not.Contain(ZoomArea.Palette));
	}

	[Test]
	public async Task An_effect_is_sent_with_the_camera_on()
	{
		await JoinAsync();
		_zoom.Reading = _zoom.Reading with { VideoOn = true };

		Assert.That(StatusOf(await RunAsync("reaction-effect", "effect", "rocket")), Is.EqualTo("accepted"));
	}

	[TestCase("chat-panel")]
	[TestCase("people-panel")]
	public async Task A_panel_opens_and_closes(string action)
	{
		await JoinAsync();
		_zoom.Reading = _zoom.Reading with { ChatOpen = false, PeopleOpen = false };

		AssertWorked(await RunAsync(action, "mode", "open"));
		Assert.That(_zoom.Reading.ChatOpen == true || _zoom.Reading.PeopleOpen == true, Is.True);
		AssertWorked(await RunAsync(action, "mode", "close"));
		Assert.That(_zoom.Reading.ChatOpen == true || _zoom.Reading.PeopleOpen == true, Is.False);
	}

	[Test]
	public async Task A_panel_with_an_unknown_state_can_only_be_toggled()
	{
		await JoinAsync();

		AssertFailed(await RunAsync("chat-panel", "mode", "open"), ActionErrorCodes.Unavailable);
		Assert.That(_zoom.Presses, Is.Empty);
		AssertWorked(await RunAsync("chat-panel", "mode", "toggle"));
	}

	[Test]
	public async Task An_unpinned_button_is_pressed_in_the_hidden_more_menu()
	{
		await JoinAsync();
		_zoom.Pinned.Remove(ZoomTokens.Record);

		AssertWorked(await RunAsync("recording", "mode", "start"));
		Assert.That(_zoom.PressLog, Is.EqualTo("Record row"));
	}

	[Test]
	public async Task The_more_menu_is_opened_when_zoom_has_not_built_it()
	{
		await JoinAsync();
		_zoom.Pinned.Clear();
		_zoom.Open.Clear();

		AssertWorked(await RunAsync("screen-share", "mode", "toggle"));
		Assert.That(_zoom.PressLog, Is.EqualTo("More meeting controls > Share row"));
	}

	[Test]
	public async Task More_is_closed_again_when_the_button_is_not_in_it()
	{
		await JoinAsync();
		_zoom.Pinned.Clear();
		_zoom.Open.Clear();
		_zoom.OnLook = _ => Task.FromException(new ZoomAutomationException("unreadable"));

		AssertFailed(await RunAsync("screen-share", "mode", "toggle"), ActionErrorCodes.Unavailable);
		Assert.That(_zoom.Open, Is.Empty);
	}

	[TestCase(true, "Record > Stop recording")]
	[TestCase(false, "Record row > Stop recording")]
	public async Task Stopping_a_recording_uses_zooms_menu(bool pinned, string presses)
	{
		await JoinAsync();
		_zoom.Tile = _zoom.Tile with { Recording = true };
		if (!pinned)
		{
			_zoom.Pinned.Remove(ZoomTokens.Record);
		}

		AssertWorked(await RunAsync("recording", "mode", "stop"));
		Assert.That(_zoom.PressLog, Is.EqualTo(presses));
		Assert.That(_zoom.Tile.Recording, Is.False);
	}

	[Test]
	public async Task A_recording_menu_without_stop_is_closed_again()
	{
		await JoinAsync();
		_zoom.Tile = _zoom.Tile with { Recording = true };
		_zoom.OnLook = _ => Task.FromException(new ZoomAutomationException("unreadable"));

		AssertFailed(await RunAsync("recording", "mode", "stop"), ActionErrorCodes.Unavailable);
		Assert.That(_zoom.Open, Does.Not.Contain(ZoomArea.RecordingMenu));
	}

	[TestCase("toggle")]
	[TestCase("start")]
	[TestCase("stop")]
	public async Task Nothing_is_recorded_on_a_guess(string mode)
	{
		// A call first seen minimised may have been recording for a while.
		_zoom.Reading = FakeZoom.InCall with { ToolbarPresent = false, Window = MeetingWindow.Minimised };
		await _watcher.RefreshAsync(CancellationToken.None);
		_zoom.Pinned.Remove(ZoomTokens.Record);
		_zoom.ShowsOwnTile = false;
		await JoinAsync();

		AssertFailed(await RunAsync("recording", "mode", mode), ActionErrorCodes.Unavailable);
		Assert.That(_zoom.Presses, Is.Empty);
	}

	[TestCase(true)]
	[TestCase(false)]
	public async Task Sharing_opens_zooms_picker_even_without_the_own_tile(bool ownTile)
	{
		await JoinAsync();
		_zoom.ShowsOwnTile = ownTile;

		Assert.That(StatusOf(await RunAsync("screen-share", "mode", "toggle")), Is.EqualTo("accepted"));
		Assert.That(_zoom.Open, Does.Contain(ZoomArea.SharePicker));
	}

	[Test]
	public async Task A_share_that_zoom_does_not_offer_fails()
	{
		await JoinAsync();
		_zoom.OnPress = _ => PressOutcome.Pressed;

		AssertFailed(await RunAsync("screen-share", "mode", "toggle"), ActionErrorCodes.ProviderRejected);
	}

	private async Task ShareAsync()
	{
		await JoinAsync();
		_zoom.Tile = _zoom.Tile with { Sharing = true };
		_zoom.Reading = _zoom.Reading with { SharingToolbarVisible = true };
	}

	[TestCase("toggle")]
	[TestCase("stop")]
	public async Task Sharing_is_stopped_with_one_click(string mode)
	{
		await ShareAsync();

		AssertWorked(await RunAsync("screen-share", "mode", mode));
		Assert.That(_zoom.PressLog, Is.EqualTo("click"));
	}

	[TestCase(StopShareOutcome.UserBusy, ActionErrorCodes.Unavailable)]
	[TestCase(StopShareOutcome.Covered, ActionErrorCodes.Unavailable)]
	[TestCase(StopShareOutcome.ToolbarHidden, ActionErrorCodes.Unavailable)]
	[TestCase(StopShareOutcome.InputRefused, ActionErrorCodes.PermissionDenied)]
	public async Task A_share_that_could_not_be_stopped_is_reported(StopShareOutcome outcome, string code)
	{
		await ShareAsync();
		_zoom.StopShare = outcome;

		AssertFailed(await RunAsync("screen-share", "mode", "stop"), code);
	}

	[Test]
	public async Task Stopping_with_an_unknown_state_never_claims_that_sharing_is_off()
	{
		await JoinAsync();
		_zoom.Reading = _zoom.Reading with { SharingExtrasVisible = true };
		_zoom.ShowsOwnTile = false;

		AssertFailed(await RunAsync("screen-share", "mode", "stop"), ActionErrorCodes.Unavailable);
	}

	[Test]
	public async Task Every_action_reports_a_state_and_is_unavailable_outside_a_call()
	{
		string[] actions =
		[
			"microphone", "camera", "raise-hand", "screen-share", "recording", "chat-panel", "people-panel",
			"reaction", "reaction-effect", "feedback", "leave-call",
		];
		foreach (var action in actions)
		{
			var outcome = await _harness.Actions.GetActionStateAsync(
				action, new Dictionary<string, object?> { ["feedback"] = "yes" });
			Assert.That(ActiveState(outcome), Is.EqualTo("unavailable"), action);
		}

		await JoinAsync();
		_zoom.Reading = _zoom.Reading with { ChatOpen = false, PeopleOpen = true };
		await _watcher.RefreshAsync(CancellationToken.None);
		var states = new List<string?>();
		foreach (var action in actions)
		{
			states.Add(ActiveState(await _harness.Actions.GetActionStateAsync(
				action, new Dictionary<string, object?> { ["feedback"] = "yes" })));
		}

		Assert.That(string.Join(" ", states), Is.EqualTo(
			"unmuted off lowered not-sharing not-recording inactive active available available inactive available"));

		static string? ActiveState(CapabilityInvocationOutcome outcome) =>
			System.Text.Json.JsonSerializer.SerializeToElement(outcome.Data).EnumerateObject()
				.Single(property => property.Name.Equals("activeStateId", StringComparison.OrdinalIgnoreCase)).Value.GetString();
	}

	[Test]
	public async Task Every_icon_an_action_shows_is_in_the_bundled_pack()
	{
		string[] actions =
		[
			"microphone", "camera", "raise-hand", "screen-share", "recording", "chat-panel", "people-panel",
			"reaction", "reaction-effect", "feedback", "leave-call",
		];
		await using var pack = await System.IO.Compression.ZipFile.OpenReadAsync(
			Path.Combine(TestContext.CurrentContext.TestDirectory, "icon-packs", "call.macroDeckIconPack"));
		await using var content = await pack.GetEntry("pack.json")!.OpenAsync();
		var names = (await System.Text.Json.JsonDocument.ParseAsync(content)).RootElement.GetProperty("icons").EnumerateArray()
			.Select(icon => icon.GetProperty("name").GetString()).ToHashSet();
		var on = new ZoomSnapshot { Muted = true, VideoOn = false, Sharing = true, Recording = true };

		foreach (var action in actions)
		{
			foreach (var snapshot in new[] { ZoomSnapshot.Initial, on })
			{
				var icon = await Actions.ActionIcons.For(action, snapshot);
				Assert.That(names, Does.Contain(icon!.Version), action);
			}

			Assert.That((await _harness.Actions.GetActionIconAsync(action, new Dictionary<string, object?>())).Succeeded, Is.True, action);
		}

		Assert.That(string.Join(" ", Actions.ActionIcons.Changed(ZoomSnapshot.Initial, on)),
			Is.EqualTo("microphone camera screen-share recording"));
	}

	[Test]
	public async Task A_change_in_zoom_is_announced()
	{
		var changed = new TaskCompletionSource<bool?>(TaskCreationOptions.RunContinuationsAsynchronously);
		await JoinAsync();
		_watcher.Changed += () =>
		{
			if (_watcher.Snapshot.Muted == true)
			{
				changed.TrySetResult(true);
			}
		};
		_zoom.Reading = _zoom.Reading with { Muted = true };
		await _watcher.RefreshAsync(CancellationToken.None);

		Assert.That(await changed.Task.WaitAsync(TimeSpan.FromSeconds(5)), Is.True);
	}

	[Test]
	public void Issues_appear_only_for_problems_in_zoom()
	{
		var now = _time.GetUtcNow();
		var inCall = new ZoomSnapshot { Observed = true, Status = ZoomStatus.InCall };

		Assert.Multiple(() =>
		{
			Assert.That(Ids(new ZoomSnapshot { Observed = true, Status = ZoomStatus.NotRunning }), Is.Empty);
			Assert.That(Ids(inCall), Is.Empty);
			Assert.That(Ids(inCall with { UnrecognisedSince = now.AddSeconds(-3) }), Is.Empty);
			Assert.That(Ids(inCall with { UnrecognisedSince = now.AddSeconds(-10) }), Is.EqualTo("language-not-supported"));
			Assert.That(Ids(inCall with { Status = ZoomStatus.ControlsHidden }), Is.EqualTo("controls-hidden"));
		});

		string Ids(ZoomSnapshot snapshot) => string.Join(" ", ZoomIssues.For(snapshot, now).Select(issue => issue.Id));
	}
}
