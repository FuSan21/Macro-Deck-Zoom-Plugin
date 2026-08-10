using SuchByte.MacroDeck.GUI.CustomControls;
using System;
using System.Drawing;
using System.Windows.Forms;

namespace FuSan21.MacroDeck.Zoom.UI
{
    public class ConfigurationForm : DialogForm
    {
        /// <summary>
        /// Wrap width for the wordy labels. Everything else sizes to content, so this is
        /// effectively what sets the dialog's width.
        /// </summary>
        private const int TextWidth = 430;

        private readonly Configuration _config;
        private readonly FlowLayoutPanel _layout;

        private readonly Label _status = new Label { AutoSize = true };
        private readonly Label _error = new Label { AutoSize = true, MaximumSize = new Size(TextWidth, 0), ForeColor = Color.OrangeRed };
        private readonly CheckBox _enabled = new CheckBox { Text = "Enable Zoom integration", AutoSize = true };
        private readonly CheckBox _shortcuts = new CheckBox { Text = "Fall back to keyboard shortcuts", AutoSize = true };

        public ConfigurationForm(Configuration config)
        {
            _config = config;

            Text = "Zoom Plugin";
            StartPosition = FormStartPosition.CenterParent;

            var layout = new FlowLayoutPanel
            {
                Location = new Point(0, 0),
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                Padding = new Padding(16),
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink
            };
            _layout = layout;

            layout.Controls.Add(_status);
            layout.Controls.Add(_error);
            layout.Controls.Add(Spacer());

            layout.Controls.Add(_enabled);
            layout.Controls.Add(_shortcuts);
            layout.Controls.Add(Hint("Only works if you also tick \"Enable Global Shortcut\" in Zoom's own keyboard settings."));
            layout.Controls.Add(Spacer());

            layout.Controls.Add(Hint("For best results turn on: Zoom → Settings → Display & Controls → Controls → Keep meeting controls visible."));
            layout.Controls.Add(Hint("Zoom cannot be read or controlled while its window is minimised. Use the small floating window instead."));

            var save = new ButtonPrimary { Text = "Save", AutoSize = true, Margin = new Padding(0, 8, 0, 0) };
            save.Click += Save_Click;
            layout.Controls.Add(save);

            Controls.Add(layout);

            _enabled.Checked = _config?.Enabled ?? true;
            _shortcuts.Checked = _config?.UseShortcutFallback ?? false;
            _enabled.CheckedChanged += (s, e) => UpdateStatus();

            ZoomHelper.AvailabilityChanged += ZoomHelper_AvailabilityChanged;
            UpdateStatus();
            FitToContent();
        }

        /// <summary>Matches the window to whatever the layout actually needs.</summary>
        private void FitToContent()
        {
            if (IsDisposed || _layout == null)
            {
                return;
            }

            var preferred = _layout.PreferredSize;
            ClientSize = new Size(preferred.Width + Padding.Horizontal, preferred.Height + Padding.Vertical);
        }

        private static Control Spacer() => new Label { Height = 8, Width = 1 };

        private static Label Hint(string text) => new Label
        {
            Text = text,
            AutoSize = true,
            MaximumSize = new Size(TextWidth - 20, 0),
            ForeColor = Color.Gray,
            Margin = new Padding(20, 0, 0, 4)
        };

        private void ZoomHelper_AvailabilityChanged(object sender, EventArgs e) => UpdateStatus();

        private void UpdateStatus()
        {
            if (!IsHandleCreated || IsDisposed)
            {
                return;
            }

            BeginInvoke(new Action(() =>
            {
                var enabled = _enabled.Checked;
                _shortcuts.Enabled = enabled;

                _status.Text = !enabled
                    ? "Status: disabled"
                    : ZoomHelper.IsAvailable
                        ? "Status: in a Zoom meeting — controls detected"
                        : "Status: no Zoom meeting detected";

                var error = ZoomHelper.LastError;
                _error.Visible = !string.IsNullOrWhiteSpace(error);
                _error.Text = string.IsNullOrWhiteSpace(error) ? string.Empty : $"Last error: {error}";

                FitToContent();
            }));
        }

        private void Save_Click(object sender, EventArgs e)
        {
            if (_config == null)
            {
                return;
            }

            _config.Enabled = _enabled.Checked;
            _config.UseShortcutFallback = _shortcuts.Checked;
            _config.Save();

            PluginInstance.Plugin?.ApplyEnabledState();
            UpdateStatus();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            ZoomHelper.AvailabilityChanged -= ZoomHelper_AvailabilityChanged;
            base.OnFormClosed(e);
        }
    }
}
