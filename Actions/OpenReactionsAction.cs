namespace FuSan21.MacroDeck.Zoom.Actions
{
    /// <summary>
    /// Opens the reactions panel. Zoom nests the individual reactions behind this panel,
    /// and those items have not been surveyed, so this opens the picker rather than
    /// sending a specific reaction. Full meeting window only.
    /// </summary>
    public class OpenReactionsAction : ZoomActionBase
    {
        public override string Name => "Open Reactions";

        public override string Description => "Open the reactions panel in Zoom (full meeting window only)";

        public override ZoomControl Control => ZoomControls.React;
    }
}
