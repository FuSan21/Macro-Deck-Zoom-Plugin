using FuSan21.ZoomPlugin.Zoom;
using MacroDeck.Localization;
using MacroDeck.Sdk;
using MacroDeck.Sdk.Actions;

namespace FuSan21.ZoomPlugin.Actions;

/// <summary>Sends a one-time reaction from Zoom's reactions palette.</summary>
internal sealed class PaletteAction : IActionDefinition, IStateProviderActionDefinition, IIconProviderActionDefinition
{
	private readonly record struct Choice(string Value, LocalizedText Label, LabelMatch Match, string ZoomLabel);

	private readonly ZoomWatcher _watcher;
	private readonly ZoomController _controller;
	private readonly IReadOnlyList<Choice> _choices;
	private readonly string _parameter;
	private readonly bool _needsCamera;

	private PaletteAction(ZoomWatcher watcher, ZoomController controller, string parameter, LocalizedText label,
		bool needsCamera, IReadOnlyList<Choice> choices)
	{
		(_watcher, _controller, _parameter, _needsCamera, _choices) = (watcher, controller, parameter, needsCamera, choices);
		Parameters =
		[
			ActionParameter.Choice(parameter,
				[.. choices.Select(choice => new ActionParameterOption { Value = choice.Value, Label = choice.Label })],
				label: label, defaultValue: choices[0].Value),
		];
	}

	public required string Id { get; init; }

	public required LocalizedText Name { get; init; }

	public required LocalizedText Description { get; init; }

	public IReadOnlyList<ActionParameter> Parameters { get; }

	public MacroDeckPlatform Platforms => MacroDeckPlatform.Windows;

	public TimeSpan StatePollInterval => TimeSpan.FromSeconds(1);

	public TimeSpan IconPollInterval => TimeSpan.FromSeconds(1);

	/// <summary>Matched by accelerator, because the effects repeat some of the names.</summary>
	public static PaletteAction Reaction(ZoomWatcher watcher, ZoomController controller) => new(
		watcher, controller, "reaction", Strings.Actions.Reaction.Label(), needsCamera: false,
		[
			new("clap", Strings.Choices.Clap(), LabelMatch.Token, "Alt+Shift+4"),
			new("thumbs-up", Strings.Choices.ThumbsUp(), LabelMatch.Token, "Alt+Shift+5"),
			new("heart", Strings.Choices.Heart(), LabelMatch.Token, "Alt+Shift+6"),
			new("joy", Strings.Choices.Joy(), LabelMatch.Token, "Alt+Shift+7"),
			new("open-mouth", Strings.Choices.OpenMouth(), LabelMatch.Token, "Alt+Shift+8"),
			new("tada", Strings.Choices.Tada(), LabelMatch.Token, "Alt+Shift+9"),
		])
	{
		Id = "reaction",
		Name = Strings.Actions.Reaction.Name(),
		Description = Strings.Actions.Reaction.Description(),
	};

	/// <summary>Zoom adds the row's heading to the first effect, so that one is matched by its start.</summary>
	public static PaletteAction Effect(ZoomWatcher watcher, ZoomController controller) => new(
		watcher, controller, "effect", Strings.Actions.ReactionEffect.Label(), needsCamera: true,
		[
			new("balloon", Strings.Choices.Balloon(), LabelMatch.Prefix, "Balloon"),
			new("rocket", Strings.Choices.Rocket(), LabelMatch.Exact, "Rocket"),
			new("thumbs-up", Strings.Choices.ThumbsUp(), LabelMatch.Exact, "Thumbs up"),
			new("joy", Strings.Choices.Joy(), LabelMatch.Exact, "Joy"),
			new("tada", Strings.Choices.Tada(), LabelMatch.Exact, "Tada"),
			new("heart", Strings.Choices.Heart(), LabelMatch.Exact, "Heart"),
		])
	{
		Id = "reaction-effect",
		Name = Strings.Actions.ReactionEffect.Name(),
		Description = Strings.Actions.ReactionEffect.Description(),
	};

	public Task<ActionStateSnapshot?> GetActionStateAsync(
		IReadOnlyDictionary<string, object?> parameters, CancellationToken cancellationToken) =>
		Task.FromResult<ActionStateSnapshot?>(CallStates.Snapshot(_watcher.Snapshot));

	public Task<ActionIconSnapshot?> GetActionIconAsync(
		IReadOnlyDictionary<string, object?> parameters, CancellationToken cancellationToken) =>
		ActionIcons.For(Id, _watcher.Snapshot);

	public IActionExecutor CreateExecutor() => new Executor(this);

	private sealed class Executor(PaletteAction action) : IActionExecutor
	{
		public Task<ActionResult> ExecuteAsync(ActionExecutionContext context)
		{
			var value = context.Parameters.GetValueOrDefault(action._parameter)?.ToString();
			foreach (var choice in action._choices)
			{
				if (choice.Value == value)
				{
					return action._controller.ReactAsync(
						new ZoomTarget(ZoomArea.Palette, choice.Match, choice.ZoomLabel), action._needsCamera, context.CancellationToken);
				}
			}

			return Task.FromResult(ActionResult.Failed(ActionErrorCodes.InvalidParameter, Strings.Errors.InvalidChoice()));
		}
	}
}
