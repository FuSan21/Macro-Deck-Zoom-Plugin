using Newtonsoft.Json;
using SuchByte.MacroDeck.Plugins;

namespace FuSan21.MacroDeck.Zoom
{
    public class Configuration
    {
        [JsonIgnore]
        private readonly ZoomPlugin _plugin;

        /// <summary>
        /// Whether the integration runs at all. Turning it off stops the watcher, clears
        /// the variables and leaves Zoom alone, without having to uninstall the plugin.
        /// </summary>
        public bool Enabled { get; set; } = true;

        /// <summary>
        /// Whether to send Zoom's keyboard shortcut when the controls cannot be reached —
        /// which happens when the Zoom window is minimised, or when the action is not part
        /// of the floating view. Off by default because it only works if the user has also
        /// ticked "Enable Global Shortcut" for that shortcut inside Zoom.
        /// </summary>
        public bool UseShortcutFallback { get; set; } = false;

        public Configuration(ZoomPlugin plugin)
        {
            if (plugin != null)
            {
                _plugin = plugin;
                Reload();
            }
        }

        public void Save()
        {
            PluginConfiguration.SetValue(_plugin, "config", JsonConvert.SerializeObject(this));
        }

        public void Reload()
        {
            var json = PluginConfiguration.GetValue(_plugin, "config");
            if (string.IsNullOrWhiteSpace(json))
            {
                return;
            }

            try
            {
                var config = JsonConvert.DeserializeObject<Configuration>(json);
                if (config == null)
                {
                    return;
                }

                Enabled = config.Enabled;
                UseShortcutFallback = config.UseShortcutFallback;
            }
            catch { }
        }
    }
}
