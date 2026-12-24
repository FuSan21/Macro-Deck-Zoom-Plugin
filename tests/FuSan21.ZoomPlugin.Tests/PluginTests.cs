using FuSan21.ZoomPlugin.Zoom;
using MacroDeck.Plugin.Testing;
using MacroDeck.Sdk.Actions;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace FuSan21.ZoomPlugin.Tests;

/// <summary>The plugin as Macro Deck drives it, with only Zoom itself replaced.</summary>
[TestFixture]
public sealed partial class PluginTests
{
	private FakeZoom _zoom;
	private SkippingTime _time;
	private ZoomWatcher _watcher;
	private ZoomController _controller;
	private PluginTestHarness _harness;

	[SetUp]
	public async Task Start()
	{
		_zoom = new FakeZoom();
		_time = new SkippingTime();
		_watcher = new ZoomWatcher(() => _zoom, _time, Serilog.Core.Logger.None);
		_controller = new ZoomController(_watcher, _time);
		_harness = PluginTestHarness.Create(builder =>
		{
			builder.UseLocalization(Strings.LocalizationCatalog).RegisterIntegration<PluginIntegration>();
			builder.Services.AddSingleton(_watcher);
			builder.Services.AddSingleton(_controller);
			builder.Services.AddSingleton(new Widgets.CallStatusWidget(_watcher, _time));
		});
		await _harness.InitializeIntegrationsAsync();
		await _watcher.RefreshAsync(CancellationToken.None);
	}

	[TearDown]
	public async Task Stop()
	{
		await _harness.DisposeAsync();
		await _watcher.DisposeAsync();
		_controller.Dispose();
		_zoom.Dispose();
	}

	private async Task JoinAsync()
	{
		_zoom.Reading = FakeZoom.InCall;
		await _watcher.RefreshAsync(CancellationToken.None);
	}

	private Task<CapabilityInvocationOutcome> RunAsync(string action, string parameter, string value) =>
		_harness.Actions.ExecuteAsync(action, new Dictionary<string, object?> { [parameter] = value });

	private static void AssertFailed(CapabilityInvocationOutcome outcome, string code)
	{
		Assert.That(outcome.Succeeded, Is.False);
		Assert.That(outcome.Error!.ToString(), Does.Contain(code));
	}

	[TestCase("toggle", false, true, 1)]
	[TestCase("mute", false, true, 1)]
	[TestCase("mute", true, true, 0)]
	[TestCase("unmute", true, false, 1)]
	[TestCase("unmute", false, false, 0)]
	public async Task The_microphone_reaches_the_wanted_state(string mode, bool before, bool after, int presses)
	{
		await JoinAsync();
		_zoom.Reading = _zoom.Reading with { Muted = before };

		var outcome = await RunAsync("microphone", "mode", mode);

		Assert.That(outcome.Succeeded, Is.True, outcome.Error?.ToString());
		Assert.That(_zoom.Reading.Muted, Is.EqualTo(after));
		Assert.That(_zoom.Presses, Has.Count.EqualTo(presses));
	}

	[TestCase("on", true)]
	[TestCase("off", false)]
	[TestCase("toggle", true)]
	public async Task The_camera_reaches_the_wanted_state(string mode, bool after)
	{
		await JoinAsync();

		Assert.That((await RunAsync("camera", "mode", mode)).Succeeded, Is.True);
		Assert.That(_zoom.Reading.VideoOn, Is.EqualTo(after));
	}

	[TestCase("toggle")]
	[TestCase("mute")]
	public async Task An_unknown_microphone_state_presses_nothing(string mode)
	{
		await JoinAsync();
		_zoom.Reading = _zoom.Reading with { Muted = null };

		AssertFailed(await RunAsync("microphone", "mode", mode), ActionErrorCodes.Unavailable);
		Assert.That(_zoom.Presses, Is.Empty);
	}

	[Test]
	public async Task An_action_that_cannot_read_zoom_presses_nothing()
	{
		await JoinAsync();
		_zoom.ReadError = new ZoomAutomationException("test");

		AssertFailed(await RunAsync("microphone", "mode", "mute"), ActionErrorCodes.ProviderError);
		Assert.That(_zoom.Presses, Is.Empty);
	}

	[Test]
	public async Task A_press_without_an_effect_is_not_a_success()
	{
		await JoinAsync();
		_zoom.OnPress = _ => PressOutcome.Pressed;

		AssertFailed(await RunAsync("microphone", "mode", "mute"), ActionErrorCodes.Timeout);
		Assert.That(_zoom.Presses, Has.Count.EqualTo(1));
	}

	[Test]
	public async Task A_press_that_timed_out_but_worked_is_a_success_and_is_not_repeated()
	{
		await JoinAsync();
		_zoom.OnPress = label =>
		{
			_zoom.React(label);
			return PressOutcome.Uncertain;
		};

		Assert.That((await RunAsync("microphone", "mode", "mute")).Succeeded, Is.True);
		Assert.That(_zoom.Presses, Has.Count.EqualTo(1));
	}

	[TestCase(PressOutcome.Disabled, ActionErrorCodes.ProviderRejected)]
	[TestCase(PressOutcome.Refused, ActionErrorCodes.ProviderRejected)]
	[TestCase(PressOutcome.NotFound, ActionErrorCodes.Unavailable)]
	public async Task A_press_that_did_not_happen_is_explained(PressOutcome press, string code)
	{
		await JoinAsync();
		_zoom.OnPress = _ => press;

		AssertFailed(await RunAsync("microphone", "mode", "mute"), code);
	}

	[Test]
	public async Task Actions_outside_a_call_say_why()
	{
		AssertFailed(await RunAsync("microphone", "mode", "mute"), ActionErrorCodes.Unavailable);
		_zoom.Reading = new ZoomReading();
		AssertFailed(await RunAsync("leave-call", "how", "leave"), ActionErrorCodes.NotConnected);
	}

	[Test]
	public async Task Two_quick_presses_both_reach_zoom()
	{
		await JoinAsync();
		var last = DateTimeOffset.MinValue;
		_zoom.OnPress = label =>
		{
			// Zoom takes a press that comes too soon and does nothing with it.
			var tooSoon = _time.GetUtcNow() - last < TimeSpan.FromMilliseconds(250);
			last = _time.GetUtcNow();
			return tooSoon ? PressOutcome.Pressed : _zoom.React(label);
		};

		Assert.That((await RunAsync("microphone", "mode", "toggle")).Succeeded, Is.True);
		Assert.That((await RunAsync("microphone", "mode", "toggle")).Succeeded, Is.True);
	}

	[Test]
	public async Task An_unknown_mode_is_refused()
	{
		await JoinAsync();
		AssertFailed(await RunAsync("microphone", "mode", "louder"), ActionErrorCodes.InvalidParameter);
	}

	[TestCase("leave", "Leave meeting")]
	[TestCase("end-for-all", "End meeting for all")]
	public async Task Leaving_answers_zooms_prompt(string how, string answer)
	{
		await JoinAsync();

		Assert.That((await RunAsync("leave-call", "how", how)).Succeeded, Is.True);
		Assert.That(_zoom.PressLog, Is.EqualTo($"{ZoomTokens.Leave} > {answer}"));
	}

	[Test]
	public async Task A_leaving_host_chooses_the_new_host_in_zoom()
	{
		await JoinAsync();
		_zoom.HostMustBeReplaced = true;

		Assert.That((await RunAsync("leave-call", "how", "leave")).Succeeded, Is.True);
		Assert.That(_zoom.PressLog, Is.EqualTo($"{ZoomTokens.Leave} > Leave meeting"));
		Assert.That(_zoom.Open, Does.Contain(ZoomArea.LeavePrompt));
	}

	[TestCase(true, "Alt+Q > Leave meeting > Assign and leave")]
	[TestCase(false, "Alt+Q > Leave meeting")]
	public async Task A_leaving_host_can_accept_zooms_choice(bool othersStay, string presses)
	{
		await JoinAsync();
		_zoom.HostMustBeReplaced = othersStay;

		Assert.That((await RunAsync("leave-call", "how", "leave-and-assign-host")).Succeeded, Is.True);
		Assert.That(_zoom.PressLog, Is.EqualTo(presses));
		Assert.That(_watcher.Snapshot.Call, Is.Null);
	}

	[Test]
	public async Task A_refused_recording_points_to_zooms_message()
	{
		await JoinAsync();
		_zoom.Open.Add(ZoomArea.Message);
		_zoom.OnPress = _ => PressOutcome.Pressed;

		AssertFailed(await RunAsync("recording", "mode", "start"), ActionErrorCodes.ProviderRejected);
	}

	[Test]
	public async Task A_prompt_that_is_already_open_is_answered_directly()
	{
		await JoinAsync();
		_zoom.Open.Add(ZoomArea.LeavePrompt);

		Assert.That((await RunAsync("leave-call", "how", "leave")).Succeeded, Is.True);
		Assert.That(_zoom.PressLog, Is.EqualTo("Leave meeting"));
	}

	[Test]
	public async Task A_participant_cannot_end_the_meeting_and_the_prompt_stays_open()
	{
		await JoinAsync();
		_zoom.Prompt.Remove("End meeting for all");

		AssertFailed(await RunAsync("leave-call", "how", "end-for-all"), ActionErrorCodes.PermissionDenied);
		Assert.That(_zoom.Open, Does.Contain(ZoomArea.LeavePrompt));
	}

	[Test]
	public async Task A_prompt_in_another_language_is_not_a_missing_permission()
	{
		await JoinAsync();
		_zoom.Prompt.Clear();

		AssertFailed(await RunAsync("leave-call", "how", "end-for-all"), ActionErrorCodes.Unavailable);
	}

	[Test]
	public async Task The_call_events_carry_the_duration()
	{
		await JoinAsync();
		_time.Advance(90);
		_zoom.Reading = FakeZoom.CallOver;
		await _watcher.RefreshAsync(CancellationToken.None);

		var published = _harness.Context.Events.Published;
		Assert.That(string.Join(" > ", published.Select(item => item.EventId)), Is.EqualTo("call-started > call-ended"));
		Assert.That(published[1].Parameters!.Value.GetProperty("duration").GetDouble(), Is.EqualTo(90));
	}

	[Test]
	public async Task A_reconnect_during_a_call_keeps_the_call_and_replaces_the_surface()
	{
		await JoinAsync();
		var call = _watcher.Snapshot.Call;
		var first = _zoom;
		_zoom = new FakeZoom { Reading = FakeZoom.InCall };

		await _harness.InitializeIntegrationsAsync();
		await _watcher.RefreshAsync(CancellationToken.None);

		Assert.Multiple(() =>
		{
			Assert.That(first.Disposed, Is.True);
			Assert.That(_watcher.Snapshot.Call, Is.EqualTo(call));
			Assert.That(_harness.Context.Events.Published, Has.Count.EqualTo(1));
		});
	}

	[Test]
	public void Variables_are_unavailable_when_unknown_and_never_false()
	{
		var inCall = ZoomSnapshot.Initial with
		{
			Observed = true, Status = ZoomStatus.InCall, Call = new CallRecord(20, null), Muted = true,
		};

		Assert.Multiple(() =>
		{
			Assert.That(Read("status", inCall), Is.EqualTo(MacroDeck.Sdk.Variables.VariableReading.Of("in_call")));
			Assert.That(Read("is-muted", inCall), Is.EqualTo(MacroDeck.Sdk.Variables.VariableReading.Of(true)));
			Assert.That(Read("is-sharing", inCall), Is.EqualTo(MacroDeck.Sdk.Variables.VariableReading.Unavailable));
			Assert.That(Read("call-duration", inCall), Is.EqualTo(MacroDeck.Sdk.Variables.VariableReading.Unavailable));
			Assert.That(Read("in-meeting", inCall with { Call = null, Status = ZoomStatus.Idle }),
				Is.EqualTo(MacroDeck.Sdk.Variables.VariableReading.Of(false)));
			Assert.That(Read("status", ZoomSnapshot.Initial), Is.EqualTo(MacroDeck.Sdk.Variables.VariableReading.Unavailable));
		});

		static MacroDeck.Sdk.Variables.VariableReading Read(string id, ZoomSnapshot snapshot) =>
			ZoomVariables.Read(id, snapshot, null);
	}

	[Test]
	public void Every_string_has_text()
	{
		foreach (var key in Strings.LocalizationCatalog.KeysOf("en"))
		{
			Assert.That(Strings.LocalizationCatalog.TryGetTemplate("en", key, out var text) && text!.Length > 0, Is.True, key);
		}
	}
}
