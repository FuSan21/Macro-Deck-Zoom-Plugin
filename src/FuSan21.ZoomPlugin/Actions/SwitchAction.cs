using FuSan21.ZoomPlugin.Zoom;
using MacroDeck.Localization;
using MacroDeck.Sdk;
using MacroDeck.Sdk.Actions;

namespace FuSan21.ZoomPlugin.Actions;

/// <summary>An action for a control with two states: toggle it, or set one of the states.</summary>
internal sealed partial class SwitchAction : IActionDefinition, IStateProviderActionDefinition, IIconProviderActionDefinition
{
	private const string ModeParameter = "mode";
	private const string Toggle = "toggle";
	private const string Unavailable = "unavailable";

	private readonly ZoomWatcher _watcher;
	private readonly Func<bool?, CancellationToken, Task<ActionResult>> _run;
	private readonly ZoomSwitch _control;
	private readonly string? _onMode;
	private readonly string _offMode;
	private readonly IReadOnlyList<ActionStateDefinition> _states;

	/// <param name="on">The mode that switches on, or null when only toggling can do that.</param>
	private SwitchAction(ZoomWatcher watcher, ZoomSwitch control, Func<bool?, CancellationToken, Task<ActionResult>> run,
		(string Value, LocalizedText Label)? on, (string Value, LocalizedText Label) off,
		ActionStateDefinition onState, ActionStateDefinition offState)
	{
		(_watcher, _control, _run) = (watcher, control, run);
		(_onMode, _offMode) = (on?.Value, off.Value);
		_states =
		[
			onState,
			offState,
			new ActionStateDefinition(Unavailable, MacroDeckStrings.States.Unavailable())
			{
				DefaultAppearance = new ActionStateAppearance { Label = "", BackgroundColor = "#4a5568", LabelColor = "#cbd5e0" },
			},
		];
		Parameters =
		[
			ActionParameter.Choice(ModeParameter,
			[
				new ActionParameterOption { Value = Toggle, Label = Strings.Actions.Mode.Toggle() },
				.. on is { } mode ? [new ActionParameterOption { Value = mode.Value, Label = mode.Label }] : Array.Empty<ActionParameterOption>(),
				new ActionParameterOption { Value = off.Value, Label = off.Label },
			], label: Strings.Actions.Mode.Label(), defaultValue: Toggle),
		];
	}

	public required string Id { get; init; }

	public required LocalizedText Name { get; init; }

	public required LocalizedText Description { get; init; }

	public IReadOnlyList<ActionParameter> Parameters { get; }

	public ActionRiskCategory RiskCategory { get; init; }

	public MacroDeckPlatform Platforms => MacroDeckPlatform.Windows;

	public TimeSpan StatePollInterval => TimeSpan.FromSeconds(1);

	public TimeSpan IconPollInterval => TimeSpan.FromSeconds(1);

	public Task<ActionStateSnapshot?> GetActionStateAsync(
		IReadOnlyDictionary<string, object?> parameters, CancellationToken cancellationToken) =>
		Task.FromResult<ActionStateSnapshot?>(new ActionStateSnapshot(_states, _control.Read(_watcher.Snapshot) switch
		{
			true => _control.OnState,
			false => _control.OffState,
			null => Unavailable,
		}));

	public Task<ActionIconSnapshot?> GetActionIconAsync(
		IReadOnlyDictionary<string, object?> parameters, CancellationToken cancellationToken) =>
		ActionIcons.For(Id, _watcher.Snapshot);

	public IActionExecutor CreateExecutor() => new Executor(this);

	private static ActionStateDefinition State(string id, LocalizedText label, string color) => new(id, label)
	{
		DefaultAppearance = new ActionStateAppearance { Label = "", BackgroundColor = color, LabelColor = "#ffffff" },
	};

	private sealed class Executor(SwitchAction action) : IActionExecutor
	{
		public Task<ActionResult> ExecuteAsync(ActionExecutionContext context)
		{
			var mode = context.Parameters.GetValueOrDefault(ModeParameter)?.ToString();
			if (string.IsNullOrEmpty(mode) || mode == Toggle)
			{
				return action._run(null, context.CancellationToken);
			}

			return mode == action._onMode || mode == action._offMode
				? action._run(mode == action._onMode, context.CancellationToken)
				: Task.FromResult(ActionResult.Failed(ActionErrorCodes.InvalidParameter, Strings.Errors.InvalidChoice()));
		}
	}
}
