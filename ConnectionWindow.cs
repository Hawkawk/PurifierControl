using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PurifierControl
{
    using Map = Dictionary<string, object>;

    internal sealed class LoginWindow : MicaWindow
    {
        protected override bool ExtendBackdrop { get { return false; } }
        private readonly FluentCombo region;
        private readonly FluentLabel status;
        private readonly PictureBox qr;
        private readonly FluentButton refresh;
        private CancellationTokenSource request;
        internal Map Session { get; private set; }

        internal LoginWindow(string selectedRegion, bool expired)
        {
            SuspendLayout();
            Text = "米家扫码登录";
            Font = new Font("Microsoft YaHei UI", 10);
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = true;
            ClientSize = new Size(390, 510);
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(19, 16, 19, 13) };
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(layout);
            layout.Controls.Add(new FluentLabel(expired ? "登录已失效，请重新扫码" : "使用米家 App 扫码登录", 13, true) { Margin = new Padding(0, 0, 0, 10) });
            var bar = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0) };
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bar.Controls.Add(new FluentLabel("米家地区") { Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 12, 0) });
            region = new FluentCombo { AccessibleName = "米家地区", Dock = DockStyle.Fill, DropDownHeight = 230 };
            region.Items.AddRange(MiAccount.RegionNames);
            region.SelectedIndex = Math.Max(0, Array.IndexOf(MiAccount.Regions, selectedRegion));
            bar.Controls.Add(region);
            layout.Controls.Add(bar);
            qr = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, TabStop = false,
                AccessibleName = "小米账号登入二维码", BackColor = Color.White, Margin = new Padding(0, 8, 0, 8) };
            layout.Controls.Add(qr);
            status = new FluentLabel("正在向小米获取二维码…", 9) { Secondary = true, Dock = DockStyle.Fill, AutoSize = false,
                Height = 48, TextAlign = ContentAlignment.MiddleCenter, Margin = new Padding(0) };
            layout.Controls.Add(status);
            var actions = DialogActions.Row();
            refresh = DialogActions.Button("刷新二维码", true, (s, e) => Generate());
            actions.Controls.Add(refresh);
            var cancel = DialogActions.Button("取消", false, (s, e) => Close());
            cancel.DialogResult = DialogResult.Cancel;
            actions.Controls.Add(cancel);
            CancelButton = cancel;
            layout.Controls.Add(actions);
            region.SelectionChangeCommitted += (s, e) => Generate();
            Shown += (s, e) => { RefreshTheme(); Generate(); };
            ResumeLayout(true);
        }

        private async void Generate()
        {
            if (request != null) request.Cancel();
            var current = new CancellationTokenSource();
            request = current;
            refresh.Enabled = false;
            SetImage(null);
            status.Text = "正在向小米获取二维码…";
            try
            {
                using (var client = new MiQrSession(MiAccount.Regions[region.SelectedIndex]))
                {
                    byte[] image = await client.Start(current.Token);
                    if (!IsCurrent(current)) return;
                    using (var bytes = new MemoryStream(image))
                    using (var bitmap = Image.FromStream(bytes)) SetImage(new Bitmap(bitmap));
                    refresh.Enabled = true;
                    status.Text = "用手机米家扫码，并在手机上确认登录。";
                    var progress = new Progress<string>(message => { if (IsCurrent(current)) status.Text = message; });
                    var session = await client.Finish(current.Token, progress);
                    if (!IsCurrent(current)) return;
                    Session = session;
                    SetImage(null);
                    DialogResult = DialogResult.OK;
                }
            }
            catch (Exception ex)
            {
                if (IsCurrent(current))
                {
                    status.Text = ex is OperationCanceledException || ex is HttpRequestException
                        ? "连接小米账号服务失败，请刷新二维码。"
                        : ex is InvalidOperationException ? ex.Message : "扫码登入未完成，请刷新后重试。";
                }
            }
            finally
            {
                if (ReferenceEquals(request, current))
                {
                    request = null;
                    if (!IsDisposed) refresh.Enabled = true;
                }
                current.Dispose();
            }
        }

        private bool IsCurrent(CancellationTokenSource current)
        {
            return !IsDisposed && !Disposing && ReferenceEquals(request, current) && !current.IsCancellationRequested;
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            var area = Screen.FromHandle(Handle).WorkingArea;
            if (Height > area.Height - 16) Height = area.Height - 16;
        }

        private void SetImage(Image image)
        {
            var previous = qr.Image;
            qr.Image = image;
            if (previous != null) previous.Dispose();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (request != null) request.Cancel();
            SetImage(null);
            base.OnFormClosed(e);
        }
    }

    internal sealed class DeviceChoice
    {
        internal readonly DeviceProfile Device;
        internal DeviceChoice(DeviceProfile device) { Device = device; }
        public override string ToString()
        {
            return Device.Name + (String.IsNullOrWhiteSpace(Device.Home) ? "" : " · " + Device.Home)
                + (Device.Controllable ? "" : "（无公开开关规格）");
        }
    }

    internal sealed class DeviceWindow : MicaWindow
    {
        protected override bool ExtendBackdrop { get { return false; } }
        private readonly Purifier purifier;
        private readonly bool automaticallyChoose;
        private readonly FluentLabel status;
        private readonly FluentCombo devices;
        private readonly FluentButton apply, refresh;
        private CancellationTokenSource loading;
        private DialogResult closeAfterLoad;
        internal DeviceProfile Selection { get; private set; }
        internal bool SessionExpired { get; private set; }

        internal DeviceWindow(Purifier purifier, bool automaticallyChoose)
        {
            SuspendLayout();
            this.purifier = purifier;
            this.automaticallyChoose = automaticallyChoose;
            Text = "选择空气净化器";
            Font = new Font("Microsoft YaHei UI", 10);
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ClientSize = new Size(485, 226);
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(18, 16, 18, 12) };
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(layout);
            layout.Controls.Add(new FluentLabel("当前控制设备", 13, true) { Margin = new Padding(0, 0, 0, 13) });
            devices = new FluentCombo { Dock = DockStyle.Fill, AccessibleName = "空气净化器", DropDownHeight = 250, Margin = new Padding(0) };
            layout.Controls.Add(devices);
            status = new FluentLabel("正在读取账号里的空气净化器…", 9) { Secondary = true, AutoSize = false, Dock = DockStyle.Fill,
                Margin = new Padding(0, 9, 0, 0) };
            layout.Controls.Add(status);
            var actions = DialogActions.Row();
            apply = DialogActions.Button("使用", true, (s, e) => {
                var choice = devices.SelectedItem as DeviceChoice;
                if (choice == null || !choice.Device.Controllable) return;
                Selection = choice.Device;
                DialogResult = DialogResult.OK;
            });
            apply.Enabled = false;
            refresh = DialogActions.Button("刷新", false, (s, e) => LoadDevices());
            var account = DialogActions.Button("切换账号", false, (s, e) => FinishDialog(DialogResult.Retry));
            var cancel = DialogActions.Button("取消", false, (s, e) => FinishDialog(DialogResult.Cancel));
            CancelButton = cancel;
            actions.Controls.Add(apply);
            actions.Controls.Add(cancel);
            actions.Controls.Add(refresh);
            actions.Controls.Add(account);
            layout.Controls.Add(actions);
            devices.SelectedIndexChanged += (s, e) => UpdateSelection();
            Shown += (s, e) => { RefreshTheme(); LoadDevices(); };
            ResumeLayout(true);
        }

        private async void LoadDevices()
        {
            if (loading != null) return;
            var current = new CancellationTokenSource();
            loading = current;
            apply.Enabled = refresh.Enabled = devices.Enabled = false;
            status.Text = "正在读取账号里的空气净化器…";
            try
            {
                var result = await Task.Run(() => purifier.Discover(current.Token));
                if (IsDisposed || current.IsCancellationRequested) return;
                var compatible = result.Where(d => d.Controllable).ToList();
                if (automaticallyChoose && compatible.Count == 1)
                {
                    Selection = compatible[0];
                    closeAfterLoad = DialogResult.OK;
                    return;
                }
                devices.Items.Clear();
                devices.Items.AddRange(result.Select(d => new DeviceChoice(d)).ToArray());
                int index = purifier.Selected == null ? -1 : result.FindIndex(d => d.Id == purifier.Selected.Id && d.Controllable);
                if (index < 0) index = result.FindIndex(d => d.Controllable);
                devices.SelectedIndex = index >= 0 ? index : result.Count > 0 ? 0 : -1;
            }
            catch (LoginRequiredException)
            {
                SessionExpired = true;
                if (!IsDisposed && closeAfterLoad == DialogResult.None) closeAfterLoad = DialogResult.Retry;
            }
            catch (Exception ex)
            {
                if (!IsDisposed && !current.IsCancellationRequested)
                    status.Text = ex is InvalidOperationException ? ex.Message : "读取设备失败，请刷新列表。";
            }
            finally
            {
                loading = null;
                current.Dispose();
                if (!IsDisposed)
                {
                    if (closeAfterLoad != DialogResult.None) DialogResult = closeAfterLoad;
                    else { refresh.Enabled = true; devices.Enabled = devices.Items.Count > 0; }
                }
            }
            if (!IsDisposed && devices.Enabled) UpdateSelection();
            if (!IsDisposed && devices.Items.Count == 0 && status.Text == "正在读取账号里的空气净化器…")
                status.Text = "该地区未发现空气净化器。请确认和手机米家选择的是同一地区。";
        }

        private void UpdateSelection()
        {
            var entry = devices.SelectedItem as DeviceChoice;
            apply.Enabled = entry != null && entry.Device.Controllable;
            if (entry == null) return;
            var device = entry.Device;
            status.Text = device.Model + (device.Online ? " · 在线" : " · 离线")
                + (device.Controllable && device.LevelCount == 0 ? " · 支持电源控制" : "");
        }

        private void FinishDialog(DialogResult result)
        {
            if (loading == null) DialogResult = result;
            else
            {
                closeAfterLoad = result;
                loading.Cancel();
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (loading != null && e.CloseReason == CloseReason.UserClosing)
            {
                FinishDialog(DialogResult.Cancel);
                e.Cancel = true;
                return;
            }
            base.OnFormClosing(e);
        }
    }

    internal static class DialogActions
    {
        internal static FlowLayoutPanel Row()
        {
            return new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, AutoSize = true, Margin = new Padding(0) };
        }
        internal static FluentButton Button(string text, bool primary, EventHandler action)
        {
            var button = new FluentButton { Text = text, Primary = primary,
                Size = new Size(Math.Max(72, text.Length * 18 + 36), 33), Margin = new Padding(6, 0, 0, 0) };
            button.Click += action;
            return button;
        }
    }
}
