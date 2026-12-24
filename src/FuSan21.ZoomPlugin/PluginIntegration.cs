using FuSan21.ZoomPlugin.Actions;
using FuSan21.ZoomPlugin.Zoom;
using MacroDeck.Sdk;
using MacroDeck.Sdk.Actions;
using MacroDeck.Sdk.Events;
using MacroDeck.Sdk.Variables;

namespace FuSan21.ZoomPlugin;

/// <summary>Connects the Zoom watcher to Macro Deck.</summary>
public sealed class PluginIntegration : IPluginIntegration, IVariableProvider, IEventProvider
{
	private readonly ZoomWatcher _watcher;

	public PluginIntegration(ZoomWatcher watcher, ZoomController controller)
	{
		_watcher = watcher;
		Actions =
		[
			SwitchAction.Microphone(watcher, controller),
			SwitchAction.Camera(watcher, controller),
			new LeaveCallAction(watcher, controller),
		];
	}

	public IReadOnlyList<IActionDefinition> Actions { get; }

	public IReadOnlyList<VariableDefinition> Variables => ZoomVariables.Definitions;

	public IReadOnlyList<EventDefinition> EventDefinitions => ZoomEvents.Definitions;

	/// <summary>Can run again in the same process after a reconnect; the watcher replaces its session.</summary>
	public Task InitializeAsync(IIntegrationContext context) => _watcher.StartAsync(context);

	public Task ShutdownAsync() => _watcher.StopAsync();

	public ValueTask<VariableReading> ReadAsync(string localId, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(ZoomVariables.Read(localId, _watcher.Snapshot, _watcher.CallDuration));
}
