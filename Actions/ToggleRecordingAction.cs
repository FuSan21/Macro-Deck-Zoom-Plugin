namespace FuSan21.MacroDeck.Zoom.Actions
{
    /// <summary>
    /// Start or stop recording. Recording is often not pinned to Zoom's toolbar, in which
    /// case it is reached through the "More" menu. Zoom shows it on the toolbar by itself
    /// while a recording is running, so stopping one works either way.
    /// </summary>
    public class ToggleRecordingAction : ZoomActionBase
    {
        public override string Name => "Toggle Recording";

        public override string Description => "Start or stop recording the Zoom meeting";

        public override string BindableVariable { get; set; } = "zoom_is_recording";

        public override ZoomControl Control => ZoomControls.Record;
    }
}
