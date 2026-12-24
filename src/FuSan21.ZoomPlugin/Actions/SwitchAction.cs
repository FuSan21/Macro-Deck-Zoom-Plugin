using FuSan21.ZoomPlugin.Zoom;
using MacroDeck.Localization;
using MacroDeck.Sdk;
using MacroDeck.Sdk.Actions;

namespace FuSan21.ZoomPlugin.Actions;

/// <summary>An action for a control with two states: toggle it, or set one of the states.</summary>
internal sealed class SwitchAction : IActionDefinition, IStateProviderActionDefinition
{
	private const string ModeParameter = "mode";
	private const string Toggle = "toggle";
	private const string Unavailable = "unavailable";

	private readonly ZoomWatcher _watcher;
	private readonly ZoomController _controller;
	private readonly ZoomSwitch _control;
	private readonly string _onMode;
	private readonly string _offMode;
	private readonly IReadOnlyList<ActionStateDefinition> _states;

	private SwitchAction(ZoomWatcher watcher, ZoomController controller, ZoomSwitch control,
		(string Value, LocalizedText Label) on, (string Value, LocalizedText Label) off,
		ActionStateDefinition onState, ActionStateDefinition offState)
	{
		(_watcher, _controller, _control) = (watcher, controller, control);
		(_onMode, _offMode) = (on.Value, off.Value);
		_states =
		[
			onState,
			offState,
			new ActionStateDefinition(Unavailable, MacroDeckStrings.States.Unavailable())
			{
				DefaultAppearance = new ActionStateAppearance { BackgroundColor = "#4a5568", LabelColor = "#cbd5e0" },
			},
		];
		Parameters =
		[
			ActionParameter.Choice(ModeParameter,
			[
				new ActionParameterOption { Value = Toggle, Label = Strings.Actions.Mode.Toggle() },
				new ActionParameterOption { Value = on.Value, Label = on.Label },
				new ActionParameterOption { Value = off.Value, Label = off.Label },
			], label: Strings.Actions.Mode.Label(), defaultValue: Toggle),
		];
	}

	public required string Id { get; init; }

	public required LocalizedText Name { get; init; }

	public required LocalizedText Description { get; init; }

	public IReadOnlyList<ActionParameter> Parameters { get; }

	public MacroDeckPlatform Platforms => MacroDeckPlatform.Windows;

	public TimeSpan StatePollInterval => TimeSpan.FromSeconds(1);

	public static SwitchAction Microphone(ZoomWatcher watcher, ZoomController controller) => new(watcher, controller,
		new ZoomSwitch(new ZoomTarget(ZoomArea.Toolbar, LabelMatch.Token, ZoomTokens.Microphone),
			snapshot => snapshot.Muted, "muted", "unmuted"),
		("mute", Strings.Actions.Microphone.Mute()),
		("unmute", Strings.Actions.Microphone.Unmute()),
		State("muted", MacroDeckStrings.States.Muted(), "#c53030"),
		State("unmuted", MacroDeckStrings.States.Unmuted(), "#2f855a"))
	{
		Id = "microphone",
		Name = Strings.Actions.Microphone.Name(),
		Description = Strings.Actions.Microphone.Description(),
	};

	public static SwitchAction Camera(ZoomWatcher watcher, ZoomController controller) => new(watcher, controller,
		new ZoomSwitch(new ZoomTarget(ZoomArea.Toolbar, LabelMatch.Token, ZoomTokens.Camera),
			snapshot => snapshot.VideoOn, "on", "off"),
		("on", Strings.Actions.Camera.On()),
		("off", Strings.Actions.Camera.Off()),
		State("on", MacroDeckStrings.States.On(), "#2f855a"),
		State("off", MacroDeckStrings.States.Off(), "#c53030"))
	{
		Id = "camera",
		Name = Strings.Actions.Camera.Name(),
		Description = Strings.Actions.Camera.Description(),
	};

	public Task<ActionStateSnapshot?> GetActionStateAsync(
		IReadOnlyDictionary<string, object?> parameters, CancellationToken cancellationToken) =>
		Task.FromResult<ActionStateSnapshot?>(new ActionStateSnapshot(_states, _control.Read(_watcher.Snapshot) switch
		{
			true => _control.OnState,
			false => _control.OffState,
			null => Unavailable,
		}));

	public IActionExecutor CreateExecutor() => new Executor(this);

	private static ActionStateDefinition State(string id, LocalizedText label, string color) => new(id, label)
	{
		DefaultAppearance = new ActionStateAppearance { BackgroundColor = color, LabelColor = "#ffffff" },
	};

	private sealed class Executor(SwitchAction action) : IActionExecutor
	{
		public Task<ActionResult> ExecuteAsync(ActionExecutionContext context)
		{
			var mode = context.Parameters.GetValueOrDefault(ModeParameter)?.ToString();
			bool? wanted = mode == action._onMode ? true : mode == action._offMode ? false : null;
			return wanted is null && !string.IsNullOrEmpty(mode) && mode != Toggle
				? Task.FromResult(ActionResult.Failed(ActionErrorCodes.InvalidParameter, Strings.Errors.InvalidChoice()))
				: action._controller.SwitchAsync(action._control, wanted, context.CancellationToken);
		}
	}
}
