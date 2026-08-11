using SuchByte.MacroDeck.ActionButton;
using System;

namespace FuSan21.MacroDeck.Zoom.Actions
{
    /// <summary>
    /// Start or stop recording. Recording is often not pinned to Zoom's toolbar, in which
    /// case starting one is reached through the "More" menu.
    ///
    /// Stopping does not mirror starting, so this action does not use the base class's
    /// single activation: Zoom removes the accelerator from the button while a recording
    /// runs, and pressing it opens a menu instead of stopping anything.
    /// </summary>
    public class ToggleRecordingAction : ZoomActionBase
    {
        public override string Name => "Toggle Recording";

        public override string Description => "Start or stop recording the Zoom meeting";

        public override string BindableVariable { get; set; } = "zoom_is_recording";

        public override ZoomControl Control => ZoomControls.Record;

        public override void Trigger(string clientId, ActionButton actionButton)
        {
            try
            {
                ZoomHelper.ToggleRecording(Name);
            }
            catch (Exception ex)
            {
                PluginInstance.Logger.Error("Unexpected Exception:\n{0}", ex);
            }
        }
    }
}
