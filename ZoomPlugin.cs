using FuSan21.MacroDeck.Zoom.Actions;
using SuchByte.MacroDeck.Events;
using SuchByte.MacroDeck.GUI;
using SuchByte.MacroDeck.GUI.CustomControls;
using SuchByte.MacroDeck.Plugins;
using SuchByte.MacroDeck.Profiles;
using SuchByte.MacroDeck.Variables;
using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace FuSan21.MacroDeck.Zoom
{
    public static class PluginInstance
    {
        public static AppLogger Logger;
        public static ZoomPlugin Plugin;
    }

    public class ZoomPlugin : MacroDeckPlugin
    {
        public Configuration configuration;

        public override bool CanConfigure => true;

        private ContentSelectorButton statusButton = new ContentSelectorButton();
        private readonly ToolTip statusToolTip = new ToolTip();
        private MainWindow mainWindow;

        private readonly MeetingStateChangedEvent _stateChangedEvent = new MeetingStateChangedEvent();

        public class VariableState
        {
            public string Name { get; set; }
            public VariableType Type { get; set; } = VariableType.Bool;
            public object Value { get; set; } = false;
        }

        public ZoomPlugin()
        {
            PluginInstance.Plugin ??= this;
            PluginInstance.Logger ??= new AppLogger();
            SuchByte.MacroDeck.MacroDeck.OnMainWindowLoad += MacroDeck_OnMainWindowLoad;
        }

        public override void Enable()
        {
            try
            {
                configuration ??= new Configuration(this);
                ResetVariables();

                Actions = new List<PluginAction>
                {
                    new ToggleMuteAction(),
                    new ToggleVideoAction(),
                    new ToggleShareAction(),
                    new ToggleRecordingAction(),
                    new ToggleParticipantsAction(),
                    new ToggleChatAction(),
                    new SendReactionAction(),
                    new SendEffectAction(),
                    new ToggleFeedbackAction(),
                    new EndMeetingAction(),
                };

                EventManager.RegisterEvent(_stateChangedEvent);
                ZoomHelper.AvailabilityChanged += ZoomHelper_AvailabilityChanged;

                if (SuchByte.MacroDeck.MacroDeck.MainWindow != null && !SuchByte.MacroDeck.MacroDeck.MainWindow.IsDisposed)
                {
                    MacroDeck_OnMainWindowLoad(SuchByte.MacroDeck.MacroDeck.MainWindow, EventArgs.Empty);
                }

                ApplyEnabledState();
            }
            catch (Exception ex)
            {
                PluginInstance.Logger.Error("Unexpected Exception:\n{0}", ex);
            }
        }

        /// <summary>Starts or stops the watcher to match the configured state.</summary>
        public void ApplyEnabledState()
        {
            if (configuration != null && configuration.Enabled)
            {
                ZoomHelper.Start(configuration);
            }
            else
            {
                PluginInstance.Logger.Info("Zoom integration is disabled");
                ZoomHelper.Stop();
            }

            UpdateStatusButton();
        }

        #region Variables

        public void SetVariable(VariableState variableState)
        {
            VariableManager.SetValue($"zoom_{variableState.Name}", variableState.Value, variableState.Type, this, null);
        }

        public void SetVariable(VariableState[] variableStates)
        {
            foreach (var state in variableStates)
            {
                SetVariable(state);
            }
        }

        public void ApplyState(ZoomState previous, ZoomState current)
        {
            if (current == null)
            {
                return;
            }

            SetVariable(new[]
            {
                new VariableState { Name = "in_meeting", Value = current.InMeeting },
                new VariableState { Name = "is_muted", Value = current.IsMuted },
                new VariableState { Name = "is_video_on", Value = current.IsVideoOn },
                new VariableState { Name = "is_recording", Value = current.IsRecording },
                new VariableState { Name = "is_sharing", Value = current.IsSharing },
                new VariableState { Name = "obscured", Value = current.Obscured },
            });

            // Only claim the shared slot while state is actually observable. While Zoom is
            // minimised its state cannot be read, and publishing a guess would be worse
            // than publishing nothing.
            if (current.InMeeting && !current.Obscured)
            {
                SetSharedVariables(current);
            }
            else if (previous != null && previous.InMeeting && !previous.Obscured)
            {
                ClearSharedVariables();
            }

            FireChangedEvents(previous, current);
        }

        private void SetSharedVariables(ZoomState state)
        {
            VariableManager.SetValue("meeting_platform", "zoom", VariableType.String, this, null);
            VariableManager.SetValue("meeting_in_meeting", true, VariableType.Bool, this, null);
            VariableManager.SetValue("meeting_is_muted", state.IsMuted, VariableType.Bool, this, null);
            VariableManager.SetValue("meeting_camera_on", state.IsVideoOn, VariableType.Bool, this, null);
        }

        private void ClearSharedVariables()
        {
            // Only surrender the shared slot if this plugin is the one holding it —
            // otherwise leaving a Zoom meeting would clobber an in-progress Teams call.
            var platform = Array.Find(VariableManager.Variables, v => v.Name == "meeting_platform")?.Value;
            if (!string.IsNullOrEmpty(platform) && !platform.Equals("zoom", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            VariableManager.SetValue("meeting_platform", "none", VariableType.String, this, null);
            VariableManager.SetValue("meeting_in_meeting", false, VariableType.Bool, this, null);
            VariableManager.SetValue("meeting_is_muted", false, VariableType.Bool, this, null);
            VariableManager.SetValue("meeting_camera_on", false, VariableType.Bool, this, null);
        }

        public void ResetVariables()
        {
            ApplyState(null, ZoomState.Empty);
            ClearSharedVariables();
        }

        #endregion

        #region Events

        private void FireChangedEvents(ZoomState previous, ZoomState current)
        {
            if (previous == null)
            {
                return;
            }

            var before = new Dictionary<string, bool>();
            foreach (var flag in previous.TrackedFlags())
            {
                before[flag.Name] = flag.Value;
            }

            foreach (var flag in current.TrackedFlags())
            {
                if (before.TryGetValue(flag.Name, out var was) && was != flag.Value)
                {
                    _stateChangedEvent.Trigger(flag.Name);
                }
            }
        }

        public class MeetingStateChangedEvent : IMacroDeckEvent
        {
            public string Name => "Zoom meeting state changed";

            public EventHandler<MacroDeckEventArgs> OnEvent { get; set; }

            public List<string> ParameterSuggestions
            {
                get
                {
                    var suggestions = new List<string>();
                    foreach (var flag in ZoomState.Empty.TrackedFlags())
                    {
                        suggestions.Add(flag.Name);
                    }
                    return suggestions;
                }
                set { }
            }

            public void Trigger(string parameter)
            {
                if (OnEvent == null)
                {
                    return;
                }

                try
                {
                    foreach (var profile in ProfileManager.Profiles)
                    {
                        foreach (var folder in profile.Folders)
                        {
                            if (folder.ActionButtons == null)
                            {
                                continue;
                            }

                            var buttons = folder.ActionButtons.FindAll(actionButton =>
                                actionButton.EventListeners != null &&
                                actionButton.EventListeners.Find(listener =>
                                    listener.EventToListen != null &&
                                    listener.EventToListen.Equals(Name)) != null);

                            foreach (var actionButton in buttons)
                            {
                                OnEvent(this, new MacroDeckEventArgs
                                {
                                    ActionButton = actionButton,
                                    Parameter = parameter,
                                });
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    PluginInstance.Logger.Error("Failed to dispatch state changed event:\n{0}", ex);
                }
            }
        }

        #endregion

        #region Status button

        private void MacroDeck_OnMainWindowLoad(object sender, EventArgs e)
        {
            try
            {
                mainWindow = sender as MainWindow;
                statusButton = new ContentSelectorButton
                {
                    BackgroundImageLayout = ImageLayout.Zoom
                };
                statusButton.Click += StatusButton_Click;
                mainWindow?.contentButtonPanel.Controls.Add(statusButton);
                UpdateStatusButton();
            }
            catch (Exception ex)
            {
                PluginInstance.Logger.Error("Unexpected Exception:\n{0}", ex);
            }
        }

        private void ZoomHelper_AvailabilityChanged(object sender, EventArgs e) => UpdateStatusButton();

        private void UpdateStatusButton()
        {
            try
            {
                if (mainWindow == null || !mainWindow.IsHandleCreated || statusButton == null || statusButton.IsDisposed)
                {
                    return;
                }

                mainWindow.BeginInvoke(new Action(() =>
                {
                    var enabled = configuration != null && configuration.Enabled;
                    statusButton.BackgroundImage = enabled ? Icons.Enabled : Icons.Disabled;

                    string tooltip;
                    if (!enabled)
                    {
                        tooltip = "Zoom — disabled";
                    }
                    else
                    {
                        tooltip = ZoomHelper.IsAvailable ? "Zoom — in a meeting" : "Zoom — no meeting detected";
                        if (!string.IsNullOrWhiteSpace(ZoomHelper.LastError))
                        {
                            tooltip += $" — {ZoomHelper.LastError}";
                        }
                    }

                    statusToolTip.SetToolTip(statusButton, tooltip);
                }));
            }
            catch (Exception ex)
            {
                PluginInstance.Logger.Error("Unexpected Exception:\n{0}", ex);
            }
        }

        private void StatusButton_Click(object sender, EventArgs e) => OpenConfigurator();

        #endregion

        public override void OpenConfigurator()
        {
            using var configurator = new UI.ConfigurationForm(configuration);
            configurator.ShowDialog();
        }
    }
}
