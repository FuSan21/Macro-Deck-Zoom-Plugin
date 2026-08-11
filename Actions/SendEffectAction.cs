using FuSan21.MacroDeck.Zoom.UI;
using SuchByte.MacroDeck.ActionButton;
using SuchByte.MacroDeck.GUI;
using SuchByte.MacroDeck.GUI.CustomControls;
using SuchByte.MacroDeck.Plugins;
using System;

namespace FuSan21.MacroDeck.Zoom.Actions
{
    /// <summary>
    /// Sends an animated reaction from the palette's "Send with effect" row.
    ///
    /// Separate from <see cref="SendReactionAction"/> because Zoom treats these differently:
    /// it only plays them when the camera is on, and it lists them as their own row with
    /// their own copies of Thumbs up, Joy, Tada and Heart.
    /// </summary>
    public class SendEffectAction : PluginAction
    {
        public override string Name => "Send Animated Reaction";

        public override string Description =>
            "Send an animated reaction in Zoom (Balloon, Rocket and others). Zoom plays these only while your camera is on";

        public override bool CanConfigure => true;

        public override ActionConfigControl GetActionConfigControl(ActionConfigurator actionConfigurator)
        {
            return new ChoiceConfig<EffectType>(this, "Animated reaction");
        }

        public override void Trigger(string clientId, ActionButton actionButton)
        {
            try
            {
                var effect = ChoiceConfig<EffectType>.LoadConfig(Configuration)?.Choice ?? EffectType.Balloon;
                ZoomHelper.SendEffect(effect, $"{Name} ({effect})");
            }
            catch (Exception ex)
            {
                PluginInstance.Logger.Error("Unexpected Exception:\n{0}", ex);
            }
        }
    }
}
