namespace FuSan21.MacroDeck.Zoom.Actions
{
    /// <summary>
    /// Zoom asks for confirmation after this, so it does not leave the meeting on its own.
    /// Full meeting window only.
    /// </summary>
    public class EndMeetingAction : ZoomActionBase
    {
        public override string Name => "End Meeting";

        public override string Description => "Open Zoom's end/leave meeting prompt (full meeting window only)";

        public override ZoomControl Control => ZoomControls.End;
    }
}
