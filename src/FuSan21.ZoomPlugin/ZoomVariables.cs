using FuSan21.ZoomPlugin.Zoom;
using MacroDeck.Sdk.Variables;

namespace FuSan21.ZoomPlugin;

/// <summary>The zoom_* variables. Ids are saved in user profiles and must not change.</summary>
internal static class ZoomVariables
{
	public static IReadOnlyList<VariableDefinition> Definitions { get; } =
	[
		VariableDefinition.Eager("zoom_status", VariableType.Text) with
			{ Id = "status", DisplayName = Strings.Variables.Status() },
		VariableDefinition.Eager("zoom_in_meeting", VariableType.Boolean) with
			{ Id = "in-meeting", DisplayName = Strings.Variables.InMeeting() },
		VariableDefinition.Eager("zoom_is_muted", VariableType.Boolean) with
			{ Id = "is-muted", DisplayName = Strings.Variables.IsMuted() },
		VariableDefinition.Eager("zoom_is_video_on", VariableType.Boolean) with
			{ Id = "is-video-on", DisplayName = Strings.Variables.IsVideoOn() },
		VariableDefinition.Eager("zoom_is_hand_raised", VariableType.Boolean) with
			{ Id = "is-hand-raised", DisplayName = Strings.Variables.IsHandRaised() },
		VariableDefinition.Eager("zoom_is_sharing", VariableType.Boolean) with
			{ Id = "is-sharing", DisplayName = Strings.Variables.IsSharing() },
		VariableDefinition.Eager("zoom_is_recording_on", VariableType.Boolean) with
			{ Id = "is-recording-on", DisplayName = Strings.Variables.IsRecordingOn() },
		VariableDefinition.Eager("zoom_call_duration", VariableType.Numeric, refreshInterval: TimeSpan.FromSeconds(1)) with
			{ Id = "call-duration", DisplayName = Strings.Variables.CallDuration(), Unit = "s", SemanticKind = VariableSemanticKinds.Duration },
	];

	public static IReadOnlyCollection<string> Ids { get; } = [.. Definitions.Select(definition => definition.Id!)];

	public static VariableReading Read(string id, ZoomSnapshot snapshot, TimeSpan? duration) =>
		!snapshot.Observed
			? VariableReading.Unavailable
			: id switch
			{
				"status" => VariableReading.Of(snapshot.Status switch
				{
					ZoomStatus.InCall => "in_call",
					ZoomStatus.ControlsHidden => "controls_hidden",
					ZoomStatus.Idle => "idle",
					_ => "not_running",
				}),
				// Hidden controls without a known call can be a meeting or its waiting room.
				"in-meeting" => Of(snapshot.Call is not null ? true : snapshot.Status == ZoomStatus.ControlsHidden ? null : false),
				"is-muted" => Of(snapshot.Muted),
				"is-video-on" => Of(snapshot.VideoOn),
				"is-hand-raised" => Of(snapshot.HandRaised),
				"is-sharing" => Of(snapshot.Sharing),
				"is-recording-on" => Of(snapshot.Recording),
				"call-duration" when duration is { } known => VariableReading.Of(Math.Floor(known.TotalSeconds)),
				_ => VariableReading.Unavailable,
			};

	private static VariableReading Of(bool? value) => value is { } known ? VariableReading.Of(known) : VariableReading.Unavailable;
}
