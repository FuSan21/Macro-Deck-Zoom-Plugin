using FuSan21.MacroDeck.Zoom.UI;
using SuchByte.MacroDeck.ActionButton;
using SuchByte.MacroDeck.GUI;
using SuchByte.MacroDeck.GUI.CustomControls;
using SuchByte.MacroDeck.Plugins;
using System;

namespace FuSan21.MacroDeck.Zoom.Actions
{
    /// <summary>
    /// Leaves the meeting, or ends it for everyone. Zoom asks which before it lets go, and
    /// this answers that prompt so one press is enough. Full meeting window only.
    /// </summary>
    public class EndMeetingAction : PluginAction
    {
        public override string Name => "End Meeting";

        public override string Description =>
            "Leave a Zoom meeting, or end it for everyone if you are the host (full meeting window only)";

        public override bool CanConfigure => true;

        public override ActionConfigControl GetActionConfigControl(ActionConfigurator actionConfigurator)
        {
            return new ChoiceConfig<LeaveType>(this, "On press");
        }

        public override void Trigger(string clientId, ActionButton actionButton)
        {
            try
            {
                var leave = ChoiceConfig<LeaveType>.LoadConfig(Configuration)?.Choice ?? LeaveType.Leave;
                ZoomHelper.EndMeeting(leave, $"{Name} ({leave})");
            }
            catch (Exception ex)
            {
                PluginInstance.Logger.Error("Unexpected Exception:\n{0}", ex);
            }
        }
    }
}
