using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace PurifierControl
{
    internal sealed class MainWindow : MicaWindow
    {
        internal const string Title = "净化器控制";
        private const int PanelGap = 10;
        private enum ActionKind { Refresh, Power, Cycle, SetLevel, StartupPowerOn }
        private readonly Purifier purifier = new Purifier();
        private readonly CancellationTokenSource controlRequests = new CancellationTokenSource();
        private Task<DeviceState> activeRequest;
        private bool endingSession;
        private DateTime shutdownQueryUtc;
        private readonly Overlay overlay = new Overlay();
        private readonly Hotkeys hotkeys;
        private readonly NotifyIcon tray;
        private readonly Timer timer, sliderCommit, slideTimer;
        private readonly Stopwatch slideElapsed = new Stopwatch();
        private Rectangle slideTarget;
        private Size preferredSize;
        private Size resizeStart;
        private readonly FluentLabel deviceName, powerLabel, detailLabel, statusLabel, levelCaption, currentLevel, levelRange,
            minimumLevelLabel, maximumLevelLabel;
        private readonly FluentSliderHint targetLevel;
        private readonly FluentButton powerButton, cycleButton;
        private readonly FluentSlider levelSlider;
        private readonly TableLayoutPanel presetGrid;
        private readonly ToolTip presetHints = new ToolTip();
        private readonly ToolStripMenuItem trayPower, trayCycle;
        private readonly Queue<Tuple<ActionKind, int>> commands = new Queue<Tuple<ActionKind, int>>();
        private Settings settings;
        private List<Preset> activePresets = new List<Preset>();
        private DeviceState state;
        private bool busy, editing, exiting, fresh, hotkeysBound, connecting, needsLogin, startupPending;
        private bool updatingSlider, draggingSlider;
        private int failures;
        private string shortcutError;
        private string iconText;
        private Icon trayIcon;
        private SetupWindow setupWindow;
        private MicaWindow connectionWindow;

        internal MainWindow()
        {
            SuspendLayout();
            Text = Title;
            Font = new Font("Microsoft YaHei UI", 10f);
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.Sizable;
            ClientSize = new Size(450, 404);
            MinimumSize = new Size(396, 405);
            preferredSize = Settings.LoadPanelSize();
            StartPosition = FormStartPosition.Manual;
            MaximizeBox = false;
            using (var logo = typeof(MainWindow).Assembly.GetManifestResourceStream("PurifierControl.Logo.ico"))
            using (var icon = new Icon(logo))
                Icon = (Icon)icon.Clone();

            var layout = new TableLayoutPanel {
                Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(16, 14, 16, 10),
                BackColor = Color.Transparent
            };
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(layout);
            var header = new TableLayoutPanel {
                ColumnCount = 2, Dock = DockStyle.Fill, AutoSize = true, Margin = new Padding(0, 0, 0, 10), BackColor = Color.Transparent
            };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            deviceName = new FluentLabel("米家空气净化器", 14f, true) {
                Dock = DockStyle.Fill, AutoEllipsis = true, Margin = new Padding(0, 0, 3, 0)
            };
            header.Controls.Add(deviceName);
            powerLabel = new FluentLabel("同步中", 9f) {
                Secondary = true, Anchor = AnchorStyles.Right, Margin = new Padding(0)
            };
            header.Controls.Add(powerLabel);
            layout.Controls.Add(header);

            var levelSurface = new FluentSurface {
                Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 15), Padding = new Padding(12, 10, 12, 8),
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink
            };
            var levelPanel = new TableLayoutPanel {
                ColumnCount = 1, RowCount = 4, Dock = DockStyle.Top, AutoSize = true, BackColor = Color.Transparent, Margin = new Padding(0)
            };
            levelSurface.Controls.Add(levelPanel);
            var levelHeading = new TableLayoutPanel { ColumnCount = 2, Dock = DockStyle.Fill, AutoSize = true, Margin = new Padding(0) };
            levelHeading.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            levelHeading.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            levelCaption = new FluentLabel("当前档位", 10, true) { Margin = new Padding(0) };
            detailLabel = new FluentLabel("", 9) { Secondary = true, Anchor = AnchorStyles.Right, Margin = new Padding(0) };
            levelHeading.Controls.Add(levelCaption);
            levelHeading.Controls.Add(detailLabel);
            levelPanel.Controls.Add(levelHeading);

            var levelReadout = new TableLayoutPanel {
                ColumnCount = 3, Dock = DockStyle.Fill, AutoSize = true, Margin = new Padding(0, 4, 0, 0)
            };
            levelReadout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            levelReadout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            levelReadout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 86));
            currentLevel = new FluentLabel("—", 24f, true) { Margin = new Padding(0) };
            levelRange = new FluentLabel("", 10) { Secondary = true, Anchor = AnchorStyles.Left, Margin = new Padding(10, 0, 0, 0) };
            targetLevel = new FluentSliderHint { Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(0) };
            levelReadout.Controls.Add(currentLevel);
            levelReadout.Controls.Add(levelRange);
            levelReadout.Controls.Add(targetLevel);
            levelPanel.Controls.Add(levelReadout);

            levelSlider = new FluentSlider {
                Minimum = 0, Maximum = 0,
                Dock = DockStyle.Fill, Margin = new Padding(0),
                AccessibleName = "风机档位"
            };
            levelPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            levelPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            levelPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, FluentSlider.TrackHeight));
            levelPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            levelPanel.Controls.Add(levelSlider);
            var endpoints = new TableLayoutPanel { ColumnCount = 2, Dock = DockStyle.Fill, AutoSize = true, Margin = new Padding(0) };
            endpoints.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            endpoints.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            minimumLevelLabel = new FluentLabel("", 9) { Secondary = true, Margin = new Padding(11, 0, 0, 0), Anchor = AnchorStyles.Left };
            maximumLevelLabel = new FluentLabel("", 9) { Secondary = true, Margin = new Padding(0, 0, 10, 0), Anchor = AnchorStyles.Right };
            endpoints.Controls.Add(minimumLevelLabel);
            endpoints.Controls.Add(maximumLevelLabel);
            levelPanel.Controls.Add(endpoints);
            layout.Controls.Add(levelSurface);

            sliderCommit = new Timer { Interval = 220 };
            sliderCommit.Tick += (s, e) => {
                if (!draggingSlider || (Control.MouseButtons & MouseButtons.Left) == 0) CommitSlider();
            };
            levelSlider.MouseDown += (s, e) => { if (e.Button == MouseButtons.Left) draggingSlider = true; };
            levelSlider.MouseUp += (s, e) => {
                if (e.Button == MouseButtons.Left && sliderCommit.Enabled) CommitSlider();
                else draggingSlider = false;
            };
            levelSlider.ValueChanged += (s, e) => {
                if (updatingSlider) return;
                targetLevel.Text = purifier.Selected == null ? "" : "目标 · " + purifier.Selected.LevelNumber(levelSlider.Value);
                sliderCommit.Stop();
                sliderCommit.Start();
            };

            var presets = new TableLayoutPanel { ColumnCount = 1, RowCount = 2, Dock = DockStyle.Fill, Margin = new Padding(0) };
            presets.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            presets.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            presets.Controls.Add(new FluentLabel("预设", 11f, true) { Margin = new Padding(0, 0, 0, 7) });
            var presetScroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Margin = new Padding(0), TabStop = false };
            presetGrid = new TableLayoutPanel { ColumnCount = 3, Dock = DockStyle.Top, AutoSize = true, Margin = new Padding(0) };
            for (int column = 0; column < presetGrid.ColumnCount; column++)
                presetGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / presetGrid.ColumnCount));
            presetScroll.Controls.Add(presetGrid);
            presets.Controls.Add(presetScroll);
            layout.Controls.Add(presets);

            var actions = new TableLayoutPanel {
                ColumnCount = 3, RowCount = 1, Dock = DockStyle.Fill, Margin = new Padding(0, 12, 0, 4)
            };
            actions.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            actions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 78));
            layout.Controls.Add(actions);
            powerButton = Button(actions, "切换电源", false, (s, e) => Enqueue(ActionKind.Power));
            cycleButton = Button(actions, "下一个预设", false, (s, e) => Enqueue(ActionKind.Cycle));
            Button(actions, "设置", false, (s, e) => EditSettings());

            statusLabel = new FluentLabel("初次同步…", 9f) { Secondary = true, Margin = new Padding(0, 6, 0, 0) };
            statusLabel.AutoSize = false;
            statusLabel.Dock = DockStyle.Top;
            statusLabel.Height = 36;
            statusLabel.TextAlign = ContentAlignment.MiddleLeft;
            layout.Controls.Add(statusLabel);

            var menu = new ContextMenuStrip();
            menu.Items.Add("打开控制面板", null, (s, e) => BeginInvoke((Action)ShowPanel));
            menu.Items.Add("立即刷新", null, (s, e) => Enqueue(ActionKind.Refresh));
            menu.Items.Add("米家账号与设备", null, (s, e) => BeginInvoke((Action)(() => ConnectDevices(false))));
            trayPower = (ToolStripMenuItem)menu.Items.Add("切换电源", null, (s, e) => Enqueue(ActionKind.Power));
            trayCycle = (ToolStripMenuItem)menu.Items.Add("下一个预设", null, (s, e) => Enqueue(ActionKind.Cycle));
            menu.Items.Add("设置", null, (s, e) => BeginInvoke((Action)(() => { ShowPanel(); EditSettings(); })));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出", null, (s, e) => Exit());
            tray = new NotifyIcon { Text = "净化器 · 正在同步", ContextMenuStrip = menu };
            tray.MouseClick += (s, e) => {
                if (e.Button != MouseButtons.Left) return;
                if (Visible && WindowState != FormWindowState.Minimized && setupWindow == null) HidePanel();
                else ShowPanel();
            };
            UpdateIcon("…");
            tray.Visible = true;

            hotkeys = new Hotkeys(Handle);
            hotkeys.Pressed += command => { if (!editing) Enqueue(command == 1 ? ActionKind.Power : ActionKind.Cycle); };
            string loadError;
            settings = Settings.Load(out loadError);
            try { hotkeys.Bind(settings); hotkeysBound = true; }
            catch (InvalidOperationException ex) { shortcutError = loadError = ex.Message; }
            UpdateKeyLabels();

            timer = new Timer { Interval = 2000 };
            timer.Tick += (s, e) => { if (!busy && !editing) Enqueue(ActionKind.Refresh); };
            timer.Start();
            slideTimer = new Timer { Interval = 15 };
            slideTimer.Tick += (s, e) => AdvanceSlide();
            ResumeLayout(true);
            RefreshTheme();
            needsLogin = !purifier.HasSession;
            ApplyDevice();
            if (loadError != null) Report(loadError, true);
        }

        internal void Start(bool trayOnly, bool windowsStartup)
        {
            if (!trayOnly) ShowPanel();
            startupPending = windowsStartup && settings.PowerOnAtStartup;
            if (needsLogin || purifier.Selected == null)
                BeginInvoke((Action)(() => ConnectDevices(false)));
            else RefreshOrStart();
        }

        private void RefreshOrStart()
        {
            if (needsLogin || purifier.Selected == null || exiting) return;
            bool start = startupPending;
            startupPending = false;
            Enqueue(start ? ActionKind.StartupPowerOn : ActionKind.Refresh);
        }

        private async void ConnectDevices(bool forceLogin)
        {
            if (connecting || editing || exiting) return;
            connecting = true;
            sliderCommit.Stop();
            commands.Clear();
            var pending = activeRequest;
            if (pending != null)
            {
                try { await pending; }
                catch (Exception) { }
            }
            if (exiting) return;
            var previousDevice = purifier.Selected;
            try
            {
                bool signIn = forceLogin || needsLogin || !purifier.HasSession;
                while (!exiting)
                {
                    if (signIn)
                    {
                        bool expired = needsLogin && purifier.HasSession;
                        using (var login = new LoginWindow(purifier.Region, expired))
                        {
                            if (ShowConnectionWindow(login) != DialogResult.OK) break;
                            purifier.SignIn(login.Session);
                            needsLogin = false;
                        }
                        if (expired && purifier.Selected != null) break;
                    }
                    using (var selection = new DeviceWindow(purifier, signIn || purifier.Selected == null))
                    {
                        var result = ShowConnectionWindow(selection);
                        if (selection.SessionExpired) needsLogin = true;
                        if (result == DialogResult.Retry) { signIn = true; continue; }
                        if (result == DialogResult.OK && selection.Selection != null) purifier.Select(selection.Selection);
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                if (!exiting) MessageBox.Show(ex is InvalidOperationException ? ex.Message : "无法保存米家登入或设备信息。",
                    Title, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            finally
            {
                connecting = false;
                if (!exiting)
                {
                    if (previousDevice != purifier.Selected || needsLogin) state = null;
                    ApplyDevice();
                    RefreshOrStart();
                }
            }
        }

        private DialogResult ShowConnectionWindow(MicaWindow dialog)
        {
            connectionWindow = dialog;
            dialog.Icon = Icon;
            try { return Visible ? dialog.ShowDialog(this) : dialog.ShowDialog(); }
            finally { connectionWindow = null; }
        }

        private void ApplyDevice()
        {
            var device = purifier.Selected;
            bool available = device != null && !needsLogin;
            activePresets = available ? settings.PresetsFor(device) : new List<Preset>();
            deviceName.Text = device == null ? "米家空气净化器" : device.Name;
            powerButton.Enabled = trayPower.Enabled = available;
            cycleButton.Enabled = trayCycle.Enabled = activePresets.Count > 0;
            updatingSlider = true;
            levelSlider.Value = 0;
            levelSlider.Maximum = available ? Math.Max(0, device.LevelCount - 1) : 0;
            levelSlider.Enabled = available && device.LevelCount > 1;
            minimumLevelLabel.Text = available && device.LevelCount > 0 ? device.Levels[0].Value.ToString() : "";
            maximumLevelLabel.Text = available && device.LevelCount > 1 ? device.Levels[device.LevelCount - 1].Value.ToString() : "";
            updatingSlider = false;
            BuildPresetCards();
            Render();
            if (!available) statusLabel.Text = needsLogin ? "请在设置或托盘菜单中扫码登入米家。" : "请从米家账号里选择一台净化器。";
        }

        protected override void OnThemeApplied()
        {
            // The drag preview changes often. Keep it on an opaque card with a fixed-size cell.
            if (targetLevel != null) targetLevel.Palette = Theme;
        }

        private static FluentButton Button(TableLayoutPanel row, string text, bool primary, EventHandler action)
        {
            var button = new FluentButton {
                Text = text, Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, 7, 0), Primary = primary
            };
            button.Click += action;
            row.Controls.Add(button);
            return button;
        }

        private void BuildPresetCards()
        {
            presetGrid.SuspendLayout();
            presetHints.RemoveAll();
            while (presetGrid.Controls.Count > 0)
                presetGrid.Controls[0].Dispose();
            presetGrid.RowStyles.Clear();
            presetGrid.RowCount = (activePresets.Count + presetGrid.ColumnCount - 1) / presetGrid.ColumnCount;
            for (int row = 0; row < presetGrid.RowCount; row++)
                presetGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            for (int index = 0; index < activePresets.Count; index++)
            {
                var preset = activePresets[index];
                string name = preset.Name.Trim();
                if (name.StartsWith(preset.Emoji, StringComparison.Ordinal))
                    name = name.Substring(preset.Emoji.Length).TrimStart();
                var button = new FluentButton {
                    Text = name, AccessibleName = preset.Title, AccessibleDescription = FormatLevel(preset.Level),
                    Tag = preset, Dock = DockStyle.Fill, MinimumSize = new Size(0, 43),
                    Margin = new Padding(0, 0, 7, 7), Padding = new Padding(4, 0, 4, 0),
                    FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false, UseMnemonic = false, AutoEllipsis = true,
                    TextImageRelation = TextImageRelation.ImageBeforeText
                };
                button.ApplyTheme(Theme);
                using (var icon = EmojiIcon.Create(preset.Emoji))
                using (var image = icon.ToBitmap())
                    button.Image = new Bitmap(image, new Size(22, 22));
                button.Disposed += (s, e) => button.Image.Dispose();
                button.Click += (s, e) => Enqueue(ActionKind.SetLevel, preset.Level);
                presetHints.SetToolTip(button, preset.Title + " · " + FormatLevel(preset.Level));
                presetGrid.Controls.Add(button, index % presetGrid.ColumnCount, index / presetGrid.ColumnCount);
            }
            presetGrid.ResumeLayout(true);
            HighlightPreset();
        }

        private void HighlightPreset()
        {
            var active = fresh ? Settings.Active(activePresets, state) : null;
            foreach (FluentButton button in presetGrid.Controls)
                button.Selected = ReferenceEquals(button.Tag, active);
        }

        private void CommitSlider()
        {
            sliderCommit.Stop();
            draggingSlider = false;
            if (fresh && !busy && state != null && state.On && state.IsLevelMode && state.Level == levelSlider.Value)
            {
                targetLevel.Text = "";
                return;
            }
            Enqueue(ActionKind.SetLevel, levelSlider.Value);
        }

        private void UpdateKeyLabels()
        {
            powerButton.Text = trayPower.Text = "电源  " + (hotkeysBound ? settings.Power.ToString() : "");
            cycleButton.Text = trayCycle.Text = "循环预设  " + (hotkeysBound ? settings.Cycle.ToString() : "");
        }

        internal void ShowPanel()
        {
            if (exiting || IsDisposed) return;
            if (connectionWindow != null) { connectionWindow.Activate(); return; }
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            if (!Visible)
            {
                RefreshTheme();
                SlideUp(Screen.FromPoint(Cursor.Position).WorkingArea);
            }
            if (setupWindow != null)
            {
                setupWindow.Activate();
                return;
            }
            Activate();
        }

        private void SlideUp(Rectangle workArea)
        {
            // Move to the destination monitor before sizing so per-monitor DPI changes can apply.
            if (!workArea.Contains(new Point(Left + Width / 2, Top + 16)))
                Location = new Point(workArea.Left + workArea.Width / 2, workArea.Top + workArea.Height / 2);
            double scale = DeviceDpi / 96.0;
            var size = preferredSize.IsEmpty ? Size : ScaleSize(preferredSize, scale);
            int width = Math.Min(Math.Max(MinimumSize.Width, size.Width), workArea.Width - 2 * PanelGap);
            int height = Math.Min(Math.Max(MinimumSize.Height, size.Height), workArea.Height - 2 * PanelGap);
            slideTarget = new Rectangle(workArea.Right - width - PanelGap, workArea.Bottom - height - PanelGap, width, height);
            bool animate = SystemInformation.IsMenuAnimationEnabled;
            var initialBounds = slideTarget;
            // Keep the whole DWM frame visible during the slide, including the title and corners.
            if (animate) initialBounds.Offset(0, PanelGap);
            Bounds = initialBounds;
            Show();
            if (!animate) return;
            slideElapsed.Restart();
            slideTimer.Start();
        }

        private void AdvanceSlide()
        {
            const double durationMs = 150;
            double remaining = 1 - Math.Min(1, slideElapsed.Elapsed.TotalMilliseconds / durationMs);
            if (remaining == 0 || !Visible || WindowState == FormWindowState.Minimized)
            {
                FinishSlide();
                return;
            }

            int offset = (int)Math.Round(PanelGap * remaining * remaining);
            Location = new Point(slideTarget.X, slideTarget.Y + offset);
        }

        private void FinishSlide()
        {
            slideTimer.Stop();
            slideElapsed.Stop();
            if (Visible && WindowState == FormWindowState.Normal) Location = slideTarget.Location;
        }

        private void HidePanel()
        {
            slideTimer.Stop();
            slideElapsed.Stop();
            Hide();
        }

        private static Size ScaleSize(Size size, double factor)
        {
            return new Size((int)Math.Round(size.Width * factor), (int)Math.Round(size.Height * factor));
        }

        protected override void OnResizeBegin(EventArgs e)
        {
            if (slideTimer != null && slideTimer.Enabled) FinishSlide();
            resizeStart = Size;
            base.OnResizeBegin(e);
        }

        protected override void OnResizeEnd(EventArgs e)
        {
            base.OnResizeEnd(e);
            if (WindowState != FormWindowState.Normal || Size == resizeStart) return;
            preferredSize = ScaleSize(Size, 96.0 / DeviceDpi);
            Settings.SavePanelSize(preferredSize);
        }

        protected override bool ProcessCmdKey(ref Message message, Keys keyData)
        {
            if (keyData != Keys.Escape) return base.ProcessCmdKey(ref message, keyData);
            HidePanel();
            return true;
        }

        private void EditSettings()
        {
            if (editing || connecting) return;
            if (slideTimer.Enabled) FinishSlide();
            editing = true;
            hotkeys.Suspend();
            bool manage = false;
            try
            {
                using (var dialog = new SetupWindow(settings, purifier.Selected, ApplySettings))
                {
                    dialog.Icon = Icon;
                    setupWindow = dialog;
                    manage = dialog.ShowDialog(this) == DialogResult.Retry;
                }
            }
            finally
            {
                setupWindow = null;
                if (!exiting)
                {
                    try { hotkeys.Bind(settings); hotkeysBound = true; shortcutError = null; }
                    catch (InvalidOperationException ex) { hotkeysBound = false; shortcutError = ex.Message; Report(ex.Message, true); }
                    UpdateKeyLabels();
                }
                editing = false;
            }
            if (manage) ConnectDevices(false);
        }

        private void ApplySettings(Settings next, bool? startAtLogin)
        {
            if (busy) throw new InvalidOperationException("当前有设备请求在处理，请稍后再保存。");
            try
            {
                hotkeys.Bind(next);
                next.Save(startAtLogin);
                settings = next;
                hotkeysBound = true;
                UpdateKeyLabels();
                ApplyDevice();
            }
            catch
            {
                try { hotkeys.Bind(settings); hotkeysBound = true; }
                catch (InvalidOperationException) { hotkeysBound = false; }
                UpdateKeyLabels();
                throw;
            }
        }

        private async void Enqueue(ActionKind command, int level = 0)
        {
            if (exiting || endingSession || connecting || needsLogin || purifier.Selected == null || (command == ActionKind.Refresh && busy)) return;
            if ((command == ActionKind.Cycle || command == ActionKind.SetLevel) && activePresets.Count == 0) return;
            if (commands.Count >= 4)
            {
                Report("正在处理前面的指令，请稍候。", true);
                return;
            }
            commands.Enqueue(Tuple.Create(command, level));
            if (busy) return;
            busy = true;
            DeviceState before = state;
            while (commands.Count > 0 && !exiting && !endingSession)
            {
                var request = commands.Dequeue();
                ActionKind next = request.Item1;
                Settings activeSettings = settings;
                if (next == ActionKind.StartupPowerOn) statusLabel.Text = "正在执行开机自动开启…";
                else if (next != ActionKind.Refresh) statusLabel.Text = "正在发送指令并读回状态…";
                try
                {
                    var token = controlRequests.Token;
                    activeRequest = Task.Run(() => Execute(next, request.Item2, activeSettings, token), token);
                    var result = await activeRequest;
                    if (exiting || endingSession) break;
                    state = result;
                    fresh = true;
                    failures = 0;
                    timer.Interval = 2000;
                    Render();
                    if (next == ActionKind.Cycle || next == ActionKind.SetLevel
                        || (next == ActionKind.Refresh && before != null && state.On && before.On
                        && (before.Mode != state.Mode || (state.IsLevelMode && before.Level != state.Level))))
                        overlay.Display(StateTitle(compactLevel: true));
                    else if (next == ActionKind.Power)
                        overlay.Display(state.On ? "已开机" : "已关机");
                    before = state;
                    statusLabel.Text = "已同步 " + state.Updated.ToString("HH:mm:ss") + " · 每 2 秒读取米家云端"
                        + (hotkeysBound ? "" : "\n" + shortcutError);
                }
                catch (Exception ex)
                {
                    if (exiting || endingSession) break;
                    if (ex is LoginRequiredException)
                    {
                        if (next == ActionKind.StartupPowerOn) startupPending = true;
                        needsLogin = true;
                        state = null;
                        commands.Clear();
                        ApplyDevice();
                        if (!connecting) BeginInvoke((Action)(() => ConnectDevices(true)));
                        break;
                    }
                    fresh = false;
                    failures = Math.Min(4, failures + 1);
                    timer.Interval = failures == 1 ? 2000 : 2500 * failures;
                    if (next != ActionKind.StartupPowerOn) commands.Clear();
                    Render();
                    string reason = ex is InvalidOperationException ? ex.Message : "无法读取本机缓存或米家云端数据。";
                    if (next == ActionKind.StartupPowerOn) reason = "开机自动开启失败。 " + reason;
                    statusLabel.Text = reason + (state == null ? "" : " 上次同步 " + state.Updated.ToString("HH:mm:ss"));
                    if (next != ActionKind.Refresh) Report(reason, true);
                }
            }
            busy = false;
        }

        private DeviceState Execute(ActionKind action, int level, Settings activeSettings, CancellationToken cancellation)
        {
            if (action == ActionKind.Power) return purifier.Toggle(cancellation);
            if (action == ActionKind.StartupPowerOn)
                return purifier.PowerOn(activeSettings.AppliesTo(purifier.Selected) ? activeSettings.StartupPresetLevel : null, cancellation);
            var current = purifier.Read(cancellation);
            if (action == ActionKind.Refresh) return current;
            return purifier.SetPreset(current, action == ActionKind.Cycle ? Settings.Next(activePresets, current).Level : level, cancellation);
        }

        private string StateTitle(bool compactLevel = false)
        {
            if (state == null) return "等待同步";
            if (!state.On) return "已关机";
            var preset = Settings.Active(activePresets, state);
            if (preset != null) return preset.Title;
            if (!state.IsLevelMode) return String.IsNullOrEmpty(state.ModeName) ? "已开机" : state.ModeName + "模式";
            if (purifier.Selected == null || state.Level < 0) return "已开机";
            return compactLevel ? purifier.Selected.LevelNumber(state.Level) : purifier.Selected.LevelText(state.Level);
        }

        private string FormatLevel(int level)
        {
            return purifier.Selected == null ? "" : purifier.Selected.LevelText(level);
        }

        private void Render()
        {
            string title = StateTitle();
            var preset = Settings.Active(activePresets, state);
            string icon = "?";
            if (state == null)
            {
                powerLabel.Text = needsLogin ? "待登入" : "状态待同步";
                powerLabel.Positive = false;
                detailLabel.Text = "";
            }
            else
            {
                powerLabel.Text = (state.On ? "● 已开机" : "○ 已关机") + (fresh ? "" : " · 待同步");
                powerLabel.Positive = fresh && state.On;
                detailLabel.Text = state.On && !String.IsNullOrEmpty(state.ModeName) ? state.ModeName + "模式" : "";
                icon = !state.On ? "⏻" : preset != null ? preset.Emoji : state.ModeName == "自动" ? "Ⓐ" : state.ModeName == "睡眠" ? "☾" : "🌀";
                if (!fresh) icon = "?";
            }
            powerLabel.ApplyTheme(Theme);
            var device = purifier.Selected;
            levelCaption.Text = device != null && device.LevelCount == 0 ? "此设备仅支持电源控制"
                : state == null || (state.On && state.IsLevelMode) ? "当前档位" : "保存的档位";
            currentLevel.Text = state == null || state.Level < 0 || device == null ? "—" : device.LevelNumber(state.Level);
            levelRange.Text = state == null || device == null ? "" : device.LevelLabel(state.Level);
            if (!draggingSlider && !sliderCommit.Enabled && !commands.Any(c => c.Item1 == ActionKind.SetLevel))
            {
                updatingSlider = true;
                levelSlider.Value = state == null ? 0 : Math.Max(levelSlider.Minimum, Math.Min(levelSlider.Maximum, state.Level));
                updatingSlider = false;
                targetLevel.Text = "";
            }
            HighlightPreset();
            UpdateIcon(icon);
            string tooltip = "净化器 · " + title + (fresh ? "" : " · 待同步");
            if (tooltip.Length > 62) tooltip = tooltip.Substring(0, 61).TrimEndHighSurrogate() + "…";
            tray.Text = tooltip;
            trayPower.Text = (state != null && fresh ? (state.On ? "关机" : "开机") : "切换电源")
                + (hotkeysBound ? "  " + settings.Power : "");
        }

        private void UpdateIcon(string glyph)
        {
            if (iconText == glyph) return;
            var next = EmojiIcon.Create(glyph);
            tray.Icon = next;
            if (trayIcon != null) trayIcon.Dispose();
            trayIcon = next;
            iconText = glyph;
        }

        private void Report(string message, bool notify)
        {
            statusLabel.Text = message;
            if (notify && tray.Visible) tray.ShowBalloonTip(2500, "净化器", message, ToolTipIcon.Warning);
        }

        protected override void WndProc(ref Message message)
        {
            const int queryEndSession = 0x0011, endSession = 0x0016;
            if (message.Msg == queryEndSession)
            {
                shutdownQueryUtc = DateTime.UtcNow;
                message.Result = new IntPtr(1);
                return;
            }
            if (message.Msg == endSession)
            {
                if (message.WParam == IntPtr.Zero) shutdownQueryUtc = default(DateTime);
                else if (!exiting && !endingSession)
                {
                    endingSession = true;
                    commands.Clear();
                    if (settings != null && settings.PowerOffAtShutdown && purifier.Selected != null && purifier.HasSession)
                        PowerOffForShutdown(unchecked((uint)message.LParam.ToInt64()));
                    Cleanup();
                }
            }
            base.WndProc(ref message);
        }

        private void PowerOffForShutdown(uint flags)
        {
            var pending = activeRequest;
            var requestedAt = shutdownQueryUtc == default(DateTime) ? DateTime.UtcNow : shutdownQueryUtc;
            using (var budget = new CancellationTokenSource(3800))
            {
                var deadline = budget.Token;
                var close = Task.Run(() => {
                    if (!ShutdownRequest.IsSystemShutdown(flags, requestedAt)) return null;
                    controlRequests.Cancel();
                    if (pending != null && !pending.IsCompleted)
                    {
                        try { pending.Wait(250); }
                        catch (AggregateException) { }
                    }
                    try
                    {
                        purifier.PowerOff(deadline);
                        return "米家云端已接受关机指令";
                    }
                    catch (LoginRequiredException) { return "米家登录已失效"; }
                    catch (OperationCanceledException) { return "等待米家云端超时"; }
                    catch (Exception) { return "米家云端未确认关机指令"; }
                });
                try
                {
                    ShutdownRequest.Record(close.Wait(4000) ? close.Result : "等待米家云端超时");
                }
                catch (AggregateException) { ShutdownRequest.Record("关机指令处理失败"); }
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (!exiting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                HidePanel();
            }
            else if (!exiting) Cleanup();
        }

        internal void Exit()
        {
            Cleanup();
            Application.ExitThread();
        }

        private void Cleanup()
        {
            if (exiting) return;
            exiting = true;
            controlRequests.Cancel();
            if (activeRequest == null || activeRequest.IsCompleted) controlRequests.Dispose();
            else activeRequest.ContinueWith(_ => controlRequests.Dispose(), TaskScheduler.Default);
            timer.Dispose();
            slideTimer.Dispose();
            sliderCommit.Dispose();
            presetHints.Dispose();
            hotkeys.Dispose();
            tray.Visible = false;
            tray.ContextMenuStrip.Dispose();
            tray.Dispose();
            if (trayIcon != null) trayIcon.Dispose();
            overlay.Dispose();
            purifier.Dispose();
        }

    }

    internal sealed class Overlay : Form
    {
        [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr window);
        private readonly Label label;
        private readonly Timer hide;
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get
            {
                var parameters = base.CreateParams;
                parameters.ExStyle |= 0x08000000 | 0x00000020 | 0x00000080;
                return parameters;
            }
        }

        internal Overlay()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            ShowInTaskbar = false;
            BackColor = Color.FromArgb(16, 22, 29);
            Opacity = 0.88;
            label = new Label { ForeColor = Color.White, TextAlign = ContentAlignment.MiddleCenter,
                UseMnemonic = false, AutoEllipsis = true, Font = new Font("Microsoft YaHei UI", 19f, FontStyle.Bold), Dock = DockStyle.Fill };
            Controls.Add(label);
            hide = new Timer { Interval = 1650 };
            hide.Tick += (s, e) => { hide.Stop(); Hide(); };
        }

        internal void Display(string title)
        {
            hide.Stop();
            label.Text = title;
            var screen = Screen.FromPoint(Cursor.Position).WorkingArea;
            var center = new Point(screen.Left + screen.Width / 2, screen.Top + (int)(screen.Height * .78));
            if (!screen.Contains(Location)) Location = center;
            double scale = Math.Max(96u, GetDpiForWindow(Handle)) / 96.0;
            Size textSize;
            using (var surface = CreateGraphics())
                textSize = TextRenderer.MeasureText(surface, title, label.Font, Size.Empty, TextFormatFlags.SingleLine);
            int width = Math.Min(screen.Width - (int)(40 * scale), Math.Max((int)(220 * scale), textSize.Width + (int)(62 * scale)));
            int height = Math.Max((int)(66 * scale), textSize.Height + (int)(25 * scale));
            Bounds = new Rectangle(screen.Left + (screen.Width - width) / 2,
                screen.Top + (int)(screen.Height * .78) - height / 2, width, height);
            using (var shape = new GraphicsPath())
            {
                int arc = (int)(26 * scale);
                shape.AddArc(0, 0, arc, arc, 180, 90);
                shape.AddArc(width - arc, 0, arc, arc, 270, 90);
                shape.AddArc(width - arc, height - arc, arc, arc, 0, 90);
                shape.AddArc(0, height - arc, arc, arc, 90, 90);
                shape.CloseFigure();
                var old = Region;
                Region = new Region(shape);
                if (old != null) old.Dispose();
            }
            Show();
            hide.Start();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) hide.Dispose();
            base.Dispose(disposing);
        }
    }
}
