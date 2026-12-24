using FuSan21.ZoomPlugin.Zoom;
using MacroDeck.Localization;
using MacroDeck.Sdk;
using MacroDeck.Sdk.Actions;

namespace FuSan21.ZoomPlugin.Actions;

/// <summary>Turns one of Zoom's lasting feedback marks on or off.</summary>
internal sealed class FeedbackAction(ZoomWatcher watcher, ZoomController controller) : IActionDefinition, IStateProviderActionDefinition, IIconProviderActionDefinition
{
	private const string FeedbackParameter = "feedback";
	private const string ModeParameter = "mode";

	private static readonly ZoomTarget _back = new(ZoomArea.Palette, LabelMatch.Exact, "I'm back Selected", "I'm back");

	private static readonly Dictionary<string, (ZoomFeedback Feedback, PaletteSwitch Choice)> _choices = new()
	{
		["yes"] = (ZoomFeedback.Yes, Marked("Yes")),
		["no"] = (ZoomFeedback.No, Marked("No")),
		["slow-down"] = (ZoomFeedback.SlowDown, Marked("Slow down")),
		["speed-up"] = (ZoomFeedback.SpeedUp, Marked("Speed up")),
		["away"] = (ZoomFeedback.Away,
			new PaletteSwitch(new ZoomTarget(ZoomArea.Palette, LabelMatch.Exact, "I'm away"), _back, LabelsTellState: false)),
		["be-right-back"] = (ZoomFeedback.BeRightBack,
			new PaletteSwitch(new ZoomTarget(ZoomArea.Palette, LabelMatch.Prefix, "Be right back"), _back, LabelsTellState: false)),
	};

	private static readonly IReadOnlyList<ActionStateDefinition> _states =
	[
		new("active", MacroDeckStrings.States.Active())
		{
			DefaultAppearance = new ActionStateAppearance { Label = "", BackgroundColor = "#2b6cb0", LabelColor = "#ffffff" },
		},
		new("inactive", MacroDeckStrings.States.Inactive())
		{
			DefaultAppearance = new ActionStateAppearance { Label = "", BackgroundColor = "#4a5568", LabelColor = "#ffffff" },
		},
		CallStates.Unavailable,
	];

	public string Id => "feedback";

	public LocalizedText Name => Strings.Actions.Feedback.Name();

	public LocalizedText Description => Strings.Actions.Feedback.Description();

	public IReadOnlyList<ActionParameter> Parameters { get; } =
	[
		ActionParameter.Choice(FeedbackParameter,
		[
			new ActionParameterOption { Value = "yes", Label = Strings.Choices.Yes() },
			new ActionParameterOption { Value = "no", Label = Strings.Choices.No() },
			new ActionParameterOption { Value = "slow-down", Label = Strings.Choices.SlowDown() },
			new ActionParameterOption { Value = "speed-up", Label = Strings.Choices.SpeedUp() },
			new ActionParameterOption { Value = "away", Label = Strings.Choices.Away() },
			new ActionParameterOption { Value = "be-right-back", Label = Strings.Choices.BeRightBack() },
		], label: Strings.Actions.Feedback.Label(), defaultValue: "yes"),
		ActionParameter.Choice(ModeParameter,
		[
			new ActionParameterOption { Value = "toggle", Label = Strings.Actions.Mode.Toggle() },
			new ActionParameterOption { Value = "on", Label = Strings.Actions.Feedback.On() },
			new ActionParameterOption { Value = "off", Label = Strings.Actions.Feedback.Off() },
		], label: Strings.Actions.Mode.Label(), defaultValue: "toggle"),
	];

	public MacroDeckPlatform Platforms => MacroDeckPlatform.Windows;

	public TimeSpan StatePollInterval => TimeSpan.FromSeconds(1);

	public TimeSpan IconPollInterval => TimeSpan.FromSeconds(1);

	public Task<ActionStateSnapshot?> GetActionStateAsync(
		IReadOnlyDictionary<string, object?> parameters, CancellationToken cancellationToken) =>
		Task.FromResult(Find(parameters) is { } choice
			? new ActionStateSnapshot(_states, watcher.Snapshot.Feedback is not { } shown ? "unavailable"
				: shown == choice.Feedback ? "active" : "inactive")
			: null);

	public Task<ActionIconSnapshot?> GetActionIconAsync(
		IReadOnlyDictionary<string, object?> parameters, CancellationToken cancellationToken) =>
		ActionIcons.For(Id, watcher.Snapshot);

	public IActionExecutor CreateExecutor() => new Executor(controller);

	private static PaletteSwitch Marked(string label) => new(
		new ZoomTarget(ZoomArea.Palette, LabelMatch.Exact, label),
		new ZoomTarget(ZoomArea.Palette, LabelMatch.Exact, $"{label} Selected"));

	private static (ZoomFeedback Feedback, PaletteSwitch Choice)? Find(IReadOnlyDictionary<string, object?> parameters) =>
		parameters.GetValueOrDefault(FeedbackParameter)?.ToString() is { } value && _choices.TryGetValue(value, out var choice)
			? choice
			: null;

	private sealed class Executor(ZoomController controller) : IActionExecutor
	{
		public Task<ActionResult> ExecuteAsync(ActionExecutionContext context)
		{
			var mode = context.Parameters.GetValueOrDefault(ModeParameter)?.ToString();
			if (Find(context.Parameters!) is not { } choice || mode is not (null or "" or "toggle" or "on" or "off"))
			{
				return Task.FromResult(ActionResult.Failed(ActionErrorCodes.InvalidParameter, Strings.Errors.InvalidChoice()));
			}

			var control = new ZoomSwitch(snapshot => snapshot.Feedback is { } shown ? shown == choice.Feedback : null, "active", "inactive");
			return controller.PaletteSwitchAsync(
				control, choice.Choice, mode switch { "on" => true, "off" => false, _ => null }, context.CancellationToken);
		}
	}
}
