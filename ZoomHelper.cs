using FuSan21.MacroDeck.Zoom.Uia;
using System;
using System.Threading;

namespace FuSan21.MacroDeck.Zoom
{
    /// <summary>
    /// Reads and drives Zoom through UI Automation, with a keyboard-shortcut fallback.
    ///
    /// Zoom behaves differently from Teams in two ways that shape this class:
    ///
    /// 1. It renders either a full meeting window or a small floating view, with different
    ///    control sets and different labels, so controls are matched on the accelerator
    ///    token embedded in every label rather than on the visible words.
    /// 2. While minimised it discards its accessibility tree entirely — and a cached
    ///    element from before still *accepts* an Invoke while doing nothing at all. That
    ///    silent no-op is why minimised windows are treated as absent, and why the
    ///    shortcut fallback exists.
    /// </summary>
    public static class ZoomHelper
    {
        private const int PollInMeetingMs = 750;
        private const int PollIdleMs = 3000;

        private static readonly object Gate = new object();

        private static UiaControlSurface _surface;
        private static Timer _timer;
        private static ZoomState _last = ZoomState.Empty;
        private static bool _available;
        private static bool _useShortcutFallback;

        /// <summary>True when Zoom's meeting controls are currently reachable.</summary>
        public static bool IsAvailable => _available;

        public static string LastError { get; private set; }

        public static event EventHandler AvailabilityChanged;

        public static void Start(Configuration configuration)
        {
            Stop();

            lock (Gate)
            {
                try
                {
                    LastError = null;
                    _useShortcutFallback = configuration?.UseShortcutFallback ?? false;

                    // Full window first: it carries every control, the others only some.
                    // The share toolbar replaces the meeting window for the duration of a
                    // share, so it has to be searched too.
                    _surface = new UiaControlSurface(
                        ZoomControls.FullWindowClass,
                        ZoomControls.ShareToolbarClass,
                        ZoomControls.FloatWindowClass);

                    _timer = new Timer(_ => Poll(), null, 250, PollIdleMs);
                    PluginInstance.Logger.Info("Zoom UI Automation watcher started");
                }
                catch (Exception ex)
                {
                    LastError = ex.Message;
                    PluginInstance.Logger.Error("Failed to start Zoom watcher:\n{0}", ex);
                    AvailabilityChanged?.Invoke(null, EventArgs.Empty);
                }
            }
        }

        public static void Stop()
        {
            lock (Gate)
            {
                try
                {
                    _timer?.Dispose();
                    _timer = null;
                    _surface?.Dispose();
                    _surface = null;
                }
                catch (Exception ex)
                {
                    PluginInstance.Logger.Error("Error stopping Zoom watcher:\n{0}", ex);
                }
                finally
                {
                    _available = false;
                    _last = ZoomState.Empty;
                    PluginInstance.Plugin?.ResetVariables();
                    AvailabilityChanged?.Invoke(null, EventArgs.Empty);
                }
            }
        }

        /// <summary>
        /// Activates a Zoom control, preferring UI Automation and falling back to the
        /// keyboard shortcut when the window is minimised or the control is missing from
        /// the current view.
        /// </summary>
        public static bool Invoke(ZoomControl control, string description)
        {
            var surface = _surface;
            if (surface == null)
            {
                PluginInstance.Logger.Warning("Ignoring '{0}': watcher not running", description);
                return false;
            }

            try
            {
                surface.Refresh();

                if (surface.HasWindow && surface.Invoke(control.Token, description))
                {
                    PluginInstance.Logger.Trace("Invoked '{0}' via UI Automation", description);
                    Poll();
                    return true;
                }

                // Not on the toolbar: the user has not pinned it. Zoom's "More" panel is a
                // customisation surface, but its entries can still be activated, and Zoom
                // then promotes the control onto the toolbar while it stays active.
                //
                // Only one unpinned control occupies that temporary slot at a time, so
                // reaching a second one pushes the first back into the panel. Nothing to do
                // about that beyond never assuming a promoted button is still there — the
                // element cache re-resolves once the old one dies.
                if (surface.HasWindow && control.OverflowNames.Length > 0 &&
                    surface.ActivateFromOverflow(ZoomControls.OverflowToken, control.OverflowNames, description))
                {
                    Poll();
                    return true;
                }

                return FallBackToShortcut(control, description);
            }
            catch (Exception ex)
            {
                PluginInstance.Logger.Error("Failed to invoke '{0}':\n{1}", description, ex);
                return false;
            }
        }

        private static bool FallBackToShortcut(ZoomControl control, string description)
        {
            var minimised = NativeMethods.HasMinimisedWindow(ZoomControls.FullWindowClass);

            if (!_useShortcutFallback)
            {
                PluginInstance.Logger.Warning(
                    minimised
                        ? "Ignoring '{0}': the Zoom window is minimised. Enable the keyboard shortcut fallback to control Zoom while minimised."
                        : "Ignoring '{0}': control not available in the current Zoom view.",
                    description);
                return false;
            }

            PluginInstance.Logger.Info("Sending the keyboard shortcut for '{0}'", description);
            NativeMethods.SendShortcut(control.Alt, control.Ctrl, control.Shift, control.Key);

            // Deliberately not reported as success: the shortcut only reaches Zoom when the
            // user has enabled it as a global shortcut in Zoom's own settings, and there is
            // no way to observe the result while the window is minimised.
            Poll();
            return true;
        }

        private static void Poll()
        {
            var surface = _surface;
            if (surface == null)
            {
                return;
            }

            try
            {
                surface.Refresh();

                var state = ZoomState.Empty;

                if (surface.HasWindow)
                {
                    // State is read from the buttons themselves: a button always describes
                    // the local user, unlike the video tiles, where the first one belongs
                    // to whoever is speaking.
                    var muteLabel = surface.ReadName(ZoomControls.Mute.Token);
                    var videoLabel = surface.ReadName(ZoomControls.Video.Token);

                    var haveMute = ZoomStateParser.TryParseMute(muteLabel, out var muted);
                    var haveVideo = ZoomStateParser.TryParseVideo(videoLabel, out var videoOn);

                    if (haveMute || haveVideo)
                    {
                        state = new ZoomState
                        {
                            InMeeting = true,
                            IsMuted = muted,
                            IsVideoOn = videoOn,
                            // Recording is detected by searching for the indicator fresh
                            // every poll, not through the element cache the other controls
                            // use. Zoom deletes the indicator when a recording stops, but a
                            // cached reference to it keeps answering property reads without
                            // throwing, so no liveness check can tell that it died — it just
                            // goes on reporting "recording is on" until something else
                            // rebuilds the cache. Presence is the signal, so presence has to
                            // be re-established rather than remembered.
                            IsRecording = surface.AnyVisibleNameMatches(ZoomControls.RecordingActive),
                            // Zoom only shows its floating share toolbar while sharing, so
                            // that window's presence is the signal. Keying on a window class
                            // rather than a label keeps this language-independent, and costs
                            // a Win32 enumeration instead of a tree walk.
                            IsSharing = NativeMethods.HasVisibleWindow(ZoomControls.ShareToolbarClass),
                            // The toolbar is hidden and nothing was cached yet, so only
                            // part of the picture is available.
                            Obscured = !(haveMute && haveVideo)
                        };
                    }
                    else
                    {
                        // Controls exist but carry no readable labels — the toolbar has
                        // never been shown. Report unknown rather than inventing a state.
                        state = new ZoomState { InMeeting = true, Obscured = true };
                    }
                }
                else if (NativeMethods.HasMinimisedWindow(ZoomControls.FullWindowClass))
                {
                    // A meeting is running but Zoom is minimised, so nothing can be read.
                    // Reported as obscured rather than as "not in a meeting", so buttons can
                    // show unknown instead of a confidently wrong value.
                    state = new ZoomState { InMeeting = true, Obscured = true };
                }

                SetAvailability(state.InMeeting && !state.Obscured);
                RetuneTimer(state.InMeeting);

                if (!state.Equals(_last))
                {
                    var previous = _last;
                    _last = state;
                    PluginInstance.Plugin?.ApplyState(previous, state);
                }
            }
            catch (Exception ex)
            {
                PluginInstance.Logger.Trace("Poll failed: {0}", ex.Message);
            }
        }

        private static void SetAvailability(bool available)
        {
            if (_available == available)
            {
                return;
            }

            _available = available;
            PluginInstance.Logger.Info(available ? "Zoom meeting detected" : "No controllable Zoom meeting");
            AvailabilityChanged?.Invoke(null, EventArgs.Empty);
        }

        private static void RetuneTimer(bool inMeeting)
        {
            try
            {
                var interval = inMeeting ? PollInMeetingMs : PollIdleMs;
                _timer?.Change(interval, interval);
            }
            catch { }
        }
    }
}
