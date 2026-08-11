using SuchByte.MacroDeck.ActionButton;
using System;

namespace FuSan21.MacroDeck.Zoom.Actions
{
    /// <summary>
    /// Start or stop sharing. Stopping does not mirror starting — the control lives on a
    /// different toolbar and answers only to a real click — so this does not use the base
    /// class's single activation.
    /// </summary>
    public class ToggleShareAction : ZoomActionBase
    {
        public override string Name => "Share Screen";

        public override string Description => "Start or stop sharing your screen in Zoom";

        public override string BindableVariable { get; set; } = "zoom_is_sharing";

        public override ZoomControl Control => ZoomControls.Share;

        public override void Trigger(string clientId, ActionButton actionButton)
        {
            try
            {
                ZoomHelper.ToggleShare(Name);
            }
            catch (Exception ex)
            {
                PluginInstance.Logger.Error("Unexpected Exception:\n{0}", ex);
            }
        }
    }
}
