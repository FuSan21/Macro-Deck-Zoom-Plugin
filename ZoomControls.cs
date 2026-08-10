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

        public ZoomControl(string token, byte key, bool alt = true, bool ctrl = false, bool shift = false, bool availableInFloatView = false)
        {
            Token = token;
            Key = key;
            Alt = alt;
            Ctrl = ctrl;
            Shift = shift;
            AvailableInFloatView = availableInFloatView;
        }
    }

    public static class ZoomControls
    {
        // Window classes. Zoom shows one or the other, never both.
        public const string FullWindowClass = "ConfMultiTabContentWndClass";
        public const string FloatWindowClass = "ZPFloatVideoWndClass";

        /// <summary>
        /// The pane that reports mute and camera state. Present in both views and readable
        /// without the toolbar being visible, which makes it the only reliable state source.
        /// </summary>
        public const string StatePaneClass = "VideoRenderWndClass";

        public static readonly ZoomControl Mute = new ZoomControl("Alt+A", 0x41, availableInFloatView: true);
        public static readonly ZoomControl Video = new ZoomControl("Alt+V", 0x56, availableInFloatView: true);
        public static readonly ZoomControl Share = new ZoomControl("Alt+S", 0x53, availableInFloatView: true);
        public static readonly ZoomControl Participants = new ZoomControl("Alt+U", 0x55);
        public static readonly ZoomControl Chat = new ZoomControl("Alt+H", 0x48);
        public static readonly ZoomControl React = new ZoomControl("Ctrl+Shift+Y", 0x59, alt: false, ctrl: true, shift: true);
        public static readonly ZoomControl End = new ZoomControl("Alt+Q", 0x51);
    }

    /// <summary>Snapshot of the current Zoom meeting.</summary>
    public class ZoomState
    {
        public bool InMeeting { get; set; }
        public bool IsMuted { get; set; }
        public bool IsVideoOn { get; set; }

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
                && Obscured == other.Obscured;
        }

        public IEnumerable<(string Name, bool Value)> TrackedFlags()
        {
            yield return ("in_meeting", InMeeting);
            yield return ("is_muted", IsMuted);
            yield return ("is_video_on", IsVideoOn);
            yield return ("obscured", Obscured);
        }
    }

    /// <summary>
    /// Parses Zoom's video pane label, which looks like:
    ///
    ///   "Video content Fuad Hasan(Host, me), Computer audio muted,Video on, Active speaker"
    ///
    /// Anchored patterns are used rather than substring checks for two reasons: "unmuted"
    /// contains "muted", so a naive Contains inverts the mute state; and the label gains and
    /// loses trailing segments such as ", Active speaker" depending on what is happening.
    /// </summary>
    internal static class ZoomStateParser
    {
        private static readonly Regex MutePattern =
            new Regex(@"audio\s+(?<state>un)?muted", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex VideoPattern =
            new Regex(@"video\s+(?<state>on|off)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static bool TryParse(string paneName, out bool isMuted, out bool isVideoOn)
        {
            isMuted = false;
            isVideoOn = false;

            if (string.IsNullOrWhiteSpace(paneName))
            {
                return false;
            }

            var mute = MutePattern.Match(paneName);
            var video = VideoPattern.Match(paneName);

            if (!mute.Success && !video.Success)
            {
                return false;
            }

            if (mute.Success)
            {
                // The "un" group only participates when the label says "unmuted".
                isMuted = !mute.Groups["state"].Success;
            }

            if (video.Success)
            {
                isVideoOn = string.Equals(video.Groups["state"].Value, "on", StringComparison.OrdinalIgnoreCase);
            }

            return true;
        }
    }
}
