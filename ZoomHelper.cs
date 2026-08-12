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
                    surface.ActivateFromOverflow(control.OverflowNames, description))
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

        /// <summary>Sends one of the emoji reactions.</summary>
        public static bool SendReaction(ReactionType reaction, string description)
        {
            return PressPaletteItem(ZoomControls.TokenFor(reaction), null, reaction.ToString(), description);
        }

        /// <summary>Sends one of the animated reactions. Zoom needs the camera on for these.</summary>
        public static bool SendEffect(EffectType effect, string description)
        {
            return PressPaletteItem(null, ZoomControls.NamesFor(effect), effect.ToString(), description);
        }

        /// <summary>
        /// Turns one feedback state on, or off again if it is already on.
        ///
        /// Clearing goes through the chip Zoom floats over the meeting window while a state
        /// is on, so the common case never opens the palette. Setting has to go through the
        /// palette: the chip window does not exist at all until a state is active, so there
        /// is nothing on screen to press while everything is off.
        /// </summary>
        public static bool ToggleFeedback(FeedbackType feedback, string description)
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

                if (!surface.HasWindow)
                {
                    PluginInstance.Logger.Warning("Ignoring '{0}': no Zoom meeting window", description);
                    return false;
                }

                if (surface.ActivatePrefixInWindowClass(
                        ZoomControls.FeedbackChipClass, ZoomControls.NamesFor(feedback), description))
                {
                    PluginInstance.Logger.Info("Cleared '{0}' from its chip", feedback);
                    return true;
                }
            }
            catch (Exception ex)
            {
                PluginInstance.Logger.Error("Failed to toggle '{0}':\n{1}", description, ex);
                return false;
            }

            return PressPaletteItem(null, ZoomControls.NamesFor(feedback), feedback.ToString(), description);
        }

        /// <summary>
        /// Presses an entry in the reactions palette, by accelerator or by name.
        ///
        /// The palette has to be opened first: unlike the "More" panel, whose entries stay in
        /// the tree once Zoom has built it, these buttons do not exist at all until it is on
        /// screen. It closes itself once an entry is pressed.
        /// </summary>
        private static bool PressPaletteItem(string token, string[] names, string label, string description)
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

                if (!surface.HasWindow)
                {
                    PluginInstance.Logger.Warning("Ignoring '{0}': no Zoom meeting window", description);
                    return false;
                }

                bool Press() => token != null
                    ? surface.ActivateTokenInWindowClass(ZoomControls.ReactionPanelClass, token, description)
                    : surface.InvokeExactInWindowClass(ZoomControls.ReactionPanelClass, names, description);

                // Already open from a previous press, or left open by the user.
                if (Press())
                {
                    return true;
                }

                if (!Invoke(ZoomControls.React, description))
                {
                    return false;
                }

                // The palette animates in, so its buttons are reliably absent on first look.
                for (var attempt = 0; attempt < 10; attempt++)
                {
                    Thread.Sleep(150);

                    if (Press())
                    {
                        PluginInstance.Logger.Info("Pressed '{0}' in Zoom's reactions palette", label);
                        return true;
                    }
                }

                PluginInstance.Logger.Warning("'{0}' was not found in Zoom's reactions palette", label);
                return false;
            }
            catch (Exception ex)
            {
                PluginInstance.Logger.Error("Failed to send '{0}':\n{1}", description, ex);
                return false;
            }
        }

        /// <summary>
        /// Starts or stops a screen share.
        ///
        /// Stopping needs its own path for two reasons. The stop control exists only on the
        /// share toolbar — the meeting toolbar keeps showing "Share" throughout — and the
        /// ordinary lookup would find that one first and report success while doing nothing,
        /// because both windows carry the Alt+S accelerator.
        ///
        /// And the share toolbar accepts no programmatic activation at all: Invoke and the
        /// legacy default action both throw on every control it exposes, its "Share option"
        /// split button included. A swept search of every Zoom window turned up exactly one
        /// element that can stop a share, and a real click is the only thing it answers to.
        /// </summary>
        public static bool ToggleShare(string description)
        {
            var surface = _surface;
            if (surface == null)
            {
                PluginInstance.Logger.Warning("Ignoring '{0}': watcher not running", description);
                return false;
            }

            if (!_last.IsSharing)
            {
                return Invoke(ZoomControls.Share, description);
            }

            try
            {
                surface.Refresh();

                if (surface.ClickTokenInWindowClass(
                        ZoomControls.ShareToolbarClass, ZoomControls.Share.Token, description))
                {
                    Poll();
                    return true;
                }

                PluginInstance.Logger.Warning("Could not find Zoom's stop share control");
                return false;
            }
            catch (Exception ex)
            {
                PluginInstance.Logger.Error("Failed to stop sharing:\n{0}", ex);
                return false;
            }
        }

        /// <summary>
        /// Starts or stops recording, which are not symmetrical operations.
        ///
        /// Starting is an ordinary control activation. Stopping is not: while a recording
        /// runs Zoom drops the accelerator from the button's label, so the usual lookup finds
        /// nothing, and pressing the button opens a menu rather than stopping anything. The
        /// menu lives in a window of its own, so it has to be reached separately.
        ///
        /// The button is reached the same two ways starting uses — the toolbar first, the
        /// "More" panel when the control is unpinned. Zoom does promote a running recording's
        /// button onto the toolbar, so the first route usually answers, but not while a share
        /// is in progress: the share replaces the meeting window with its own overlay and the
        /// promoted button goes with it. Without the panel fallback, stopping was impossible
        /// for anyone who had unpinned Record and then shared their screen. The panel entry
        /// opens the same Pause/Stop menu the button does.
        /// </summary>
        public static bool ToggleRecording(string description)
        {
            var surface = _surface;
            if (surface == null)
            {
                PluginInstance.Logger.Warning("Ignoring '{0}': watcher not running", description);
                return false;
            }

            if (!_last.IsRecording)
            {
                return Invoke(ZoomControls.Record, description);
            }

            try
            {
                surface.Refresh();

                if (!surface.InvokeExact(ZoomControls.RecordButtonNames, description) &&
                    !surface.ActivateFromOverflow(ZoomControls.Record.OverflowNames, description))
                {
                    PluginInstance.Logger.Warning(
                        "Could not open Zoom's recording menu to stop the recording");
                    return false;
                }

                // The menu animates in, so it is reliably absent on the first look.
                for (var attempt = 0; attempt < 8; attempt++)
                {
                    Thread.Sleep(150);

                    if (!surface.InvokeExactInWindowClass(
                            ZoomControls.RecordMenuClass, ZoomControls.StopRecordingNames, description))
                    {
                        continue;
                    }

                    // Verify rather than trust the call: this menu can accept the
                    // activation without complaint and leave the recording running, so a
                    // successful return means nothing on its own.
                    if (StoppedRecording(surface))
                    {
                        PluginInstance.Logger.Info("Stopped the recording");
                        Poll();
                        return true;
                    }

                    PluginInstance.Logger.Warning(
                        "Zoom accepted the stop and kept recording anyway");
                    return false;
                }

                PluginInstance.Logger.Warning("Zoom's recording menu did not offer a stop option");
                return false;
            }
            catch (Exception ex)
            {
                PluginInstance.Logger.Error("Failed to stop the recording:\n{0}", ex);
                return false;
            }
        }

        /// <summary>
        /// Leaves the meeting, or ends it for everyone.
        ///
        /// Two steps, because the toolbar's End button only opens a confirmation. If the
        /// chosen answer is not on it the prompt is deliberately left open rather than
        /// dismissed or answered some other way — that happens when a participant asks to end
        /// the meeting for all, and quietly leaving instead would be the wrong call to make
        /// on their behalf.
        /// </summary>
        public static bool EndMeeting(LeaveType leave, string description)
        {
            var surface = _surface;
            if (surface == null)
            {
                PluginInstance.Logger.Warning("Ignoring '{0}': watcher not running", description);
                return false;
            }

            try
            {
                var names = ZoomControls.NamesFor(leave);

                bool Answer() =>
                    surface.InvokeExactInWindowClass(ZoomControls.LeavePromptClass, names, description);

                // Already open, from a previous press or from the user.
                if (Answer())
                {
                    PluginInstance.Logger.Info("Answered Zoom's leave prompt with '{0}'", leave);
                    Poll();
                    return true;
                }

                if (!Invoke(ZoomControls.End, description))
                {
                    return false;
                }

                // The prompt animates in, so it is reliably absent on the first look.
                for (var attempt = 0; attempt < 10; attempt++)
                {
                    Thread.Sleep(150);

                    if (Answer())
                    {
                        PluginInstance.Logger.Info("Answered Zoom's leave prompt with '{0}'", leave);
                        Poll();
                        return true;
                    }
                }

                PluginInstance.Logger.Warning(
                    "Zoom's leave prompt does not offer '{0}' — leaving it open to answer by hand", leave);
                return false;
            }
            catch (Exception ex)
            {
                PluginInstance.Logger.Error("Failed to end the meeting:\n{0}", ex);
                return false;
            }
        }

        /// <summary>
        /// Waits briefly for the recording indicator to disappear. Zoom removes it when a
        /// recording ends, so its absence is the only trustworthy confirmation.
        /// </summary>
        private static bool StoppedRecording(UiaControlSurface surface)
        {
            for (var attempt = 0; attempt < 10; attempt++)
            {
                Thread.Sleep(200);
                surface.Refresh();

                if (!surface.AnyVisibleNameMatches(ZoomControls.RecordingActive))
                {
                    return true;
                }
            }

            return false;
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
