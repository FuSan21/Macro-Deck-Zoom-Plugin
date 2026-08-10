using SuchByte.MacroDeck.ActionButton;
using SuchByte.MacroDeck.Plugins;
using System;

namespace FuSan21.MacroDeck.Zoom.Actions
{
    /// <summary>
    /// Base for the Zoom actions. Each activates one control, found by the accelerator
    /// token Zoom embeds in its label, with a keyboard-shortcut fallback when the control
    /// cannot be reached.
    /// </summary>
    public abstract class ZoomActionBase : PluginAction
    {
        public override bool CanConfigure => false;

        public abstract ZoomControl Control { get; }

        public override void Trigger(string clientId, ActionButton actionButton)
        {
            try
            {
                ZoomHelper.Invoke(Control, Name);
            }
            catch (Exception ex)
            {
                PluginInstance.Logger.Error("Unexpected Exception:\n{0}", ex);
            }
        }
    }
}
