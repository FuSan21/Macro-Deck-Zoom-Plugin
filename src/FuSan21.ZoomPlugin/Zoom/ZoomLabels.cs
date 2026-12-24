using System.Text.RegularExpressions;

namespace FuSan21.ZoomPlugin.Zoom;

/// <summary>Zoom's own keyboard accelerators, which are part of the button labels in every language.</summary>
public static class ZoomTokens
{
	public const string Microphone = "Alt+A";
	public const string Camera = "Alt+V";
	public const string Leave = "Alt+Q";
	public const string Share = "Alt+S";
	public const string Record = "Alt+R";
	public const string Chat = "Alt+H";
	public const string People = "Alt+U";
	public const string React = "Ctrl+Shift+Y";
}

/// <summary>Turns Zoom's accessibility labels into facts. A null result means "not recognised".</summary>
public static partial class ZoomLabels
{
	/// <summary>Matches a whole accelerator, so "Alt+S" is not found inside "Alt+Shift+S" or "Alt+S1".</summary>
	public static bool HasToken(string? label, string token)
	{
		if (string.IsNullOrEmpty(label))
		{
			return false;
		}

		for (var at = label.IndexOf(token, StringComparison.OrdinalIgnoreCase); at >= 0;
			at = label.IndexOf(token, at + 1, StringComparison.OrdinalIgnoreCase))
		{
			var end = at + token.Length;
			if ((at == 0 || !IsTokenCharacter(label[at - 1])) && (end == label.Length || !IsTokenCharacter(label[end])))
			{
				return true;
			}
		}

		return false;
	}

	public static bool? ParseMuted(string? label)
	{
		if (string.IsNullOrEmpty(label))
		{
			return null;
		}

		if (CurrentlyMuted().Match(label) is { Success: true } current)
		{
			return !current.Groups["un"].Success;
		}

		// The verb is the offered action, so it is the opposite of the state.
		return UnmuteVerb().IsMatch(label) ? true : MuteVerb().IsMatch(label) ? false : null;
	}

	public static bool? ParseVideoOn(string? label) =>
		string.IsNullOrEmpty(label) ? null
		: StopVideo().IsMatch(label) ? true
		: StartVideo().IsMatch(label) ? false
		: null;

	/// <summary>The button names the action it offers: "close panel" means the panel is open.</summary>
	public static bool? ParsePanelOpen(string? label) =>
		string.IsNullOrEmpty(label) ? null
		: label.Contains("close panel", StringComparison.OrdinalIgnoreCase) ? true
		: label.Contains("open panel", StringComparison.OrdinalIgnoreCase) ? false
		: null;

	/// <summary>Reads the recording state from the toolbar, where the button loses its accelerator while recording.</summary>
	public static bool? ParseRecording(IEnumerable<string> toolbarLabels)
	{
		var labels = toolbarLabels as IReadOnlyCollection<string> ?? [.. toolbarLabels];
		if (labels.Any(label => HasToken(label, ZoomTokens.Record)))
		{
			return false;
		}

		return labels.Contains("Record", StringComparer.OrdinalIgnoreCase)
			&& labels.Contains("Record options", StringComparer.OrdinalIgnoreCase)
				? true
				: null;
	}

	/// <summary>
	/// Reduces the video tile labels to flags about the local user. The labels name people, so callers must
	/// drop them right after this call. Returns null unless exactly one tile is the user's own.
	/// </summary>
	public static OwnTile? ParseOwnTile(IEnumerable<string> tileLabels)
	{
		OwnTile? own = null;
		foreach (var label in tileLabels)
		{
			var marker = OwnTileMarker().Match(label);
			if (!marker.Success)
			{
				continue;
			}

			if (own is not null)
			{
				return null;
			}

			// Only the text after the marker is Zoom's; everything before it is a display name.
			own = ParseTileFlags(label[(marker.Index + marker.Length)..]);
		}

		return own;
	}

	/// <summary>Reads the floating marker, whose button names the state or the press that ends it.</summary>
	public static OwnMarker ParseOwnMarker(IEnumerable<string> labels)
	{
		foreach (var label in labels)
		{
			if (Starts("Lower hand"))
			{
				return new OwnMarker(true, ZoomFeedback.None);
			}

			if (Starts("I'm back"))
			{
				// The same words end "away" and "be right back".
				return new OwnMarker(false, null);
			}

			ZoomFeedback? feedback = Starts("yes") ? ZoomFeedback.Yes
				: Starts("no ") ? ZoomFeedback.No
				: Starts("slow down") ? ZoomFeedback.SlowDown
				: Starts("speed up") ? ZoomFeedback.SpeedUp
				: null;
			if (feedback is not null)
			{
				return new OwnMarker(false, feedback);
			}

			bool Starts(string text) => label.StartsWith(text, StringComparison.OrdinalIgnoreCase);
		}

		return OwnMarker.Nothing;
	}

	private static OwnTile ParseTileFlags(string text)
	{
		var parts = text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		var feedback = ZoomFeedback.None;
		foreach (var part in parts)
		{
			var value = part.StartsWith("Feedback:", StringComparison.OrdinalIgnoreCase) ? part["Feedback:".Length..].Trim() : part;
			feedback = value.ToUpperInvariant() switch
			{
				"YES" => ZoomFeedback.Yes,
				"NO" => ZoomFeedback.No,
				"SLOW DOWN" => ZoomFeedback.SlowDown,
				"SPEED UP" => ZoomFeedback.SpeedUp,
				"I'M AWAY" => ZoomFeedback.Away,
				"BE RIGHT BACK" => ZoomFeedback.BeRightBack,
				_ => feedback,
			};
		}

		return new OwnTile(
			Has("Hand raised"),
			Has("Screen sharing"),
			parts.Any(part => part.StartsWith("Recording", StringComparison.OrdinalIgnoreCase)),
			parts.Any(part => part.StartsWith("Reaction:", StringComparison.OrdinalIgnoreCase)),
			feedback);

		bool Has(string flag) => parts.Contains(flag, StringComparer.OrdinalIgnoreCase);
	}

	private static bool IsTokenCharacter(char value) => value == '+' || char.IsLetterOrDigit(value);

	[GeneratedRegex(@"\bcurrently\s+(?<un>un)?muted\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
	private static partial Regex CurrentlyMuted();

	[GeneratedRegex(@"\bunmute\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
	private static partial Regex UnmuteVerb();

	[GeneratedRegex(@"\bmute\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
	private static partial Regex MuteVerb();

	[GeneratedRegex(@"\bstop\b[^,.]*\bvideo\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
	private static partial Regex StopVideo();

	[GeneratedRegex(@"\bstart\b[^,.]*\bvideo\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
	private static partial Regex StartVideo();

	// "(Host, me)" alone, "(Me)" once others are present, "(Host, me, Participant ID: 1)" without audio.
	// The comma after it separates it from a display name.
	[GeneratedRegex(@"\((?:[^()]*,\s*)?me(?:,[^()]*)?\)(?=\s*,)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
	private static partial Regex OwnTileMarker();
}
