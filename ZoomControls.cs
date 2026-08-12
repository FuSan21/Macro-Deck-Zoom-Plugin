using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace FuSan21.MacroDeck.Zoom
{
    /// <summary>
    /// One Zoom meeting control: how to find it in the UI Automation tree, and the
    /// keyboard shortcut to fall back on when the tree is unavailable.
    /// </summary>
    public sealed class ZoomControl
    {
        /// <summary>
        /// Substring matched against the control's name. Zoom embeds each button's
        /// accelerator in its label, and that token is identical in the full meeting
        /// window and the floating view, and does not change with the display language —
        /// unlike the visible words, which differ on both counts.
        /// </summary>
        public string Token { get; }

        public bool Alt { get; }
        public bool Ctrl { get; }
        public bool Shift { get; }
        public byte Key { get; }

        /// <summary>
        /// Label prefixes to look for in Zoom's "More" panel when the control is not on the
        /// toolbar. Empty for controls that are always present.
        ///
        /// Several candidates are allowed because, unlike <see cref="Token"/>, these are the
        /// visible words: they change with the display language, and Zoom does not always
        /// word the panel entry the same way as the toolbar button. Only "Record" has been
        /// confirmed against a live client; the rest are the toolbar wording.
        /// </summary>
        public string[] OverflowNames { get; }

        public ZoomControl(string token, byte key, bool alt = true, bool ctrl = false, bool shift = false,
            params string[] overflowNames)
        {
            Token = token;
            Key = key;
            Alt = alt;
            Ctrl = ctrl;
            Shift = shift;
            OverflowNames = overflowNames ?? new string[0];
        }
    }

    /// <summary>The six emoji reactions, each with its own accelerator.</summary>
    public enum ReactionType
    {
        Clap,
        ThumbsUp,
        Heart,
        Joy,
        OpenMouth,
        Tada,
    }

    /// <summary>
    /// The animated reactions from the palette's "Send with effect" row. Zoom only plays
    /// these when the camera is on, and says so in a tooltip beside them.
    /// </summary>
    public enum EffectType
    {
        Balloon,
        Rocket,
        ThumbsUp,
        Joy,
        Tada,
        Heart,
    }

    /// <summary>
    /// Non-verbal feedback. Each of these is a toggle rather than a one-shot: pressing it
    /// again clears it.
    /// </summary>
    public enum FeedbackType
    {
        Yes,
        No,
        SlowDown,
        SpeedUp,
        RaiseHand,
        Away,
        BeRightBack,
    }

    /// <summary>
    /// How to answer Zoom's leave confirmation. "End meeting for all" exists only for the
    /// host; a participant who picks it will find nothing to press.
    /// </summary>
    public enum LeaveType
    {
        Leave,
        EndForAll,
    }

    public static class ZoomControls
    {
        // Window classes carrying Zoom's meeting controls. Which one exists depends on the
        // view, and while sharing the full meeting window disappears entirely, replaced by
        // a floating toolbar — so all three must be searched or the plugin goes blind for
        // the whole share, losing mute and camera as well as sharing itself.
        /// <summary>
        /// The meeting toolbar, a child window of the full meeting window.
        ///
        /// This is the only Zoom surface whose controls can be activated. The floating view's
        /// buttons expose a name and a role for screen readers and nothing else: Invoke, the
        /// legacy default action and select all return E_NOTIMPL, in any order and with any
        /// priming, so no automation can drive them. This toolbar implements the default
        /// action properly.
        ///
        /// It is searched regardless of visibility because switching to the floating view
        /// hides it rather than destroying it, and it keeps working while hidden — which is
        /// what makes the floating view controllable at all.
        /// </summary>
        public const string ControlPanelClass = "ZPControlPanelClass";

        public const string FullWindowClass = "ConfMultiTabContentWndClass";
        public const string FloatWindowClass = "ZPFloatVideoWndClass";
        public const string ShareToolbarClass = "ZPFloatToolbarClass";

        /// <summary>
        /// The window Zoom draws the "More" panel into. It is a top-level window of its own
        /// rather than part of the meeting window's tree, so it has to be searched
        /// explicitly — otherwise the panel opens and its entries are never found, which
        /// looks like the action half-firing.
        /// </summary>
        public const string OverflowPanelClass = "ZGridMultiLevelPopupWndClass";

        /// <summary>
        /// Matches the recording marker on the local user's own video tile, whose presence is
        /// the signal that <em>this</em> user is recording:
        ///
        ///   "Fuad Hasan(Host, me), Computer audio muted,Video off,Recording locally"
        ///
        /// Nothing here is drawn on screen. The string is the accessible description of a
        /// video tile, exposed for screen readers only, which is exactly why it is the one
        /// worth reading: it owes nothing to the toolbar and so survives the auto-hide that
        /// removes every visible indicator from the tree. Recording stays readable without
        /// "Keep meeting controls visible".
        ///
        /// Zoom also decorates the toolbar while recording — "Open recording popup, Computer
        /// recording is on" in the meeting window, "Recording on this computer" over a share.
        /// Both are deliberately ignored. Zoom raises a notice of the same shape when
        /// <em>someone else</em> starts recording, so matching them reports a recording this
        /// user did not start and cannot stop, and the toggle would then act on a recording
        /// that is not theirs. Per-tile wording has no such problem: there is one pane per
        /// participant, each naming its own, and the local-user marker picks out the right
        /// one. Note the marker moves — "(Host, me)" alone in a meeting, "(Me)" once someone
        /// else joins — so it is matched on the "me)" ending the two share.
        ///
        /// When no recording is running the marker is absent from the string, and when the
        /// tile itself is gone there is nothing to find, so absence means off — there is no
        /// "not recording" wording to look for.
        ///
        /// Whole-word "recording" is what keeps this honest. The toolbar also carries a
        /// "Record" button, a "Record options" menu, and a "Record row 2, column 2 …" entry
        /// in the "More" panel, none of which track state — the plain "Record" button reads
        /// identically whether or not a recording is in progress. Matching "record" loosely
        /// would latch onto those and report recording forever; Zoom's "Record on this
        /// Computer" menu entry, which *starts* a recording, is ruled out the same way. The
        /// word is left unqualified after that, rather than pinned to the observed "recording
        /// locally", so that whatever Zoom writes for a cloud recording is covered too — the
        /// local-user anchor is what makes the match safe, not the trailing word.
        /// </summary>
        public static readonly Regex RecordingActive = new Regex(
            @"\bme\).*?\brecording\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // Microphone, camera and end/leave are always on the toolbar, so they need no
        // overflow entry. Everything in between can be unpinned into the "More" panel.
        public static readonly ZoomControl Mute = new ZoomControl("Alt+A", 0x41);
        public static readonly ZoomControl Video = new ZoomControl("Alt+V", 0x56);
        public static readonly ZoomControl End = new ZoomControl("Alt+Q", 0x51);

        /// <summary>
        /// The confirmation Zoom puts up before it lets go of a meeting. Pressing End on the
        /// toolbar only opens this; it never leaves on its own.
        ///
        /// A top-level window owned by the meeting window, holding "End meeting for all",
        /// "Leave meeting" and "Cancel" — all three plain Invoke buttons. A host sees all
        /// three; a participant has no "End meeting for all".
        ///
        /// Visible labels rather than accelerators, so this path is language-dependent, the
        /// same trade-off as the recording menu.
        /// </summary>
        public const string LeavePromptClass = "zLeaveWndClass";

        private static readonly (LeaveType Type, string[] Names)[] LeaveNames =
        {
            (LeaveType.Leave, new[] { "Leave meeting" }),
            (LeaveType.EndForAll, new[] { "End meeting for all" }),
        };

        public static string[] NamesFor(LeaveType leave)
        {
            foreach (var entry in LeaveNames)
            {
                if (entry.Type == leave) { return entry.Names; }
            }

            return LeaveNames[0].Names;
        }

        public static readonly ZoomControl Record =
            new ZoomControl("Alt+R", 0x52, overflowNames: "Record");

        /// <summary>
        /// Stopping a recording takes a different route from starting one, because Zoom
        /// relabels the button once a recording is running:
        ///
        ///   idle      : "Record to this computer (Alt+R)"   — carries the accelerator
        ///   recording : "Record"                            — no accelerator at all
        ///
        /// Every other control is found by its accelerator token, so the lookup simply found
        /// nothing while recording and the action did nothing. Worse, pressing the button
        /// does not stop the recording either: it opens a menu offering "Pause recording"
        /// and "Stop recording", in a window of its own.
        ///
        /// These are visible labels rather than accelerators, so unlike the rest of the
        /// control map they are language-dependent. There is no accelerator exposed on this
        /// path to key off instead.
        /// </summary>
        public const string RecordMenuClass = "RecordInProgressMenu";

        public static readonly string[] RecordButtonNames = { "Record" };

        public static readonly string[] StopRecordingNames = { "Stop recording" };

        // Starting a share is driven like any other control: the meeting toolbar when
        // pinned, the "More" panel when not. Stopping one is the exception — the share
        // toolbar implements nothing at all — and goes through its own path.
        public static readonly ZoomControl Share =
            new ZoomControl("Alt+S", 0x53, overflowNames: "Share");

        public static readonly ZoomControl Participants =
            new ZoomControl("Alt+U", 0x55, overflowNames: "Participants");

        public static readonly ZoomControl Chat =
            new ZoomControl("Alt+H", 0x48, overflowNames: "Chat");

        /// <summary>
        /// The window Zoom draws the reactions palette into. Unlike the "More" panel, its
        /// buttons do not exist until the palette has been opened, so sending a reaction has
        /// to open it first and then wait for the buttons to appear.
        /// </summary>
        public const string ReactionPanelClass = "ZPReactionWndClass";

        /// <summary>
        /// The chip Zoom floats over the meeting window while a feedback state is on. It is a
        /// top-level window owned by the meeting window, exists only while some state is
        /// active, and holds a single button that clears it.
        /// </summary>
        public const string FeedbackChipClass = "ZPReactionAwarenessWndClass";

        /// <summary>
        /// The emoji reactions, matched on the accelerator in each label so the lookup
        /// survives a non-English client, like the toolbar controls.
        ///
        /// This also avoids a real collision. The palette's "Send with effect" row repeats
        /// Thumbs up, Joy, Tada and Heart as plain names with no accelerator, and those come
        /// first in the tree — matching by name would send the animated version every time.
        /// </summary>
        private static readonly (ReactionType Type, string Token)[] ReactionTokens =
        {
            (ReactionType.Clap, "Alt+Shift+4"),
            (ReactionType.ThumbsUp, "Alt+Shift+5"),
            (ReactionType.Heart, "Alt+Shift+6"),
            (ReactionType.Joy, "Alt+Shift+7"),
            (ReactionType.OpenMouth, "Alt+Shift+8"),
            (ReactionType.Tada, "Alt+Shift+9"),
        };

        /// <summary>
        /// The animated reactions. These carry no accelerator, so they are matched by exact
        /// name and will not be found on a client running in another language. Zoom appends
        /// the row's heading to the first button in it.
        /// </summary>
        private static readonly (EffectType Type, string[] Names)[] EffectNames =
        {
            (EffectType.Balloon, new[] { "Balloon Send with effect" }),
            (EffectType.Rocket, new[] { "Rocket" }),
            (EffectType.ThumbsUp, new[] { "Thumbs up" }),
            (EffectType.Joy, new[] { "Joy" }),
            (EffectType.Tada, new[] { "Tada" }),
            (EffectType.Heart, new[] { "Heart" }),
        };

        /// <summary>
        /// Feedback entries, with every label each one can carry.
        ///
        /// Both forms are needed because these are toggles and Zoom relabels them when they
        /// are on, in two different ways: some gain a " Selected" suffix, others swap the
        /// verb outright. Listing only the inactive label means the button works once and
        /// then cannot be found to turn off again.
        ///
        ///   Yes / No / Slow down / Speed up : "Yes"                → "Yes Selected"
        ///   Raise hand                      : "Raise hand"         → "Lower hand"
        ///   I'm away                        : "I'm away"           → "I'm back"
        ///   Be right back                   : "Be right back …"    → "I'm back"
        ///
        /// Be right back and I'm away share the "I'm back" label once either is on, so
        /// whichever is active gets cleared. That matches what the buttons do in Zoom.
        ///
        /// The chip Zoom puts on the meeting window while a state is on carries the label
        /// for the press that would clear it, which is one of these two forms but not
        /// predictably which: "Lower hand" and "I'm back" match the active label, while
        /// Yes / No / Slow down / Speed up drop the " Selected" suffix and lower-case the
        /// first letter ("yes"). Searching both forms covers it either way.
        /// </summary>
        private static readonly (FeedbackType Type, string[] Off, string[] On)[] FeedbackLabels =
        {
            (FeedbackType.Yes, new[] { "Yes" }, new[] { "Yes Selected" }),
            (FeedbackType.No, new[] { "No" }, new[] { "No Selected" }),
            (FeedbackType.SlowDown, new[] { "Slow down" }, new[] { "Slow down Selected" }),
            (FeedbackType.SpeedUp, new[] { "Speed up" }, new[] { "Speed up Selected" }),
            (FeedbackType.RaiseHand, new[] { "Raise hand" }, new[] { "Lower hand" }),
            (FeedbackType.Away, new[] { "I'm away" }, new[] { "I'm back Selected", "I'm back" }),
            (FeedbackType.BeRightBack,
                new[] { "Be right back Mute audio and video" }, new[] { "I'm back Selected", "I'm back" }),
        };

        public static string TokenFor(ReactionType reaction)
        {
            foreach (var entry in ReactionTokens)
            {
                if (entry.Type == reaction) { return entry.Token; }
            }

            return ReactionTokens[0].Token;
        }

        public static string[] NamesFor(EffectType effect)
        {
            foreach (var entry in EffectNames)
            {
                if (entry.Type == effect) { return entry.Names; }
            }

            return EffectNames[0].Names;
        }

        /// <summary>Labels the palette entry can carry, in either state.</summary>
        public static string[] NamesFor(FeedbackType feedback)
        {
            var labels = LabelsFor(feedback);
            var all = new string[labels.Off.Length + labels.On.Length];
            labels.Off.CopyTo(all, 0);
            labels.On.CopyTo(all, labels.Off.Length);
            return all;
        }


        private static (string[] Off, string[] On) LabelsFor(FeedbackType feedback)
        {
            foreach (var entry in FeedbackLabels)
            {
                if (entry.Type == feedback) { return (entry.Off, entry.On); }
            }

            return (FeedbackLabels[0].Off, FeedbackLabels[0].On);
        }

        public static readonly ZoomControl React =
            new ZoomControl("Ctrl+Shift+Y", 0x59, alt: false, ctrl: true, shift: true,
                overflowNames: new[] { "React", "Reaction" });
    }

    /// <summary>Snapshot of the current Zoom meeting.</summary>
    public class ZoomState
    {
        public bool InMeeting { get; set; }
        public bool IsMuted { get; set; }
        public bool IsVideoOn { get; set; }
        public bool IsRecording { get; set; }
        public bool IsSharing { get; set; }

        /// <summary>
        /// True when a meeting exists but Zoom is minimised, so state cannot be read and
        /// controls cannot be driven. Reported separately from "not in a meeting" so the
        /// deck can show "unknown" rather than a stale or invented value.
        /// </summary>
        public bool Obscured { get; set; }

        public static ZoomState Empty => new ZoomState();

        public bool Equals(ZoomState other)
        {
            if (other == null) return false;
            return InMeeting == other.InMeeting
                && IsMuted == other.IsMuted
                && IsVideoOn == other.IsVideoOn
                && IsRecording == other.IsRecording
                && IsSharing == other.IsSharing
                && Obscured == other.Obscured;
        }

        public IEnumerable<(string Name, bool Value)> TrackedFlags()
        {
            yield return ("in_meeting", InMeeting);
            yield return ("is_muted", IsMuted);
            yield return ("is_video_on", IsVideoOn);
            yield return ("is_recording", IsRecording);
            yield return ("is_sharing", IsSharing);
            yield return ("obscured", Obscured);
        }
    }

    /// <summary>
    /// Derives state from the toolbar buttons' own labels.
    ///
    /// The buttons are read rather than the video tiles because a button always describes
    /// the local user, whereas every participant has a video tile carrying their own state
    /// and the one Zoom renders first belongs to the active speaker. Reading tiles looks
    /// correct in a solo meeting and reports the wrong person's mute state as soon as
    /// anyone else joins.
    ///
    /// Two label styles have to be handled, because the full meeting window and the
    /// floating window word things differently:
    ///
    ///   full  : "Mute, currently unmuted, Alt+A, …"   "Start my video, Alt+V"
    ///   float : "Unmute my audio (Alt+A). Or you …"   "Start video (Alt+V)"
    ///
    /// The explicit "currently (un)muted" phrasing is preferred when present. Otherwise the
    /// verb is used: a button offering to *unmute* means you are currently muted.
    /// </summary>
    internal static class ZoomStateParser
    {
        // Word boundaries matter: "unmuted" contains "muted", and "Unmute" contains "mute",
        // so unanchored checks invert the result.
        private static readonly Regex ExplicitMute =
            new Regex(@"currently\s+(?<un>un)?muted\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex UnmuteVerb =
            new Regex(@"\bunmute\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex MuteVerb =
            new Regex(@"\bmute\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex StopVideoVerb =
            new Regex(@"\bstop\b[^,.]*\bvideo\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex StartVideoVerb =
            new Regex(@"\bstart\b[^,.]*\bvideo\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>Reads mute state from the microphone button's label.</summary>
        public static bool TryParseMute(string label, out bool isMuted)
        {
            isMuted = false;

            if (string.IsNullOrWhiteSpace(label))
            {
                return false;
            }

            var explicitMatch = ExplicitMute.Match(label);
            if (explicitMatch.Success)
            {
                isMuted = !explicitMatch.Groups["un"].Success;
                return true;
            }

            // Fall back to the offered action: "Unmute…" means currently muted.
            if (UnmuteVerb.IsMatch(label))
            {
                isMuted = true;
                return true;
            }

            if (MuteVerb.IsMatch(label))
            {
                isMuted = false;
                return true;
            }

            return false;
        }

        /// <summary>Reads camera state from the video button's label.</summary>
        public static bool TryParseVideo(string label, out bool isVideoOn)
        {
            isVideoOn = false;

            if (string.IsNullOrWhiteSpace(label))
            {
                return false;
            }

            // "Stop my video" is only offered while the camera is running.
            if (StopVideoVerb.IsMatch(label))
            {
                isVideoOn = true;
                return true;
            }

            if (StartVideoVerb.IsMatch(label))
            {
                isVideoOn = false;
                return true;
            }

            return false;
        }
    }
}
