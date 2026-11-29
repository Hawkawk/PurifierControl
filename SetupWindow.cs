using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace PurifierControl
{
    internal sealed class SetupWindow : MicaWindow
    {
        private const int DefaultHeight = 720;
        protected override bool ExtendBackdrop { get { return false; } }
        private readonly Settings current;
        private readonly DeviceProfile device;
        private readonly PresetList editor;
        private readonly SettingsScrollView scroll;
        private readonly List<Preset> startupOptions = new List<Preset>();
        private readonly ShortcutBox power, cycle;
        private readonly FluentToggle startAtLogin, powerOnAtStartup, powerOffAtShutdown;
        private readonly FluentCombo startupLevel;
        private readonly bool startsAtLogin;
        private readonly Action<Settings, bool?> save;

        internal SetupWindow(Settings settings, DeviceProfile selected, Action<Settings, bool?> save)
        {
            SuspendLayout();
            current = settings;
            device = selected;
            this.save = save;
            Text = "净化器控制 · 设置";
            Font = new Font("Microsoft YaHei UI", 10);
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(583, DefaultHeight);
            MinimumSize = new Size(504, 485);
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = MaximizeBox = false;
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(14, 12, 14, 12) };
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(layout);
            var global = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 1, AutoSize = true, Margin = new Padding(0) };
            global.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            scroll = new SettingsScrollView(global) { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 10) };
            layout.Controls.Add(scroll);

            var account = Pair();
            account.Controls.Add(new FluentLabel("米家设备", 12, true) { Anchor = AnchorStyles.Left, Margin = new Padding(0) });
            account.Controls.Add(DialogActions.Button(device == null ? "扫码登录" : "管理连接", false, (s, e) => { DialogResult = DialogResult.Retry; }));
            global.Controls.Add(account);
            global.Controls.Add(new FluentLabel(device == null ? "尚未连接净化器" : device.Name + " · " + device.Model, 9) {
                Secondary = true, Margin = new Padding(0, 0, 0, 3)
            });

            global.Controls.Add(Heading("快捷键"));
            power = new ShortcutBox(settings.Power) { Width = 160, AccessibleName = "电源快捷键" };
            cycle = new ShortcutBox(settings.Cycle) { Width = 160, AccessibleName = "循环预设快捷键" };
            global.Controls.Add(SettingRow("电源键", power));
            global.Controls.Add(SettingRow("循环预设", cycle));

            global.Controls.Add(Heading("开关机联动"));
            startsAtLogin = Settings.StartsAtLogin();
            startAtLogin = AddToggle(global, "开机自启（登录 Windows 后进入托盘）", startsAtLogin);
            powerOnAtStartup = AddToggle(global, "开机时开启净化器", settings.PowerOnAtStartup);
            startupLevel = new FluentCombo { Width = 228, AccessibleName = "开机档位", DropDownHeight = 225 };
            global.Controls.Add(SettingRow("开机档位", startupLevel));
            powerOffAtShutdown = AddToggle(global, "关机时关闭净化器", settings.PowerOffAtShutdown);
            startAtLogin.CheckedChanged += (s, e) => UpdatePowerOptions();
            powerOnAtStartup.CheckedChanged += (s, e) => UpdatePowerOptions();
            UpdatePowerOptions();

            if (device != null)
            {
                editor = new PresetList(device, current.PresetsFor(device));
                global.Controls.Add(editor);
                editor.Changed += (s, e) => UpdateStartupLevels(SelectedStartupPreset());
                editor.Reveal += card => scroll.Reveal(card);
            }
            UpdateStartupLevels(editor != null && settings.AppliesTo(device)
                ? editor.Values.FirstOrDefault(p => p.Level == settings.StartupPresetLevel) : null);
            var actions = DialogActions.Row();
            var commit = DialogActions.Button("保存", true, (s, e) => Save());
            var cancel = DialogActions.Button("取消", false, (s, e) => Close());
            cancel.DialogResult = DialogResult.Cancel;
            CancelButton = cancel;
            actions.Controls.Add(commit);
            actions.Controls.Add(cancel);
            layout.Controls.Add(actions);
            ResumeLayout(true);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            var area = Screen.FromHandle(Handle).WorkingArea;
            int desiredHeight = LogicalToDeviceUnits(DefaultHeight) + Height - ClientSize.Height;
            Height = Math.Min(desiredHeight, area.Height - 16);
            RefreshTheme();
        }

        protected override void OnThemeApplied()
        {
            if (scroll != null) scroll.ApplyTheme(Theme);
            if (editor != null) editor.ApplyTheme(Theme);
        }

        private static FluentLabel Heading(string text) { return new FluentLabel(text, 12, true) { Margin = new Padding(0, 16, 0, 6) }; }
        private static TableLayoutPanel Pair()
        {
            var row = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = new Padding(0, 2, 0, 4) };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            return row;
        }
        private static TableLayoutPanel SettingRow(string title, Control input)
        {
            var row = Pair();
            row.Controls.Add(new FluentLabel(title) { Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 5, 0) });
            input.Anchor = AnchorStyles.Right;
            row.Controls.Add(input);
            return row;
        }
        private static FluentToggle AddToggle(TableLayoutPanel parent, string title, bool enabled)
        {
            var toggle = new FluentToggle { Checked = enabled, AccessibleName = title, BackColor = Color.Transparent };
            parent.Controls.Add(SettingRow(title, toggle));
            return toggle;
        }

        private void UpdatePowerOptions()
        {
            powerOnAtStartup.Enabled = startAtLogin.Checked;
            startupLevel.Enabled = startAtLogin.Checked && powerOnAtStartup.Checked;
        }

        private Preset SelectedStartupPreset()
        {
            int index = startupLevel.SelectedIndex - 1;
            return index >= 0 && index < startupOptions.Count ? startupOptions[index] : null;
        }

        private void UpdateStartupLevels(Preset selected)
        {
            startupOptions.Clear();
            startupLevel.BeginUpdate();
            startupLevel.Items.Clear();
            startupLevel.Items.Add("记忆上次档位");
            if (editor != null)
            {
                foreach (var preset in editor.Values)
                {
                    startupOptions.Add(preset);
                    startupLevel.Items.Add(preset.Title);
                }
            }
            startupLevel.SelectedIndex = startupOptions.IndexOf(selected) + 1;
            startupLevel.DropDownHeight = startupLevel.ItemHeight * startupLevel.Items.Count + 4;
            startupLevel.EndUpdate();
        }

        private void Save()
        {
            try
            {
                var presets = editor == null ? null : editor.Values;
                if (presets != null && device.LevelCount != 0) Settings.ValidatePresets(device, presets);
                var startupPreset = SelectedStartupPreset();
                var settings = new Settings { Power = power.Value, Cycle = cycle.Value, PowerOnAtStartup = powerOnAtStartup.Checked,
                    PowerOffAtShutdown = powerOffAtShutdown.Checked,
                    PresetDeviceKey = device == null || device.LevelCount == 0 ? current.PresetDeviceKey : device.Key,
                    Presets = device == null || device.LevelCount == 0 ? current.Presets : presets,
                    StartupPresetLevel = device == null || device.LevelCount == 0 ? current.StartupPresetLevel
                        : startupPreset == null ? (int?)null : startupPreset.Level };
                settings.Validate();
                save(settings, startAtLogin.Checked == startsAtLogin ? (bool?)null : startAtLogin.Checked);
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Information); }
        }

    }

    internal sealed class ShortcutBox : TextBox
    {
        internal Shortcut Value { get; private set; }
        internal ShortcutBox(Shortcut value) { Value = value; Text = value.ToString(); ReadOnly = true; }
        protected override bool ProcessCmdKey(ref Message message, Keys keyData)
        {
            var value = new Shortcut {
                Key = (int)(keyData & Keys.KeyCode),
                Modifiers = ((keyData & Keys.Control) != 0 ? 2u : 0u) | ((keyData & Keys.Alt) != 0 ? 1u : 0u)
                    | ((keyData & Keys.Shift) != 0 ? 4u : 0u)
            };
            if (!value.Valid() || (value.Key == (int)Keys.Tab && value.Modifiers == 4)) return base.ProcessCmdKey(ref message, keyData);
            Value = value;
            Text = value.ToString();
            return true;
        }
    }
}
