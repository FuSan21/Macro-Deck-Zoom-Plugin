using FuSan21.ZoomPlugin.Zoom;
using MacroDeck.Sdk.Actions;
using MacroDeck.Sdk.Events;

namespace FuSan21.ZoomPlugin;

/// <summary>The call events. Ids and payload names are saved in the user's triggers and must not change.</summary>
internal static class ZoomEvents
{
	private const string CallStarted = "call-started";
	private const string CallEnded = "call-ended";
	private const string Duration = "duration";

	public static IReadOnlyList<EventDefinition> Definitions { get; } =
	[
		new()
		{
			Id = CallStarted,
			Name = Strings.Events.CallStarted.Name(),
			Description = Strings.Events.CallStarted.Description(),
		},
		new()
		{
			Id = CallEnded,
			Name = Strings.Events.CallEnded.Name(),
			Description = Strings.Events.CallEnded.Description(),
			PayloadParameters = [ActionParameter.Number(Duration, label: Strings.Events.CallEnded.Duration())],
		},
	];

	public static void Publish(IEventPublisher events, CallTransition transition)
	{
		if (transition is CallTransition.Ended ended)
		{
			events.Publish(CallEnded, ended.Duration is { } duration
				? new Dictionary<string, object?> { [Duration] = Math.Floor(duration.TotalSeconds) }
				: []);
		}
		else
		{
			events.Publish(CallStarted, new Dictionary<string, object?>());
		}
	}
}
