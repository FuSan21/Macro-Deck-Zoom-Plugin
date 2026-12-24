using FuSan21.ZoomPlugin.Zoom;

namespace FuSan21.ZoomPlugin.Tests;

/// <summary>A scripted Zoom: presses are recorded and change the reading the way the real app does.</summary>
internal sealed class FakeZoom : IZoomSurface, IDisposable
{
	private const int MeetingProcess = 20;
	private static readonly HashSet<int> _processes = [10, MeetingProcess];

	public static readonly ZoomReading Idle = new() { ZoomRunning = true, ProcessIds = _processes };

	public static readonly ZoomReading InCall = Idle with
	{
		MeetingProcessId = MeetingProcess,
		Window = MeetingWindow.Visible,
		ToolbarPresent = true,
		Muted = false,
		VideoOn = false,
		OwnTile = new OwnTile(false, false, false, false, ZoomFeedback.None),
	};

	public static readonly ZoomReading CallOver = Idle with { ProcessIds = new HashSet<int> { 10 } };

	private static readonly Dictionary<string, string> _movable = new()
	{
		[ZoomTokens.Chat] = "Chat row",
		[ZoomTokens.People] = "Participants row",
		[ZoomTokens.Share] = "Share row",
		[ZoomTokens.Record] = "Record row",
		[ZoomTokens.React] = "React row",
	};

	private static readonly Dictionary<string, ZoomFeedback> _feedback = new()
	{
		["Yes"] = ZoomFeedback.Yes,
		["No"] = ZoomFeedback.No,
		["Slow down"] = ZoomFeedback.SlowDown,
		["Speed up"] = ZoomFeedback.SpeedUp,
		["I'm away"] = ZoomFeedback.Away,
		["Be right back"] = ZoomFeedback.BeRightBack,
	};

	public ZoomReading Reading { get; set; } = Idle;

	public Exception? ReadError { get; set; }

	public List<string> Presses { get; } = [];

	public string PressLog => string.Join(" > ", Presses);

	public HashSet<ZoomArea> Open { get; } = [ZoomArea.More];

	public HashSet<string> Prompt { get; } = ["Leave meeting", "End meeting for all"];

	/// <summary>Accelerators of the buttons the user has on the toolbar. The others are under More.</summary>
	public HashSet<string> Pinned { get; } = [.. _movable.Keys];

	/// <summary>Others stay in the meeting, so a leaving host has to name a new one.</summary>
	public bool HostMustBeReplaced { get; set; }

	public bool ShowsOwnTile { get; set; } = true;

	public StopShareOutcome StopShare { get; set; } = StopShareOutcome.Clicked;

	/// <summary>What a press does. By default Zoom reacts like the real app.</summary>
	public Func<string, PressOutcome>? OnPress { get; set; }

	/// <summary>Runs before every look at a menu or prompt, to throw or to wait like a slow Zoom.</summary>
	public Func<CancellationToken, Task>? OnLook { get; set; }

	public bool Disposed { get; private set; }

	private string? _lastMovable;

	/// <summary>The tile stays the truth inside the fake, even when the plugin cannot see it.</summary>
	public OwnTile Tile { get; set; } = InCall.OwnTile!;

	public Task<ZoomReading> ReadAsync(int? followedProcessId, CancellationToken cancellationToken) =>
		ReadError is not null
			? Task.FromException<ZoomReading>(ReadError)
			: Task.FromResult(Reading.ToolbarPresent
				? Reading with
				{
					OwnTile = ShowsOwnTile ? Tile : null,
					RecordingLabel = Pinned.Contains(ZoomTokens.Record) || _lastMovable == "Record row" ? Tile.Recording : null,
				}
				: Reading);

	public Task<PressOutcome> PressAsync(ZoomTarget target, CancellationToken cancellationToken)
	{
		if (Find(target) is not { } label)
		{
			return Task.FromResult(PressOutcome.NotFound);
		}

		Presses.Add(label);
		if (target.Area == ZoomArea.More)
		{
			// Zoom shows the unpinned button that was used last on the toolbar.
			_lastMovable = label;
		}

		return Task.FromResult(OnPress?.Invoke(label) ?? React(label));
	}

	public PressOutcome React(string label)
	{
		switch (label)
		{
			case ZoomTokens.Microphone: Reading = Reading with { Muted = !Reading.Muted }; break;
			case ZoomTokens.Camera: Reading = Reading with { VideoOn = !Reading.VideoOn }; break;
			case ZoomTokens.Leave: Flip(ZoomArea.LeavePrompt); break;
			case "Leave meeting" when HostMustBeReplaced: Prompt.Clear(); Prompt.Add("Assign and leave"); break;
			case "Leave meeting" or "End meeting for all" or "Assign and leave": Open.Clear(); Reading = CallOver; break;
			case "More meeting controls": Flip(ZoomArea.More); break;
			case ZoomTokens.Chat or "Chat row": Reading = Reading with { ChatOpen = !(Reading.ChatOpen ?? false) }; break;
			case ZoomTokens.People or "Participants row": Reading = Reading with { PeopleOpen = !(Reading.PeopleOpen ?? false) }; break;
			case ZoomTokens.Share or "Share row": Flip(ZoomArea.SharePicker); break;
			case ZoomTokens.React or "React row": Open.Add(ZoomArea.Palette); break;
			case ZoomTokens.Record or "Record row" when !Tile.Recording: Tile = Tile with { Recording = true }; break;
			case "Record" or "Record row": Flip(ZoomArea.RecordingMenu); break;
			case "Stop recording": Open.Remove(ZoomArea.RecordingMenu); Tile = Tile with { Recording = false }; break;
			case "Raise hand": Set(Tile with { HandRaised = true, Feedback = ZoomFeedback.None }); break;
			case "Lower hand": Set(Tile with { HandRaised = false }); break;
			case "I'm back" or "I'm back Selected": Set(Tile with { Feedback = ZoomFeedback.None }); break;
			case "Rocket" when Reading.VideoOn != true: return PressOutcome.Disabled;
			case "Rocket": Set(Tile); break;
			default:
				Set(label.EndsWith(" Selected", StringComparison.Ordinal) ? Tile with { Feedback = ZoomFeedback.None }
					: _feedback.TryGetValue(label, out var feedback) ? Tile with { Feedback = feedback, HandRaised = false }
					: Tile with { ReactionShown = true });
				break;
		}

		return PressOutcome.Pressed;

		void Flip(ZoomArea area)
		{
			if (!Open.Remove(area))
			{
				Open.Add(area);
			}
		}

		void Set(OwnTile tile)
		{
			Tile = tile;
			Open.Remove(ZoomArea.Palette);
		}
	}

	public Task<bool> IsOpenAsync(ZoomArea area, CancellationToken cancellationToken) => Task.FromResult(Open.Contains(area));

	public async Task<bool> ExistsAsync(ZoomTarget target, CancellationToken cancellationToken)
	{
		if (OnLook is { } look)
		{
			await look(cancellationToken);
		}

		return Find(target) is not null;
	}

	public Task CloseAsync(ZoomArea area, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		Open.Remove(area);
		return Task.CompletedTask;
	}

	public Task<StopShareOutcome> ClickStopShareAsync(CancellationToken cancellationToken)
	{
		Presses.Add("click");
		if (StopShare == StopShareOutcome.Clicked)
		{
			Tile = Tile with { Sharing = false };
			Reading = Reading with { SharingToolbarVisible = false };
		}

		return Task.FromResult(StopShare);
	}

	public void Dispose() => Disposed = true;

	private string? Find(ZoomTarget target)
	{
		if (target.Area != ZoomArea.Toolbar && !Open.Contains(target.Area))
		{
			return null;
		}

		var labels = Labels(target.Area).ToHashSet();
		return target.Labels.FirstOrDefault(labels.Contains);
	}

	private IEnumerable<string> Labels(ZoomArea area) => area switch
	{
		ZoomArea.Toolbar =>
		[
			ZoomTokens.Microphone, ZoomTokens.Camera, ZoomTokens.Leave, "More meeting controls",
			// Zoom drops the accelerator from the button while recording.
			.. Pinned.Select(token => token == ZoomTokens.Record && Tile.Recording ? "Record" : token),
		],
		ZoomArea.More => _movable.Where(button => !Pinned.Contains(button.Key)).Select(button => button.Value),
		ZoomArea.LeavePrompt => Prompt,
		ZoomArea.RecordingMenu => ["Pause recording", "Stop recording"],
		ZoomArea.Palette =>
		[
			"Alt+Shift+4", "Alt+Shift+5", "Rocket", Tile.HandRaised ? "Lower hand" : "Raise hand",
			.. _feedback.Where(item => item.Value < ZoomFeedback.Away)
				.Select(item => item.Value == Tile.Feedback ? $"{item.Key} Selected" : item.Key),
			.. Tile.Feedback is ZoomFeedback.Away or ZoomFeedback.BeRightBack
				? new[] { "I'm back Selected", "I'm back" }
				: ["I'm away", "Be right back"],
		],
		_ => [],
	};
}

/// <summary>A clock on which every short wait passes at once. Longer ones pass when the test says so.</summary>
internal sealed class SkippingTime : TimeProvider
{
	private static readonly TimeSpan _longestSkipped = TimeSpan.FromMilliseconds(500);

	private readonly Lock _sync = new();
	private readonly List<ManualTimer> _timers = [];
	private DateTimeOffset _now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

	public override DateTimeOffset GetUtcNow()
	{
		lock (_sync)
		{
			return _now;
		}
	}

	public void Advance(double seconds) => Advance(TimeSpan.FromSeconds(seconds));

	public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
	{
		var timer = new ManualTimer(this, callback, state);
		timer.Change(dueTime, period);
		return timer;
	}

	private void Advance(TimeSpan time)
	{
		List<ManualTimer> due;
		lock (_sync)
		{
			_now += time;
			due = _timers.FindAll(timer => timer.DueAt <= _now);
			_timers.RemoveAll(due.Contains);
		}

		due.ForEach(timer => timer.Fire());
	}

	private sealed class ManualTimer(SkippingTime clock, TimerCallback callback, object? state) : ITimer
	{
		public DateTimeOffset DueAt { get; private set; }

		public void Fire() => ThreadPool.QueueUserWorkItem(_ => callback(state));

		public bool Change(TimeSpan dueTime, TimeSpan period)
		{
			lock (clock._sync)
			{
				clock._timers.Remove(this);
				if (dueTime < TimeSpan.Zero)
				{
					return true;
				}

				DueAt = clock._now + dueTime;
				clock._timers.Add(this);
			}

			if (dueTime <= _longestSkipped)
			{
				clock.Advance(dueTime);
			}

			return true;
		}

		public void Dispose()
		{
			lock (clock._sync)
			{
				clock._timers.Remove(this);
			}
		}

		public ValueTask DisposeAsync()
		{
			Dispose();
			return ValueTask.CompletedTask;
		}
	}
}
