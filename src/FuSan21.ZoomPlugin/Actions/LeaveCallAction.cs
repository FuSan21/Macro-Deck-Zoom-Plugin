using FuSan21.ZoomPlugin.Zoom;
using MacroDeck.Localization;
using MacroDeck.Sdk;
using MacroDeck.Sdk.Actions;

namespace FuSan21.ZoomPlugin.Actions;

internal sealed class LeaveCallAction(ZoomWatcher watcher, ZoomController controller) : IActionDefinition, IStateProviderActionDefinition, IIconProviderActionDefinition
{
	private const string HowParameter = "how";
	private const string Leave = "leave";
	private const string LeaveAndAssignHost = "leave-and-assign-host";
	private const string EndForAll = "end-for-all";

	private static readonly IReadOnlyList<ActionStateDefinition> _states =
	[
		new("available", Strings.States.Available())
		{
			DefaultAppearance = new ActionStateAppearance { Label = "", BackgroundColor = "#c53030", LabelColor = "#ffffff" },
		},
		new("unavailable", MacroDeckStrings.States.Unavailable())
		{
			DefaultAppearance = new ActionStateAppearance { Label = "", BackgroundColor = "#4a5568", LabelColor = "#cbd5e0" },
		},
	];

	public string Id => "leave-call";

	public LocalizedText Name => Strings.Actions.LeaveCall.Name();

	public LocalizedText Description => Strings.Actions.LeaveCall.Description();

	public IReadOnlyList<ActionParameter> Parameters { get; } =
	[
		ActionParameter.Choice(HowParameter,
		[
			new ActionParameterOption { Value = Leave, Label = Strings.Actions.LeaveCall.Leave() },
			new ActionParameterOption { Value = LeaveAndAssignHost, Label = Strings.Actions.LeaveCall.LeaveAndAssignHost() },
			new ActionParameterOption { Value = EndForAll, Label = Strings.Actions.LeaveCall.EndForAll() },
		], label: Strings.Actions.LeaveCall.How(), defaultValue: Leave),
	];

	public MacroDeckPlatform Platforms => MacroDeckPlatform.Windows;

	public TimeSpan StatePollInterval => TimeSpan.FromSeconds(1);

	public TimeSpan IconPollInterval => TimeSpan.FromSeconds(1);

	public Task<ActionStateSnapshot?> GetActionStateAsync(
		IReadOnlyDictionary<string, object?> parameters, CancellationToken cancellationToken) =>
		Task.FromResult<ActionStateSnapshot?>(new ActionStateSnapshot(
			_states, watcher.Snapshot.Status == ZoomStatus.InCall ? "available" : "unavailable"));

	public Task<ActionIconSnapshot?> GetActionIconAsync(
		IReadOnlyDictionary<string, object?> parameters, CancellationToken cancellationToken) =>
		ActionIcons.For(Id, watcher.Snapshot);

	public IActionExecutor CreateExecutor() => new Executor(controller);

	private sealed class Executor(ZoomController controller) : IActionExecutor
	{
		public Task<ActionResult> ExecuteAsync(ActionExecutionContext context) =>
			context.Parameters.GetValueOrDefault(HowParameter)?.ToString() switch
			{
				null or "" or Leave => controller.LeaveAsync(LeaveChoice.Leave, context.CancellationToken),
				LeaveAndAssignHost => controller.LeaveAsync(LeaveChoice.LeaveAndAssignHost, context.CancellationToken),
				EndForAll => controller.LeaveAsync(LeaveChoice.EndForAll, context.CancellationToken),
				_ => Task.FromResult(ActionResult.Failed(ActionErrorCodes.InvalidParameter, Strings.Errors.InvalidChoice())),
			};
	}
}
