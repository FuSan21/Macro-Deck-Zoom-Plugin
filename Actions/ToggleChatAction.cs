namespace FuSan21.MacroDeck.Zoom.Actions
{
    /// <summary>Full meeting window only — Zoom does not render it in the floating view.</summary>
    public class ToggleChatAction : ZoomActionBase
    {
        public override string Name => "Toggle Chat";

        public override string Description => "Open or close the chat panel in Zoom (full meeting window only)";

        public override ZoomControl Control => ZoomControls.Chat;
    }
}
