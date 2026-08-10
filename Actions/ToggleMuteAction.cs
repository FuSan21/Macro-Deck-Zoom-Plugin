namespace FuSan21.MacroDeck.Zoom.Actions
{
    public class ToggleMuteAction : ZoomActionBase
    {
        public override string Name => "Toggle Mute";

        public override string Description => "Mute or unmute your microphone in Zoom";

        public override string BindableVariable { get; set; } = "zoom_is_muted";

        public override ZoomControl Control => ZoomControls.Mute;
    }
}
