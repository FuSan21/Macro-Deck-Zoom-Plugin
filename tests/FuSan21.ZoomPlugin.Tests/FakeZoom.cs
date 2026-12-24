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

	public ZoomReading Reading { get; set; } = Idle;

	public Exception? ReadError { get; set; }

	public List<string> Presses { get; } = [];

	public HashSet<ZoomArea> Open { get; } = [];

	public HashSet<string> Prompt { get; } = ["Leave meeting", "End meeting for all"];

	/// <summary>What a press does. By default Zoom reacts like the real app.</summary>
	public Func<string, PressOutcome>? OnPress { get; set; }

	public bool Disposed { get; private set; }

	public Task<ZoomReading> ReadAsync(int? followedProcessId, CancellationToken cancellationToken) =>
		ReadError is null ? Task.FromResult(Reading) : Task.FromException<ZoomReading>(ReadError);

	public Task<PressOutcome> PressAsync(ZoomTarget target, CancellationToken cancellationToken)
	{
		var label = target.Labels[0];
		Presses.Add(label);
		return Task.FromResult(OnPress?.Invoke(label) ?? React(label));
	}

	public PressOutcome React(string label)
	{
		switch (label)
		{
			case ZoomTokens.Microphone: Reading = Reading with { Muted = !Reading.Muted }; break;
			case ZoomTokens.Camera: Reading = Reading with { VideoOn = !Reading.VideoOn }; break;
			case ZoomTokens.Leave when !Open.Remove(ZoomArea.LeavePrompt): Open.Add(ZoomArea.LeavePrompt); break;
			case "Leave meeting" or "End meeting for all": Open.Clear(); Reading = CallOver; break;
		}

		return PressOutcome.Pressed;
	}

	public Task<bool> IsOpenAsync(ZoomArea area, CancellationToken cancellationToken) => Task.FromResult(Open.Contains(area));

	public Task<bool> ExistsAsync(ZoomTarget target, CancellationToken cancellationToken) =>
		Task.FromResult(Open.Contains(target.Area) && target.Labels.Any(Prompt.Contains));

	public Task<StopShareOutcome> ClickStopShareAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

	public void Dispose() => Disposed = true;
}

/// <summary>A clock on which every short wait passes at once, so confirmation limits need no real time.</summary>
internal sealed class SkippingTime : TimeProvider
{
	private readonly Lock _sync = new();
	private DateTimeOffset _now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

	/// <summary>Longer waits, such as the watcher's poll, never end, so a test controls every reading.</summary>
	private static readonly TimeSpan _longestSkipped = TimeSpan.FromMilliseconds(500);

	public override DateTimeOffset GetUtcNow()
	{
		lock (_sync)
		{
			return _now;
		}
	}

	public void Advance(double seconds)
	{
		lock (_sync)
		{
			_now += TimeSpan.FromSeconds(seconds);
		}
	}

	public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
	{
		if (dueTime >= TimeSpan.Zero && dueTime <= _longestSkipped)
		{
			Advance(dueTime.TotalSeconds);
			ThreadPool.QueueUserWorkItem(_ => callback(state));
		}

		return new NoTimer();
	}

	private sealed class NoTimer : ITimer
	{
		public bool Change(TimeSpan dueTime, TimeSpan period) => true;

		public void Dispose()
		{
		}

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}
}
