using FuSan21.MacroDeck.Zoom.UI;
using SuchByte.MacroDeck.ActionButton;
using SuchByte.MacroDeck.GUI;
using SuchByte.MacroDeck.GUI.CustomControls;
using SuchByte.MacroDeck.Plugins;
using System;

namespace FuSan21.MacroDeck.Zoom.Actions
{
    /// <summary>
    /// Sends one emoji reaction, picked when the button is configured. The palette opens only
    /// long enough to press the entry and closes itself afterwards.
    /// </summary>
    public class SendReactionAction : PluginAction
    {
        public override string Name => "Send Reaction";

        public override string Description =>
            "Send an emoji reaction in Zoom: Clap, Thumbs up, Heart, Joy, Open mouth or Tada";

        public override bool CanConfigure => true;

        public override ActionConfigControl GetActionConfigControl(ActionConfigurator actionConfigurator)
        {
            return new ChoiceConfig<ReactionType>(this, "Reaction");
        }

        public override void Trigger(string clientId, ActionButton actionButton)
        {
            try
            {
                var reaction = ChoiceConfig<ReactionType>.LoadConfig(Configuration)?.Choice ?? ReactionType.Clap;
                ZoomHelper.SendReaction(reaction, $"{Name} ({reaction})");
            }
            catch (Exception ex)
            {
                PluginInstance.Logger.Error("Unexpected Exception:\n{0}", ex);
            }
        }
    }
}
