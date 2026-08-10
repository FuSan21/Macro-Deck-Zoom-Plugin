namespace FuSan21.MacroDeck.Zoom.Actions
{
    public class ToggleShareAction : ZoomActionBase
    {
        public override string Name => "Share Screen";

        public override string Description => "Open Zoom's share screen picker";

        public override string BindableVariable { get; set; } = "zoom_is_sharing";

        public override ZoomControl Control => ZoomControls.Share;
    }
}
