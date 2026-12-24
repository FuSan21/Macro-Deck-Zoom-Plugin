using MacroDeck.Sdk.Actions;

namespace FuSan21.ZoomPlugin.Zoom;

/// <summary>How a two-state control is read and what its states are called.</summary>
public sealed record ZoomSwitch(Func<ZoomSnapshot, bool?> Read, string OnState, string OffState)
{
	public string StateOf(bool on) => on ? OnState : OffState;
}

public enum LeaveChoice
{
	/// <summary>Leave, and let the user pick a new host if Zoom asks for one.</summary>
	Leave,

	/// <summary>Leave, and accept the new host Zoom suggests.</summary>
	LeaveAndAssignHost,
	EndForAll,
}

/// <summary>Carries out the actions. Reads only through the watcher and presses one thing at a time.</summary>
public sealed partial class ZoomController(ZoomWatcher watcher, TimeProvider time) : IDisposable
{
	/// <summary>Limit for a whole action, including the wait for the one before it.</summary>
	private static readonly TimeSpan _actionLimit = TimeSpan.FromSeconds(10);
	private static readonly TimeSpan _confirmLimit = TimeSpan.FromSeconds(3);
	private static readonly TimeSpan _leaveLimit = TimeSpan.FromSeconds(5);
	private static readonly TimeSpan _promptLimit = TimeSpan.FromSeconds(2);
	private static readonly TimeSpan _step = TimeSpan.FromMilliseconds(100);

	/// <summary>Zoom ignores a press that directly follows another one. A gap of 0.25 s was enough.</summary>
	private static readonly TimeSpan _pressGap = TimeSpan.FromMilliseconds(400);

	private static readonly ZoomTarget _leaveButton = new(ZoomArea.Toolbar, LabelMatch.Token, ZoomTokens.Leave);
	private static readonly ZoomTarget _leaveMeeting = new(ZoomArea.LeavePrompt, LabelMatch.Exact, "Leave meeting");
	private static readonly ZoomTarget _endForAll = new(ZoomArea.LeavePrompt, LabelMatch.Exact, "End meeting for all");
	private static readonly ZoomTarget _assignAndLeave = new(ZoomArea.LeavePrompt, LabelMatch.Exact, "Assign and leave");

	private readonly SemaphoreSlim _turn = new(1, 1);
	private DateTimeOffset _lastPress = DateTimeOffset.MinValue;

	/// <summary>Switches a toolbar button that is always there: microphone or camera.</summary>
	/// <param name="wanted">The state to reach, or null to toggle.</param>
	public Task<ActionResult> SwitchAsync(ZoomSwitch control, string token, bool? wanted, CancellationToken cancellationToken) =>
		RunAsync(async stop =>
		{
			var snapshot = await watcher.RefreshAsync(stop).ConfigureAwait(false);
			if (NoCall(snapshot) is { } problem)
			{
				return problem;
			}

			if (control.Read(snapshot) is not { } current || snapshot.Stale)
			{
				return ActionResult.Failed(ActionErrorCodes.Unavailable, Strings.Errors.StateUnknown());
			}

			var target = wanted ?? !current;
			var state = control.StateOf(target);
			if (current == target)
			{
				return ActionResult.Success(state);
			}

			var pressed = await PressAsync(new ZoomTarget(ZoomArea.Toolbar, LabelMatch.Token, token), stop).ConfigureAwait(false);
			if (PressProblem(pressed) is { } failure)
			{
				return failure;
			}

			return await WaitAsync(() => SeesAsync(next => !next.Stale && control.Read(next) == target, stop), _confirmLimit, stop).ConfigureAwait(false)
				? ActionResult.Success(state)
				: ActionResult.Failed(ActionErrorCodes.Timeout, Strings.Errors.NotConfirmed());
		}, cancellationToken);

	public Task<ActionResult> LeaveAsync(LeaveChoice choice, CancellationToken cancellationToken) =>
		RunAsync(async token =>
		{
			// The user may already have pressed End, which would close the prompt on a second press. Zoom takes the
			// toolbar away while it asks, so an open prompt counts even when the controls are reported as hidden.
			var snapshot = await watcher.RefreshAsync(token).ConfigureAwait(false);
			var surface = watcher.Surface;
			if (snapshot.Call is null || !await surface.IsOpenAsync(ZoomArea.LeavePrompt, token).ConfigureAwait(false))
			{
				if (NoCall(snapshot) is { } problem)
				{
					return problem;
				}

				if (PressProblem(await PressAsync(_leaveButton, token).ConfigureAwait(false)) is { } failure)
				{
					return failure;
				}
			}

			// The list of new hosts is a step of leaving, but not of ending the meeting.
			var ending = choice == LeaveChoice.EndForAll;
			var answer = ending ? _endForAll : _leaveMeeting;
			if (!await WaitAsync(async () => await surface.ExistsAsync(answer, token).ConfigureAwait(false)
				|| (!ending && await surface.ExistsAsync(_assignAndLeave, token).ConfigureAwait(false)), _promptLimit, token).ConfigureAwait(false))
			{
				// The prompt stays open, so the user can still choose.
				return ending && await surface.ExistsAsync(_leaveMeeting, token).ConfigureAwait(false)
					? ActionResult.Failed(ActionErrorCodes.PermissionDenied, Strings.Errors.NotHost())
					: ending && await surface.ExistsAsync(_assignAndLeave, token).ConfigureAwait(false)
						? ActionResult.Failed(ActionErrorCodes.Unavailable, Strings.Errors.HostListOpen())
						: ActionResult.Failed(ActionErrorCodes.Unavailable, Strings.Errors.PromptNotRecognised());
			}

			if (await surface.ExistsAsync(answer, token).ConfigureAwait(false)
				&& PressProblem(await PressAsync(answer, token).ConfigureAwait(false)) is { } refused)
			{
				return refused;
			}

			// A host who leaves others behind is asked for a new host first.
			var asked = false;
			var left = await WaitAsync(async () =>
				(asked = await surface.ExistsAsync(_assignAndLeave, token).ConfigureAwait(false))
				|| await SeesAsync(next => next.Call is null, token).ConfigureAwait(false), _leaveLimit, token).ConfigureAwait(false);
			if (asked && choice != LeaveChoice.LeaveAndAssignHost)
			{
				return ActionResult.Accepted(Strings.Status.ChooseNewHost());
			}

			if (asked)
			{
				if (PressProblem(await PressAsync(_assignAndLeave, token).ConfigureAwait(false)) is { } notAssigned)
				{
					return notAssigned;
				}

				left = await WaitAsync(() => SeesAsync(next => next.Call is null, token), _leaveLimit, token).ConfigureAwait(false);
			}

			return left ? ActionResult.Success() : ActionResult.Failed(ActionErrorCodes.Timeout, Strings.Errors.NotConfirmed());
		}, cancellationToken);

	public void Dispose() => _turn.Dispose();

	private static ActionResult? NoCall(ZoomSnapshot snapshot) => snapshot.Status switch
	{
		ZoomStatus.InCall => null,
		ZoomStatus.NotRunning => ActionResult.Failed(ActionErrorCodes.NotConnected, Strings.Errors.NotRunning()),
		ZoomStatus.ControlsHidden => ActionResult.Failed(ActionErrorCodes.Unavailable, Strings.Errors.ControlsHidden()),
		_ => ActionResult.Failed(ActionErrorCodes.Unavailable, Strings.Errors.NotInMeeting()),
	};

	/// <summary>Null when the press happened or may have happened; the caller then looks at the result.</summary>
	private static ActionResult? PressProblem(PressOutcome outcome) => outcome switch
	{
		PressOutcome.Pressed or PressOutcome.Uncertain => null,
		PressOutcome.NotFound => ActionResult.Failed(ActionErrorCodes.Unavailable, Strings.Errors.ButtonNotFound()),
		PressOutcome.Disabled => ActionResult.Failed(ActionErrorCodes.ProviderRejected, Strings.Errors.ButtonDisabled()),
		_ => ActionResult.Failed(ActionErrorCodes.ProviderRejected, Strings.Errors.PressRefused()),
	};

	private async Task WaitForGapAsync(CancellationToken cancellationToken)
	{
		var wait = _lastPress + _pressGap - time.GetUtcNow();
		if (wait > TimeSpan.Zero)
		{
			await Task.Delay(wait, time, cancellationToken).ConfigureAwait(false);
		}
	}

	private async Task<PressOutcome> PressAsync(ZoomTarget target, CancellationToken cancellationToken)
	{
		await WaitForGapAsync(cancellationToken).ConfigureAwait(false);
		var outcome = await watcher.Surface.PressAsync(target, cancellationToken).ConfigureAwait(false);
		if (outcome is PressOutcome.Pressed or PressOutcome.Uncertain)
		{
			_lastPress = time.GetUtcNow();
		}

		return outcome;
	}

	/// <summary>The result when Zoom did not do what was asked: it may be showing the reason or a question.</summary>
	private async Task<ActionResult> NotDoneAsync(ActionResult otherwise, CancellationToken cancellationToken) =>
		await watcher.Surface.IsOpenAsync(ZoomArea.Message, cancellationToken).ConfigureAwait(false)
			? ActionResult.Failed(ActionErrorCodes.ProviderRejected, Strings.Errors.ZoomShowsMessage())
			: otherwise;

	private async Task<bool> SeesAsync(Func<ZoomSnapshot, bool> expected, CancellationToken cancellationToken) =>
		expected(await watcher.RefreshAsync(cancellationToken).ConfigureAwait(false));

	private async Task<bool> WaitAsync(Func<Task<bool>> condition, TimeSpan limit, CancellationToken cancellationToken)
	{
		var deadline = time.GetUtcNow() + limit;
		while (!await IsTrueAsync().ConfigureAwait(false))
		{
			if (time.GetUtcNow() >= deadline)
			{
				return false;
			}

			await Task.Delay(_step, time, cancellationToken).ConfigureAwait(false);
		}

		return true;

		async Task<bool> IsTrueAsync()
		{
			try
			{
				return await condition().ConfigureAwait(false);
			}
			catch (ZoomAutomationException)
			{
				// Zoom rebuilds its windows after a press; the next look decides.
				return false;
			}
		}
	}

	/// <summary>Closes a menu this action opened, also after a failure or cancellation.</summary>
	private async Task CloseAsync(ZoomArea area)
	{
		using var limit = new CancellationTokenSource(_promptLimit, time);
		try
		{
			// Menus appear with a delay, so one opened by the last press can still be on its way.
			for (var i = 0; i < 4; i++)
			{
				await watcher.Surface.CloseAsync(area, limit.Token).ConfigureAwait(false);
				await Task.Delay(_step, time, limit.Token).ConfigureAwait(false);
			}
		}
		catch (Exception exception) when (exception is ZoomAutomationException or OperationCanceledException)
		{
			// Only tidying up: the result of the action matters more.
		}
	}

	private async Task<ActionResult> RunAsync(Func<CancellationToken, Task<ActionResult>> action, CancellationToken cancellationToken)
	{
		using var timer = new CancellationTokenSource(_actionLimit, time);
		using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timer.Token);
		try
		{
			await _turn.WaitAsync(limit.Token).ConfigureAwait(false);
			try
			{
				return await action(limit.Token).ConfigureAwait(false);
			}
			finally
			{
				_turn.Release();
			}
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			return ActionResult.Failed(ActionErrorCodes.Timeout, Strings.Errors.NotConfirmed());
		}
		catch (ZoomAutomationException)
		{
			return ActionResult.Failed(ActionErrorCodes.ProviderError, Strings.Errors.CannotRead());
		}
	}
}
