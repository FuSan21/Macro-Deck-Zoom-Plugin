namespace FuSan21.MacroDeck.Zoom.Actions
{
    public class ToggleVideoAction : ZoomActionBase
    {
        public override string Name => "Toggle Camera";

        public override string Description => "Start or stop your camera in Zoom";

        public override string BindableVariable { get; set; } = "zoom_is_video_on";

        public override ZoomControl Control => ZoomControls.Video;
    }
}
