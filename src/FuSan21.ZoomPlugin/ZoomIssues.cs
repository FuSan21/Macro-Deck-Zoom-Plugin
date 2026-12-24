using FuSan21.ZoomPlugin.Zoom;
using MacroDeck.Sdk.Issues;

namespace FuSan21.ZoomPlugin;

/// <summary>Problems the user can fix in Zoom. Zoom not running is a state, not an issue.</summary>
internal static class ZoomIssues
{
	private static readonly TimeSpan _languageDelay = TimeSpan.FromSeconds(10);

	private static readonly IntegrationIssue _controlsHidden = new()
	{
		Id = "controls-hidden",
		Title = Strings.Issues.ControlsHidden.Title(),
		Description = Strings.Issues.ControlsHidden.Description(),
		Severity = IntegrationIssueSeverity.Warning,
	};

	private static readonly IntegrationIssue _language = new()
	{
		Id = "language-not-supported",
		Title = Strings.Issues.Language.Title(),
		Description = Strings.Issues.Language.Description(),
		Severity = IntegrationIssueSeverity.Info,
	};

	public static IReadOnlyList<IntegrationIssue> For(ZoomSnapshot snapshot, DateTimeOffset now) =>
		snapshot.Status == ZoomStatus.ControlsHidden ? [_controlsHidden]
		: snapshot.UnrecognisedSince is { } since && now - since >= _languageDelay ? [_language]
		: [];
}
