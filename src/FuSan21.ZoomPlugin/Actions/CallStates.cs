using FuSan21.ZoomPlugin.Zoom;
using MacroDeck.Localization;
using MacroDeck.Sdk.Actions;

namespace FuSan21.ZoomPlugin.Actions;

/// <summary>The states of actions that are simply possible in a call and impossible outside one.</summary>
internal static class CallStates
{
	private static readonly IReadOnlyList<ActionStateDefinition> _states =
	[
		new("available", Strings.States.Available())
		{
			// Buttons start with the icon only. Otherwise Macro Deck writes the state across it.
			DefaultAppearance = new ActionStateAppearance { Label = "" },
		},
		Unavailable,
	];

	public static ActionStateDefinition Unavailable => new("unavailable", MacroDeckStrings.States.Unavailable())
	{
		DefaultAppearance = new ActionStateAppearance { Label = "", BackgroundColor = "#4a5568", LabelColor = "#cbd5e0" },
	};

	public static ActionStateSnapshot Snapshot(ZoomSnapshot snapshot) =>
		new(_states, snapshot.Status == ZoomStatus.InCall ? "available" : "unavailable");
}
