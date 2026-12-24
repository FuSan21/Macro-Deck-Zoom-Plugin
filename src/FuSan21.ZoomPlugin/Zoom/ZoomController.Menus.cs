using MacroDeck.Sdk.Actions;

namespace FuSan21.ZoomPlugin.Zoom;

/// <summary>A button that the user can unpin from the toolbar: its accelerator, and its entry under "More".</summary>
public sealed record MovableButton(string Token, string MoreEntry);

/// <summary>A lasting choice in the reactions palette and the labels it has while off and on.</summary>
/// <param name="LabelsTellState">False when two choices share the label that turns them off.</param>
public sealed record PaletteSwitch(ZoomTarget TurnOn, ZoomTarget TurnOff, bool LabelsTellState = true);

/// <summary>The operations that go through one of Zoom's menus, panels or prompts.</summary>
public sealed partial class ZoomController
{
	public static readonly MovableButton Chat = new(ZoomTokens.Chat, "Chat row");
	public static readonly MovableButton People = new(ZoomTokens.People, "Participants row");
	private static readonly MovableButton _share = new(ZoomTokens.Share, "Share row");
	private static readonly MovableButton _record = new(ZoomTokens.Record, "Record row");
	private static readonly MovableButton _react = new(ZoomTokens.React, "React row");

	private static readonly ZoomTarget _more = new(ZoomArea.Toolbar, LabelMatch.Exact, "More meeting controls");
	private static readonly ZoomTarget _recordWhileOn = new(ZoomArea.Toolbar, LabelMatch.Exact, "Record");
	private static readonly ZoomTarget _stopRecording = new(ZoomArea.RecordingMenu, LabelMatch.Exact, "Stop recording");
	private static readonly TimeSpan _reactionLimit = TimeSpan.FromSeconds(1.5);

	public Task<ActionResult> PanelAsync(ZoomSwitch control, MovableButton button, bool? wanted, CancellationToken cancellationToken) =>
		RunAsync(async stop =>
		{
			var snapshot = await watcher.RefreshAsync(stop).ConfigureAwait(false);
			if (NoCall(snapshot) is { } problem)
			{
				return problem;
			}

			var current = snapshot.Stale ? null : control.Read(snapshot);
			if (current is null && wanted is not null)
			{
				return ActionResult.Failed(ActionErrorCodes.Unavailable, Strings.Errors.StateUnknown());
			}

			if (current is not null && current == wanted)
			{
				return ActionResult.Success(control.StateOf(current.Value));
			}

			if (PressProblem(await PressMovableAsync(button, stop).ConfigureAwait(false)) is { } failure)
			{
				return failure;
			}

			if (current is { } before)
			{
				return await WaitAsync(() => SeesAsync(next => control.Read(next) == !before, stop), _confirmLimit, stop).ConfigureAwait(false)
					? ActionResult.Success(control.StateOf(!before))
					: ActionResult.Failed(ActionErrorCodes.Timeout, Strings.Errors.NotConfirmed());
			}

			return ActionResult.Accepted(Strings.Status.Sent());
		}, cancellationToken);

	public Task<ActionResult> RecordAsync(ZoomSwitch control, bool? wanted, CancellationToken cancellationToken) =>
		RunAsync(async stop =>
		{
			var snapshot = await watcher.RefreshAsync(stop).ConfigureAwait(false);
			if (NoCall(snapshot) is { } problem)
			{
				return problem;
			}

			// Never press on a guess: that could start a recording nobody asked for.
			if (control.Read(snapshot) is not { } current || snapshot.Stale)
			{
				return ActionResult.Failed(ActionErrorCodes.Unavailable, Strings.Errors.StateUnknown());
			}

			var target = wanted ?? !current;
			if (current == target)
			{
				return ActionResult.Success(control.StateOf(target));
			}

			var failure = target
				? PressProblem(await PressMovableAsync(_record, stop).ConfigureAwait(false))
				: await StopRecordingAsync(stop).ConfigureAwait(false);
			return failure ?? (await WaitAsync(() => SeesAsync(next => control.Read(next) == target, stop), _confirmLimit, stop).ConfigureAwait(false)
				? ActionResult.Success(control.StateOf(target))
				: await NotDoneAsync(ActionResult.Failed(ActionErrorCodes.Timeout, Strings.Errors.NotConfirmed()), stop).ConfigureAwait(false));
		}, cancellationToken);

	/// <param name="wanted">False to stop, or null to toggle. Zoom's own window asks what to share.</param>
	public Task<ActionResult> ShareAsync(ZoomSwitch control, bool? wanted, CancellationToken cancellationToken) =>
		RunAsync(async stop =>
		{
			var snapshot = await watcher.RefreshAsync(stop).ConfigureAwait(false);
			if (NoCall(snapshot) is { } problem)
			{
				return problem;
			}

			var sharing = snapshot.Stale ? null : control.Read(snapshot);
			if (sharing == true)
			{
				return await StopShareAsync(control, stop).ConfigureAwait(false);
			}

			if (wanted == false)
			{
				return sharing == false
					? ActionResult.Success(control.OffState)
					: ActionResult.Failed(ActionErrorCodes.Unavailable, Strings.Errors.StateUnknown());
			}

			// An unknown state is fine here: the picker only opens and shares nothing by itself.
			var surface = watcher.Surface;
			if (!await surface.IsOpenAsync(ZoomArea.SharePicker, stop).ConfigureAwait(false)
				&& PressProblem(await PressMovableAsync(_share, stop).ConfigureAwait(false)) is { } failure)
			{
				return failure;
			}

			return await WaitAsync(() => surface.IsOpenAsync(ZoomArea.SharePicker, stop), _confirmLimit, stop).ConfigureAwait(false)
				? ActionResult.Accepted(Strings.Status.ChooseShare())
				: await NotDoneAsync(
					ActionResult.Failed(ActionErrorCodes.ProviderRejected, Strings.Errors.PickerNotShown()), stop).ConfigureAwait(false);
		}, cancellationToken);

	public Task<ActionResult> PaletteSwitchAsync(ZoomSwitch control, PaletteSwitch choice, bool? wanted, CancellationToken cancellationToken) =>
		RunAsync(async stop =>
		{
			var snapshot = await watcher.RefreshAsync(stop).ConfigureAwait(false);
			if (NoCall(snapshot) is { } problem)
			{
				return problem;
			}

			var shown = snapshot.Stale ? null : control.Read(snapshot);
			if (shown is not null && shown == wanted)
			{
				return ActionResult.Success(control.StateOf(shown.Value));
			}

			if (shown is null && !choice.LabelsTellState)
			{
				return ActionResult.Failed(ActionErrorCodes.Unavailable, Strings.Errors.StateUnknown());
			}

			return await InPaletteAsync(async () =>
			{
				var surface = watcher.Surface;
				var current = shown
					?? (await surface.ExistsAsync(choice.TurnOff, stop).ConfigureAwait(false) ? true
					: await surface.ExistsAsync(choice.TurnOn, stop).ConfigureAwait(false) ? false
					: null);
				if (current is null)
				{
					return (false, ActionResult.Failed(ActionErrorCodes.Unavailable, Strings.Errors.StateUnknown()));
				}

				var target = wanted ?? !current.Value;
				if (current == target)
				{
					return (false, ActionResult.Success(control.StateOf(target)));
				}

				var pressed = await PressAsync(target ? choice.TurnOn : choice.TurnOff, stop).ConfigureAwait(false);
				if (PressProblem(pressed) is { } failure)
				{
					return (false, failure);
				}

				if (shown is null)
				{
					return (true, ActionResult.Accepted(Strings.Status.Sent(), control.StateOf(target)));
				}

				return (true, await WaitAsync(() => SeesAsync(next => control.Read(next) == target, stop), _confirmLimit, stop).ConfigureAwait(false)
					? ActionResult.Success(control.StateOf(target))
					: ActionResult.Failed(ActionErrorCodes.Timeout, Strings.Errors.NotConfirmed()));
			}, stop).ConfigureAwait(false);
		}, cancellationToken);

	/// <param name="needsCamera">Zoom disables the effects while the camera is off.</param>
	public Task<ActionResult> ReactAsync(ZoomTarget reaction, bool needsCamera, CancellationToken cancellationToken) =>
		RunAsync(async stop =>
		{
			var snapshot = await watcher.RefreshAsync(stop).ConfigureAwait(false);
			if (NoCall(snapshot) is { } problem)
			{
				return problem;
			}

			if (needsCamera && snapshot is { Stale: false, VideoOn: false })
			{
				return ActionResult.Failed(ActionErrorCodes.ProviderRejected, Strings.Errors.CameraNeeded());
			}

			return await InPaletteAsync(async () =>
			{
				var pressed = await PressAsync(reaction, stop).ConfigureAwait(false);
				if (needsCamera && pressed == PressOutcome.Disabled)
				{
					return (false, ActionResult.Failed(ActionErrorCodes.ProviderRejected, Strings.Errors.CameraNeeded()));
				}

				if (PressProblem(pressed) is { } failure)
				{
					return (false, failure);
				}

				// Effects are not shown on the tile, and an earlier reaction still showing proves nothing.
				var confirmed = !needsCamera && snapshot is { Stale: false, ReactionShown: false }
					&& await WaitAsync(() => SeesAsync(next => next.ReactionShown == true, stop), _reactionLimit, stop).ConfigureAwait(false);
				return (true, confirmed ? ActionResult.Success() : ActionResult.Accepted(Strings.Status.Sent()));
			}, stop).ConfigureAwait(false);
		}, cancellationToken);

	/// <summary>Opens the palette if needed and runs the step. Zoom closes the palette after a press.</summary>
	private async Task<ActionResult> InPaletteAsync(Func<Task<(bool Pressed, ActionResult Result)>> step, CancellationToken stop)
	{
		var surface = watcher.Surface;
		if (await surface.IsOpenAsync(ZoomArea.Palette, stop).ConfigureAwait(false))
		{
			return (await step().ConfigureAwait(false)).Result;
		}

		var pressed = false;
		try
		{
			if (PressProblem(await PressMovableAsync(_react, stop).ConfigureAwait(false)) is { } failure)
			{
				return failure;
			}

			if (!await WaitAsync(() => surface.ExistsAsync(_paletteReady, stop), _promptLimit, stop).ConfigureAwait(false))
			{
				return ActionResult.Failed(ActionErrorCodes.Unavailable, Strings.Errors.ButtonNotFound());
			}

			(pressed, var result) = await step().ConfigureAwait(false);
			return result;
		}
		finally
		{
			if (!pressed)
			{
				await CloseAsync(ZoomArea.Palette).ConfigureAwait(false);
			}
		}
	}

	// The emoji keep their accelerators in every language.
	private static readonly ZoomTarget _paletteReady = new(ZoomArea.Palette, LabelMatch.Token, "Alt+Shift+4");

	private async Task<ActionResult?> StopRecordingAsync(CancellationToken stop)
	{
		var surface = watcher.Surface;
		if (await surface.IsOpenAsync(ZoomArea.RecordingMenu, stop).ConfigureAwait(false))
		{
			return await PressStopAsync().ConfigureAwait(false);
		}

		var stopped = false;
		try
		{
			var pressed = await PressAsync(_recordWhileOn, stop).ConfigureAwait(false);
			if (pressed == PressOutcome.NotFound)
			{
				pressed = await PressMoreAsync(_record.MoreEntry, stop).ConfigureAwait(false);
			}

			var failure = PressProblem(pressed) ?? await PressStopAsync().ConfigureAwait(false);
			stopped = failure is null;
			return failure;
		}
		finally
		{
			if (!stopped)
			{
				await CloseAsync(ZoomArea.RecordingMenu).ConfigureAwait(false);
			}
		}

		async Task<ActionResult?> PressStopAsync() =>
			await WaitAsync(() => surface.ExistsAsync(_stopRecording, stop), _promptLimit, stop).ConfigureAwait(false)
				? PressProblem(await PressAsync(_stopRecording, stop).ConfigureAwait(false))
				: ActionResult.Failed(ActionErrorCodes.Unavailable, Strings.Errors.StopRecordingNotOffered());
	}

	private async Task<ActionResult> StopShareAsync(ZoomSwitch control, CancellationToken stop)
	{
		await WaitForGapAsync(stop).ConfigureAwait(false);
		var clicked = await watcher.Surface.ClickStopShareAsync(stop).ConfigureAwait(false);
		_lastPress = time.GetUtcNow();
		if (clicked != StopShareOutcome.Clicked)
		{
			return clicked switch
			{
				StopShareOutcome.UserBusy => ActionResult.Failed(ActionErrorCodes.Unavailable, Strings.Errors.MouseBusy()),
				StopShareOutcome.Covered => ActionResult.Failed(ActionErrorCodes.Unavailable, Strings.Errors.SharingToolbarCovered()),
				StopShareOutcome.InputRefused => ActionResult.Failed(ActionErrorCodes.PermissionDenied, Strings.Errors.ClickRefused()),
				_ => ActionResult.Failed(ActionErrorCodes.Unavailable, Strings.Errors.SharingToolbarHidden()),
			};
		}

		if (await WaitAsync(() => SeesAsync(next => !next.Stale && control.Read(next) == false, stop), _confirmLimit, stop).ConfigureAwait(false))
		{
			return ActionResult.Success(control.OffState);
		}

		// The toolbar is gone, but without the user's own tile Zoom does not confirm the end of the share.
		return control.Read(watcher.Snapshot) is null
			? ActionResult.Accepted(Strings.Status.Sent())
			: ActionResult.Failed(ActionErrorCodes.Timeout, Strings.Errors.NotConfirmed());
	}

	private async Task<PressOutcome> PressMovableAsync(MovableButton button, CancellationToken stop)
	{
		var pressed = await PressAsync(
			new ZoomTarget(ZoomArea.Toolbar, LabelMatch.Token, button.Token), stop).ConfigureAwait(false);
		return pressed == PressOutcome.NotFound ? await PressMoreAsync(button.MoreEntry, stop).ConfigureAwait(false) : pressed;
	}

	/// <summary>Presses an entry under "More". Zoom keeps the entries pressable while the menu is hidden.</summary>
	private async Task<PressOutcome> PressMoreAsync(string entry, CancellationToken stop)
	{
		var surface = watcher.Surface;
		var target = new ZoomTarget(ZoomArea.More, LabelMatch.Prefix, entry);
		var pressed = await PressAsync(target, stop).ConfigureAwait(false);
		if (pressed != PressOutcome.NotFound || await surface.IsOpenAsync(ZoomArea.More, stop).ConfigureAwait(false))
		{
			return pressed;
		}

		// Zoom builds the menu the first time it opens in a meeting.
		pressed = PressOutcome.NotFound;
		try
		{
			var opened = await PressAsync(_more, stop).ConfigureAwait(false);
			if (opened is not (PressOutcome.Pressed or PressOutcome.Uncertain))
			{
				return opened;
			}

			if (await WaitAsync(() => surface.ExistsAsync(target, stop), _promptLimit, stop).ConfigureAwait(false))
			{
				pressed = await PressAsync(target, stop).ConfigureAwait(false);
			}

			return pressed;
		}
		finally
		{
			if (pressed is not (PressOutcome.Pressed or PressOutcome.Uncertain))
			{
				await CloseAsync(ZoomArea.More).ConfigureAwait(false);
			}
		}
	}
}
