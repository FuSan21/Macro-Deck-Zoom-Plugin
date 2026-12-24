using FuSan21.ZoomPlugin.Zoom;
using MacroDeck.Sdk.Actions;

namespace FuSan21.ZoomPlugin.Actions;

/// <summary>The bundled icon each action shows for the current state.</summary>
internal static class ActionIcons
{
	public const string Pack = "call";

	private static readonly Dictionary<string, Func<ZoomSnapshot, string>> _names = new()
	{
		["microphone"] = snapshot => snapshot.Muted == true ? "mic-off" : "mic",
		["camera"] = snapshot => snapshot.VideoOn == false ? "video-off" : "video",
		["raise-hand"] = _ => "hand",
		["screen-share"] = snapshot => snapshot.Sharing == true ? "monitor-x" : "monitor-up",
		["recording"] = snapshot => snapshot.Recording == true ? "circle-stop" : "circle-dot",
		["chat-panel"] = _ => "message-square",
		["people-panel"] = _ => "users",
		["reaction"] = _ => "smile",
		["reaction-effect"] = _ => "sparkles",
		["feedback"] = _ => "smile",
		["leave-call"] = _ => "phone-off",
	};

	public static Task<ActionIconSnapshot?> For(string actionId, ZoomSnapshot snapshot)
	{
		var name = _names[actionId](snapshot);
		return Task.FromResult<ActionIconSnapshot?>(new ActionIconSnapshot
		{
			Version = name,
			Reference = ActionIconReference.PluginIcon(Pack, name),
		});
	}

	/// <summary>The actions whose icon differs between two snapshots.</summary>
	public static IEnumerable<string> Changed(ZoomSnapshot before, ZoomSnapshot after) =>
		_names.Where(icon => icon.Value(before) != icon.Value(after)).Select(icon => icon.Key);
}
