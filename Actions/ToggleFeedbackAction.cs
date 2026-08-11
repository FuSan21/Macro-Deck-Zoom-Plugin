using FuSan21.MacroDeck.Zoom.UI;
using SuchByte.MacroDeck.ActionButton;
using SuchByte.MacroDeck.GUI;
using SuchByte.MacroDeck.GUI.CustomControls;
using SuchByte.MacroDeck.Plugins;
using System;

namespace FuSan21.MacroDeck.Zoom.Actions
{
    /// <summary>
    /// Turns one non-verbal feedback state on, or off again if it is already on.
    ///
    /// Separate from the reaction actions because these are states rather than one-shots:
    /// a raised hand stays raised, and Zoom relabels the button while it is on. Pressing the
    /// same deck button again clears it.
    /// </summary>
    public class ToggleFeedbackAction : PluginAction
    {
        public override string Name => "Toggle Feedback";

        public override string Description =>
            "Raise your hand, answer yes or no, ask to slow down or speed up, or set away / be right back in Zoom. Press again to clear it";

        public override bool CanConfigure => true;

        public override ActionConfigControl GetActionConfigControl(ActionConfigurator actionConfigurator)
        {
            return new ChoiceConfig<FeedbackType>(this, "Feedback");
        }

        public override void Trigger(string clientId, ActionButton actionButton)
        {
            try
            {
                var feedback = ChoiceConfig<FeedbackType>.LoadConfig(Configuration)?.Choice ?? FeedbackType.RaiseHand;
                ZoomHelper.ToggleFeedback(feedback, $"{Name} ({feedback})");
            }
            catch (Exception ex)
            {
                PluginInstance.Logger.Error("Unexpected Exception:\n{0}", ex);
            }
        }
    }
}
