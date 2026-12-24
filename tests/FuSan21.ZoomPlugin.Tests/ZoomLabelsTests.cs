using FuSan21.ZoomPlugin.Zoom;
using NUnit.Framework;

namespace FuSan21.ZoomPlugin.Tests;

/// <summary>Labels as Zoom 7.2.5 exposes them, with invented names.</summary>
[TestFixture]
public sealed class ZoomLabelsTests
{
	[TestCase("Stop share (Alt+S)", "Alt+S", true)]
	[TestCase("Share, Alt+S", "Alt+S", true)]
	[TestCase("New share (Alt+Shift+S)", "Alt+S", false)]
	[TestCase("React, Open reactions panel (Ctrl+Shift+Y)", "Ctrl+Shift+Y", true)]
	[TestCase("Ctrl+Alt+S", "Alt+S", false)]
	[TestCase("Alt+S1 then Alt+S", "Alt+S", true)]
	[TestCase(null, "Alt+S", false)]
	public void An_accelerator_only_matches_as_a_whole(string? label, string token, bool expected) =>
		Assert.That(ZoomLabels.HasToken(label, token), Is.EqualTo(expected));

	[TestCase("Mute, currently unmuted, Alt+A, Your microphone is on. Mute my audio (Alt+A)", false)]
	[TestCase("Unmute, currently muted, Alt+A, Unmute my audio (Alt+A). Or you can press and hold the space bar to temporarily unmute.", true)]
	[TestCase("Unmute my audio (Alt+A)", true)]
	[TestCase("Mute my audio (Alt+A)", false)]
	[TestCase("Join audio, Alt+A", null)]
	[TestCase("Stummschalten, Alt+A", null)]
	[TestCase("", null)]
	public void The_microphone_state_comes_from_its_label(string label, bool? muted) =>
		Assert.That(ZoomLabels.ParseMuted(label), Is.EqualTo(muted));

	[TestCase("Stop my video, Alt+V", true)]
	[TestCase("Start my video, Alt+V", false)]
	[TestCase("Start video (Alt+V)", false)]
	[TestCase("Video starten, Alt+V", null)]
	public void The_camera_state_comes_from_its_label(string label, bool? on) =>
		Assert.That(ZoomLabels.ParseVideoOn(label), Is.EqualTo(on));

	[TestCase("Participants, open panel, 1 participants, Alt+U", false)]
	[TestCase("Participants, close panel, 1 participants, Alt+U", true)]
	[TestCase("Chat (Alt+H)", null)]
	public void The_panel_label_names_the_opposite_of_the_state(string label, bool? open) =>
		Assert.That(ZoomLabels.ParsePanelOpen(label), Is.EqualTo(open));

	[Test]
	public void The_record_button_loses_its_accelerator_while_recording()
	{
		Assert.Multiple(() =>
		{
			Assert.That(ZoomLabels.ParseRecording(["Record to this computer (Alt+R)", "Record options"]), Is.False);
			Assert.That(ZoomLabels.ParseRecording(["Record", "Record options"]), Is.True);
			Assert.That(ZoomLabels.ParseRecording(["Share, Alt+S", "More meeting controls"]), Is.Null);
		});
	}

	[TestCase("Video content Ada Example(Host, me), Computer audio muted,Video off, Active speaker", false, false, false, ZoomFeedback.None)]
	[TestCase("Video content Ada Example(Host, me), Computer audio muted,Video off,Hand raised, Active speaker", true, false, false, ZoomFeedback.None)]
	[TestCase("Video content Ada Example(Me), Computer audio muted,Video off,Recording locally", false, false, true, ZoomFeedback.None)]
	[TestCase("Video content Ada Example(Host, me), Screen sharing, Computer audio muted,Video off", false, true, false, ZoomFeedback.None)]
	[TestCase("Video content Ada Example(Host, me), Computer audio muted,Video off,Feedback: yes", false, false, false, ZoomFeedback.Yes)]
	[TestCase("Video content Ada Example(Host, me), Computer audio muted,Video off,Feedback: I'm away", false, false, false, ZoomFeedback.Away)]
	[TestCase("Video content Ada Example(Host, me), Computer audio muted,Video off, Be right back", false, false, false, ZoomFeedback.BeRightBack)]
	[TestCase("Video content Ada Example(Host, me, Participant ID: 123456), No audio connected,Video off,Hand raised, Active speaker", true, false, false, ZoomFeedback.None)]
	public void The_own_tile_becomes_flags(string label, bool hand, bool sharing, bool recording, ZoomFeedback feedback) =>
		Assert.That(ZoomLabels.ParseOwnTile([label]), Is.EqualTo(new OwnTile(hand, sharing, recording, false, feedback)));

	[Test]
	public void A_reaction_is_seen_on_the_own_tile() =>
		Assert.That(ZoomLabels.ParseOwnTile(["Video content Ada(Host, me), Video off,Reaction: Thumbs up"])!.ReactionShown, Is.True);

	[TestCase("Lower hand Press F6 to return to the meeting controls", true, ZoomFeedback.None)]
	[TestCase("yes Press F6 to return to the meeting controls", false, ZoomFeedback.Yes)]
	[TestCase("no Press F6 to return to the meeting controls", false, ZoomFeedback.No)]
	[TestCase("Slow down Press F6 to return to the meeting controls", false, ZoomFeedback.SlowDown)]
	[TestCase("I'm back Press F6 to return to the meeting controls", false, null)]
	[TestCase("Reactions", false, ZoomFeedback.None)]
	public void The_marker_becomes_flags(string label, bool hand, ZoomFeedback? feedback) =>
		Assert.That(ZoomLabels.ParseOwnMarker(["Reactions", label]), Is.EqualTo(new OwnMarker(hand, feedback)));

	[Test]
	public void Other_people_are_ignored()
	{
		string[] tiles =
		[
			"Video content Bob Sample(Host), Computer audio muted,Video off,Hand raised,Recording locally",
			"Video content Ada Example(Me), Computer audio muted,Video off",
		];

		Assert.Multiple(() =>
		{
			Assert.That(ZoomLabels.ParseOwnTile(tiles), Is.EqualTo(new OwnTile(false, false, false, false, ZoomFeedback.None)));
			Assert.That(ZoomLabels.ParseOwnTile([tiles[0]]), Is.Null);
		});
	}

	[Test]
	public void A_display_name_cannot_set_a_flag() =>
		Assert.That(
			ZoomLabels.ParseOwnTile(["Video content Recording, Hand raised, Ada(Me), Computer audio muted,Video off"]),
			Is.EqualTo(new OwnTile(false, false, false, false, ZoomFeedback.None)));

	[Test]
	public void A_name_that_imitates_the_marker_makes_the_own_tile_unknown() =>
		Assert.That(
			ZoomLabels.ParseOwnTile(["Video content Bob (me), Video off,Hand raised", "Video content Ada(Me), Video off"]),
			Is.Null);
}
