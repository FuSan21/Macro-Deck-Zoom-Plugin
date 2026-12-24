using System.Threading.Channels;
using FuSan21.ZoomPlugin.Actions;
using MacroDeck.Sdk;
using MacroDeck.Sdk.Logging;
using Serilog;

namespace FuSan21.ZoomPlugin.Zoom;

/// <summary>
/// Follows Zoom while the integration runs. Every reading, also the ones actions ask for, goes through
/// <see cref="RefreshAsync"/>, so there is one snapshot and its changes are announced in order.
/// </summary>
public sealed class ZoomWatcher : IAsyncDisposable
{
	private static readonly TimeSpan _pollInCall = TimeSpan.FromMilliseconds(750);
	private static readonly TimeSpan _pollIdle = TimeSpan.FromSeconds(3);

	private readonly Func<IZoomSurface> _createSurface;
	private readonly TimeProvider _time;
	private readonly ILogger _logger;
	private readonly SemaphoreSlim _gate = new(1, 1);
	private readonly SemaphoreSlim _lifecycle = new(1, 1);
	private Session? _session;
	private bool _firstReading;

	public ZoomWatcher(Func<IZoomSurface> createSurface, TimeProvider time, ILogger logger)
	{
		_createSurface = createSurface;
		_time = time;
		_logger = logger.ForContext<ZoomWatcher>();
	}

	/// <summary>Raised after the snapshot changed, one call at a time. Handlers read <see cref="Snapshot"/>.</summary>
	public event Action? Changed;

	public ZoomSnapshot Snapshot { get; private set; } = ZoomSnapshot.Initial;

	/// <summary>The surface of the running session, or an error when the integration is stopped.</summary>
	public IZoomSurface Surface => _session?.Surface ?? throw new ZoomAutomationException("The Zoom watcher is not running.");

	public DateTimeOffset Now => _time.GetUtcNow();

	public TimeSpan? CallDuration => Snapshot.Call?.StartedAt is { } started ? _time.GetUtcNow() - started : null;

	public async Task StartAsync(IIntegrationContext context)
	{
		await _lifecycle.WaitAsync().ConfigureAwait(false);
		try
		{
			await StopSessionAsync().ConfigureAwait(false);

			// The call record is kept: after a reconnect the user may still be in the same call.
			_firstReading = true;
			Snapshot = Snapshot.Call is null
				? ZoomSnapshot.Initial
				: Snapshot with { Stale = true, HiddenSince = null, GoneSince = null, UnreadableSince = null };
			var session = new Session(_createSurface(), context);
			_session = session;
			session.Loops = Task.WhenAll(PollAsync(session), AnnounceAsync(session));
		}
		finally
		{
			_lifecycle.Release();
		}
	}

	public async Task StopAsync()
	{
		await _lifecycle.WaitAsync().ConfigureAwait(false);
		try
		{
			await StopSessionAsync().ConfigureAwait(false);
		}
		finally
		{
			_lifecycle.Release();
		}
	}

	/// <summary>Reads Zoom now. Throws <see cref="ZoomAutomationException"/> when it cannot be read.</summary>
	public async Task<ZoomSnapshot> RefreshAsync(CancellationToken cancellationToken)
	{
		await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			var session = _session ?? throw new ZoomAutomationException("The Zoom watcher is not running.");
			ZoomReading reading;
			try
			{
				reading = await session.Surface.ReadAsync(Snapshot.Call?.ProcessId, cancellationToken).ConfigureAwait(false);
			}
			catch (ZoomAutomationException)
			{
				var before = Snapshot;
				Snapshot = ZoomStateReader.Unreadable(before, _time.GetUtcNow());
				if (Snapshot != before)
				{
					session.Changes.Writer.TryWrite(true);
				}

				throw;
			}

			var previous = Snapshot;
			var (next, transitions) = ZoomStateReader.Next(previous, reading, _time.GetUtcNow());
			Snapshot = next;

			// What happened while the integration was stopped was not observed, so it is not announced.
			if (!_firstReading)
			{
				foreach (var transition in transitions)
				{
					ZoomEvents.Publish(session.Context.Events, transition);
				}
			}

			_firstReading = false;
			if (next != previous)
			{
				session.Changes.Writer.TryWrite(true);
			}

			return reading.ToolbarFailed ? throw new ZoomAutomationException("Zoom's meeting controls could not be read.") : next;
		}
		finally
		{
			_gate.Release();
		}
	}

	public async ValueTask DisposeAsync()
	{
		await StopAsync().ConfigureAwait(false);
		_gate.Dispose();
		_lifecycle.Dispose();
	}

	private async Task StopSessionAsync()
	{
		if (_session is not { } session)
		{
			return;
		}

		await session.Stopping.CancelAsync().ConfigureAwait(false);
		try
		{
			await session.Loops.ConfigureAwait(false);
		}
		finally
		{
			await _gate.WaitAsync().ConfigureAwait(false);
			_session = null;
			_gate.Release();
			(session.Surface as IDisposable)?.Dispose();
			session.Stopping.Dispose();
		}
	}

	private async Task PollAsync(Session session)
	{
		var failures = new FailureEpisodeTracker(time: _time);
		var stopping = session.Stopping.Token;
		while (!stopping.IsCancellationRequested)
		{
			try
			{
				await RefreshAsync(stopping).ConfigureAwait(false);
				if (failures.RecordSuccess() is { } ended)
				{
					_logger.Information("Zoom can be read again after {Failures} failed attempts.", ended.Failures);
				}
			}
			catch (OperationCanceledException) when (stopping.IsCancellationRequested)
			{
				return;
			}
			catch (Exception exception)
			{
				if (failures.RecordFailure(exception.Message).Kind != FailureEpisodeSignalKind.Quiet)
				{
					_logger.Warning(exception, "Zoom cannot be read right now.");
				}
			}

			try
			{
				await Task.Delay(Snapshot.Call is null ? _pollIdle : _pollInCall, _time, stopping).ConfigureAwait(false);
			}
			catch (OperationCanceledException)
			{
				return;
			}
		}
	}

	/// <summary>Asks Macro Deck to read changed values. Uses the session's token, so a cancelled action loses nothing.</summary>
	private async Task AnnounceAsync(Session session)
	{
		var failures = new FailureEpisodeTracker(time: _time);
		var stopping = session.Stopping.Token;
		var announced = ZoomSnapshot.Initial;
		try
		{
			await foreach (var _ in session.Changes.Reader.ReadAllAsync(stopping).ConfigureAwait(false))
			{
				var snapshot = Snapshot;
				var icons = ActionIcons.Changed(announced, snapshot).ToList();
				announced = snapshot;

				// One of them failing must not keep the others from being told.
				string? failed = null;
				await TryAsync(() =>
				{
					Changed?.Invoke();
					return Task.CompletedTask;
				}).ConfigureAwait(false);
				await TryAsync(() => session.Context.Variables.RequestDefinitionRefreshAsync(ZoomVariables.Ids, stopping)).ConfigureAwait(false);
				foreach (var action in icons)
				{
					await TryAsync(() => session.Context.Widgets.InvalidateIconAsync(action, stopping)).ConfigureAwait(false);
				}

				if (failed is null)
				{
					failures.RecordSuccess();
				}
				else if (failures.RecordFailure(failed).Kind != FailureEpisodeSignalKind.Quiet)
				{
					_logger.Warning("A change in Zoom could not be announced: {Error}", failed);
				}

				async Task TryAsync(Func<Task> notify)
				{
					try
					{
						await notify().ConfigureAwait(false);
					}
					catch (Exception exception) when (!stopping.IsCancellationRequested)
					{
						failed = exception.Message;
					}
				}
			}
		}
		catch (OperationCanceledException) when (stopping.IsCancellationRequested)
		{
		}
	}

	private sealed class Session(IZoomSurface surface, IIntegrationContext context)
	{
		public IZoomSurface Surface { get; } = surface;

		public IIntegrationContext Context { get; } = context;

		public CancellationTokenSource Stopping { get; } = new();

		// One pending signal is enough: Macro Deck reads the newest values when it gets to them.
		public Channel<bool> Changes { get; } = Channel.CreateBounded<bool>(
			new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

		public Task Loops { get; set; } = Task.CompletedTask;
	}
}
