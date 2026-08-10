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

        /// <summary>False for controls Zoom only renders in the full meeting window.</summary>
        public bool AvailableInFloatView { get; }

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
            bool availableInFloatView = false, params string[] overflowNames)
        {
            Token = token;
            Key = key;
            Alt = alt;
            Ctrl = ctrl;
            Shift = shift;
            AvailableInFloatView = availableInFloatView;
            OverflowNames = overflowNames ?? new string[0];
        }
    }

    public static class ZoomControls
    {
        // Window classes carrying Zoom's meeting controls. Which one exists depends on the
        // view, and while sharing the full meeting window disappears entirely, replaced by
        // a floating toolbar — so all three must be searched or the plugin goes blind for
        // the whole share, losing mute and camera as well as sharing itself.
        public const string FullWindowClass = "ConfMultiTabContentWndClass";
        public const string FloatWindowClass = "ZPFloatVideoWndClass";
        public const string ShareToolbarClass = "ZPFloatToolbarClass";

        /// <summary>
        /// Zoom's toolbar customisation panel. Its entries can still be activated, and Zoom
        /// then promotes the control onto the toolbar for as long as it stays active.
        /// </summary>
        public const string OverflowToken = "More meeting controls";

        /// <summary>
        /// The recording indicator in Zoom's top bar. It sits beside "Meeting security" and
        /// "My Notes is off", and follows the same "… is on/off" convention, so its label
        /// reports the state directly.
        ///
        /// Anchoring on this rather than scanning the tree for "recording is on" keeps the
        /// lookup cache-backed, like the mute and camera buttons — a full recursive search
        /// on every poll is far more expensive than reading a cached element's label.
        /// </summary>
        public const string RecordingIndicatorToken = "recording popup";

        // Microphone, camera and end/leave are always on the toolbar, so they need no
        // overflow entry. Everything in between can be unpinned into the "More" panel.
        public static readonly ZoomControl Mute = new ZoomControl("Alt+A", 0x41, availableInFloatView: true);
        public static readonly ZoomControl Video = new ZoomControl("Alt+V", 0x56, availableInFloatView: true);
        public static readonly ZoomControl End = new ZoomControl("Alt+Q", 0x51);

        public static readonly ZoomControl Record =
            new ZoomControl("Alt+R", 0x52, overflowNames: "Record");

        public static readonly ZoomControl Share =
            new ZoomControl("Alt+S", 0x53, availableInFloatView: true, overflowNames: "Share");

        public static readonly ZoomControl Participants =
            new ZoomControl("Alt+U", 0x55, overflowNames: "Participants");

        public static readonly ZoomControl Chat =
            new ZoomControl("Alt+H", 0x48, overflowNames: "Chat");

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

        private static readonly Regex RecordingOn =
            new Regex(@"recording\s+is\s+on\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex RecordingOff =
            new Regex(@"recording\s+is\s+off\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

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

        /// <summary>
        /// Reads recording state from the top-bar indicator's label, which reads
        /// "Open recording popup, Computer recording is on".
        ///
        /// An absent indicator means not recording; Zoom only shows it during a recording.
        /// </summary>
        public static bool ParseRecording(string label)
        {
            if (string.IsNullOrWhiteSpace(label))
            {
                return false;
            }

            // Explicit "off" wins, so a future relabelling cannot read as "on".
            if (RecordingOff.IsMatch(label))
            {
                return false;
            }

            return RecordingOn.IsMatch(label);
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
