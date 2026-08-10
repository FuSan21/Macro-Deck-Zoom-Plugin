namespace FuSan21.MacroDeck.Zoom.Actions
{
    public class ToggleShareAction : ZoomActionBase
    {
        public override string Name => "Share Screen";

        public override string Description => "Open Zoom's share screen picker, or stop sharing";

        public override ZoomControl Control => ZoomControls.Share;
    }
}
