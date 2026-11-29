using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace PurifierControl
{
    internal sealed class PresetList : TableLayoutPanel
    {
        private const int RowHeight = 72;
        private readonly DeviceProfile device;
        private readonly FluentButton add;
        private readonly TableLayoutPanel rows;
        private readonly List<PresetCard> cards = new List<PresetCard>();
        private FluentTheme theme;
        internal event EventHandler Changed;
        internal event Action<Control> Reveal;
        internal List<Preset> Values { get { return cards.Select(card => card.Preset).ToList(); } }

        internal PresetList(DeviceProfile device, IEnumerable<Preset> presets)
        {
            this.device = device;
            Dock = DockStyle.Fill;
            AutoSize = true;
            ColumnCount = 1;
            ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Margin = new Padding(0, 14, 0, 0);
            var header = new TableLayoutPanel { ColumnCount = 2, Dock = DockStyle.Fill, AutoSize = true, Margin = new Padding(0, 0, 0, 8) };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.Controls.Add(new FluentLabel("风机预设", 12, true) { Anchor = AnchorStyles.Left, Margin = new Padding(0) });
            Controls.Add(header);
            if (device.LevelCount == 0)
            {
                Controls.Add(new FluentLabel("此型号提供电源控制，暂无可用的风机档位。", 9) { Secondary = true });
                return;
            }
            add = DialogActions.Button("添加预设", false, (s, e) => Edit(null));
            header.Controls.Add(add, 1, 0);
            rows = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0) };
            rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Controls.Add(rows);
            foreach (var preset in presets)
                Append(new Preset { Name = preset.Name, Emoji = preset.Emoji, Level = preset.Level });
            add.Enabled = cards.Count < Math.Min(15, device.LevelCount);
        }

        internal void ApplyTheme(FluentTheme palette)
        {
            theme = palette;
            SetRowHeights();
            foreach (var card in cards) card.ApplyTheme(palette);
        }

        protected override void OnDpiChangedAfterParent(EventArgs e)
        {
            base.OnDpiChangedAfterParent(e);
            SetRowHeights();
        }

        private void SetRowHeights()
        {
            if (rows == null) return;
            rows.SuspendLayout();
            foreach (RowStyle row in rows.RowStyles) row.Height = LogicalToDeviceUnits(RowHeight);
            rows.ResumeLayout(true);
        }

        private PresetCard Append(Preset preset)
        {
            var card = new PresetCard(this, preset);
            if (IsHandleCreated && DeviceDpi != 96)
            {
                float scale = DeviceDpi / 96f;
                card.View.Scale(new SizeF(scale, scale));
            }
            if (theme != null) card.ApplyTheme(theme);
            rows.RowCount = cards.Count + 1;
            rows.RowStyles.Add(new RowStyle(SizeType.Absolute, LogicalToDeviceUnits(RowHeight)));
            card.View.TabIndex = cards.Count;
            rows.Controls.Add(card.View, 0, cards.Count);
            cards.Add(card);
            return card;
        }

        private void Edit(PresetCard card)
        {
            var taken = new HashSet<int>(cards.Where(item => item != card).Select(item => item.Preset.Level));
            var levels = Enumerable.Range(0, device.LevelCount).Where(level => !taken.Contains(level)).ToList();
            string defaultName = "";
            if (card == null)
            {
                if (!add.Enabled || levels.Count == 0) return;
                int number = cards.Count + 1;
                do { defaultName = "预设 " + number++; }
                while (cards.Exists(item => item.Preset.Name == defaultName));
            }
            var initial = card == null ? new Preset { Name = defaultName, Emoji = "🌀", Level = levels[0] } : card.Preset;
            using (var dialog = new PresetDialog(device, initial, levels, card == null))
            {
                var owner = FindForm();
                dialog.Icon = owner.Icon;
                if (dialog.ShowDialog(owner) != DialogResult.OK) return;
                var result = dialog.Value;
                if (card == null) card = Append(result);
                else
                {
                    card.Preset.Name = result.Name;
                    card.Preset.Emoji = result.Emoji;
                    card.Preset.Level = result.Level;
                    card.UpdateText();
                }
            }
            NotifyChange();
            card.FocusEditor();
            if (Reveal != null) Reveal(card.View);
        }

        private void MovePreset(PresetCard card, int offset)
        {
            int index = cards.IndexOf(card), next = index + offset;
            if (index < 0 || next < 0 || next >= cards.Count) return;
            var other = cards[next];
            cards[index] = other;
            cards[next] = card;
            rows.SuspendLayout();
            rows.SetRow(card.View, next);
            rows.SetRow(other.View, index);
            card.View.TabIndex = next;
            other.View.TabIndex = index;
            rows.ResumeLayout(true);
            NotifyChange();
            if (Reveal != null) Reveal(card.View);
        }

        private void Remove(PresetCard card)
        {
            if (cards.Count <= Math.Min(3, device.LevelCount)) return;
            int index = cards.IndexOf(card);
            if (index < 0) return;
            rows.SuspendLayout();
            cards.RemoveAt(index);
            rows.Controls.Remove(card.View);
            for (int i = index; i < cards.Count; i++)
            {
                rows.SetRow(cards[i].View, i);
                cards[i].View.TabIndex = i;
            }
            rows.RowCount = cards.Count;
            rows.RowStyles.RemoveAt(cards.Count);
            rows.ResumeLayout(true);
            card.View.Dispose();
            NotifyChange();
            cards[Math.Min(index, cards.Count - 1)].FocusEditor();
        }

        private void NotifyChange()
        {
            add.Enabled = cards.Count < Math.Min(15, device.LevelCount);
            if (Changed != null) Changed(this, EventArgs.Empty);
        }

        private sealed class PresetCard
        {
            internal readonly FluentSurface View;
            internal readonly Preset Preset;
            private readonly PresetGlyph icon;
            private readonly FluentLabel name, level;
            private readonly FluentButton edit, more;
            private readonly ContextMenuStrip menu;
            private readonly ToolStripMenuItem up, down, remove;
            private readonly PresetList list;

            internal PresetCard(PresetList list, Preset preset)
            {
                this.list = list;
                Preset = preset;
                View = new FluentSurface { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 8),
                    Padding = new Padding(12, 0, 10, 0), AccessibleRole = AccessibleRole.Grouping };
                var content = new TableLayoutPanel { ColumnCount = 4, RowCount = 1, Dock = DockStyle.Fill, Margin = new Padding(0) };
                content.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 40));
                content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                content.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                content.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                View.Controls.Add(content);
                icon = new PresetGlyph { Size = new Size(29, 29), Anchor = AnchorStyles.Left, Margin = new Padding(0) };
                content.Controls.Add(icon, 0, 0);
                var labels = new TableLayoutPanel { ColumnCount = 1, RowCount = 2, AutoSize = true,
                    Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(0, 0, 8, 0) };
                labels.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                name = Caption(10, true);
                level = Caption(9, false);
                level.Secondary = true;
                labels.Controls.Add(name);
                labels.Controls.Add(level);
                content.Controls.Add(labels, 1, 0);
                edit = DialogActions.Button("编辑", false, (s, e) => list.Edit(this));
                edit.Anchor = AnchorStyles.None;
                content.Controls.Add(edit, 2, 0);
                more = new FluentButton { Text = "更多", Size = new Size(55, 33), Anchor = AnchorStyles.None, Margin = new Padding(6, 0, 0, 0) };
                content.Controls.Add(more, 3, 0);
                menu = new ContextMenuStrip { ShowImageMargin = false };
                up = (ToolStripMenuItem)menu.Items.Add("上移", null, (s, e) => list.MovePreset(this, -1));
                down = (ToolStripMenuItem)menu.Items.Add("下移", null, (s, e) => list.MovePreset(this, 1));
                remove = (ToolStripMenuItem)menu.Items.Add("删除", null, (s, e) => View.BeginInvoke(new Action(() => list.Remove(this))));
                more.Click += (s, e) => OpenMenu();
                more.Disposed += (s, e) => menu.Dispose();
                UpdateText();
            }

            private static FluentLabel Caption(float size, bool strong)
            {
                var label = new FluentLabel("", size, strong) { Dock = DockStyle.Fill, AutoSize = false, AutoEllipsis = true,
                    UseCompatibleTextRendering = false, Margin = new Padding(0, 1, 0, 1) };
                label.Height = label.Font.Height + 2;
                return label;
            }

            internal void UpdateText()
            {
                name.Text = Preset.Name;
                level.Text = list.device.LevelText(Preset.Level);
                icon.SetGlyph(Preset.Emoji);
                View.AccessibleName = Preset.Name + "，" + level.Text;
                edit.AccessibleName = "编辑 " + Preset.Name;
                more.AccessibleName = Preset.Name + " 的更多操作";
            }

            internal void FocusEditor() { edit.Focus(); }

            private void OpenMenu()
            {
                int index = list.cards.IndexOf(this);
                up.Enabled = index > 0;
                down.Enabled = index < list.cards.Count - 1;
                remove.Enabled = list.cards.Count > Math.Min(3, list.device.LevelCount);
                menu.Show(more, new Point(more.Width, more.Height + 2), ToolStripDropDownDirection.BelowLeft);
            }

            internal void ApplyTheme(FluentTheme palette)
            {
                View.Palette = palette;
                name.ApplyTheme(palette);
                level.ApplyTheme(palette);
                edit.ApplyTheme(palette);
                more.ApplyTheme(palette);
                menu.Renderer = palette.HighContrast ? (ToolStripRenderer)new ToolStripSystemRenderer()
                    : new ToolStripProfessionalRenderer(new PresetMenuColors(palette)) { RoundedEdges = false };
                foreach (ToolStripItem item in menu.Items) item.ForeColor = palette.Text;
                View.Invalidate();
            }
        }

        private sealed class PresetMenuColors : ProfessionalColorTable
        {
            private readonly FluentTheme palette;
            internal PresetMenuColors(FluentTheme palette) { this.palette = palette; }
            public override Color ToolStripDropDownBackground { get { return palette.Surface; } }
            public override Color MenuItemSelected { get { return palette.Hover; } }
            public override Color MenuItemBorder { get { return palette.Stroke; } }
            public override Color MenuBorder { get { return palette.Stroke; } }
        }
    }

    internal sealed class PresetDialog : MicaWindow
    {
        protected override bool ExtendBackdrop { get { return false; } }
        private readonly TextBox name, emoji;
        private readonly FluentCombo levels;
        private readonly FluentLabel status;
        private readonly List<int> available;
        internal Preset Value { get; private set; }

        internal PresetDialog(DeviceProfile device, Preset initial, List<int> available, bool adding)
        {
            SuspendLayout();
            this.available = available;
            Text = adding ? "添加预设" : "编辑预设";
            Font = new Font("Microsoft YaHei UI", 10);
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(410, 255);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            ShowInTaskbar = false;
            MinimizeBox = MaximizeBox = false;
            var layout = new TableLayoutPanel { ColumnCount = 2, RowCount = 5, Dock = DockStyle.Fill, Padding = new Padding(18, 15, 18, 12) };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 78));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (int i = 0; i < 3; i++) layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f / 3));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 29));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(layout);
            name = new TextBox { Text = initial.Name, MaxLength = 32, Dock = DockStyle.Fill, AccessibleName = "预设名称" };
            AddField(layout, 0, "名称", name);

            var emojiRow = new TableLayoutPanel { ColumnCount = 2, Dock = DockStyle.Fill, AutoSize = true, Margin = new Padding(0) };
            emojiRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            emojiRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 40));
            emoji = new TextBox { Text = initial.Emoji, MaxLength = 24, Dock = DockStyle.Fill, AccessibleName = "托盘 emoji",
                Font = new Font("Segoe UI Emoji", 12) };
            var preview = new PresetGlyph { Size = new Size(26, 26), Anchor = AnchorStyles.None };
            preview.SetGlyph(emoji.Text);
            emoji.TextChanged += (s, e) => preview.SetGlyph(emoji.Text);
            emojiRow.Controls.Add(emoji);
            emojiRow.Controls.Add(preview, 1, 0);
            AddField(layout, 1, "Emoji", emojiRow);

            levels = new FluentCombo { Dock = DockStyle.Fill, DropDownHeight = 210, AccessibleName = "风机档位" };
            levels.Items.AddRange(available.Select(device.LevelText).ToArray());
            levels.SelectedIndex = available.IndexOf(initial.Level);
            AddField(layout, 2, "档位", levels);
            status = new FluentLabel("", 9) { Secondary = true, AutoSize = false, Dock = DockStyle.Fill, Margin = new Padding(0) };
            layout.Controls.Add(status, 0, 3);
            layout.SetColumnSpan(status, 2);
            var actions = DialogActions.Row();
            var commit = DialogActions.Button(adding ? "添加" : "确定", true, (s, e) => Commit());
            var cancel = DialogActions.Button("取消", false, (s, e) => Close());
            cancel.DialogResult = DialogResult.Cancel;
            actions.Controls.Add(commit);
            actions.Controls.Add(cancel);
            layout.Controls.Add(actions, 0, 4);
            layout.SetColumnSpan(actions, 2);
            AcceptButton = commit;
            CancelButton = cancel;
            Shown += (s, e) => {
                levels.DropDownHeight = levels.ItemHeight * Math.Min(available.Count, 15) + 4;
                RefreshTheme();
                name.SelectAll();
                name.Focus();
            };
            ResumeLayout(true);
        }

        private static void AddField(TableLayoutPanel layout, int row, string caption, Control field)
        {
            layout.Controls.Add(new FluentLabel(caption) { Anchor = AnchorStyles.Left, Margin = new Padding(0) }, 0, row);
            field.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            layout.Controls.Add(field, 1, row);
        }

        private void Commit()
        {
            string title = name.Text.Trim(), glyph = emoji.Text.Trim().TrimEndHighSurrogate();
            if (title.Length == 0 || glyph.Length == 0 || levels.SelectedIndex < 0)
            {
                status.Text = "请输入名称和 Emoji，并选择一个档位。";
                return;
            }
            Value = new Preset { Name = title, Emoji = glyph, Level = available[levels.SelectedIndex] };
            DialogResult = DialogResult.OK;
        }
    }

    internal sealed class PresetGlyph : PictureBox
    {
        private string glyph;
        internal PresetGlyph() { SizeMode = PictureBoxSizeMode.Zoom; BackColor = Color.Transparent; TabStop = false; }
        internal void SetGlyph(string text)
        {
            string value = text.Trim().TrimEndHighSurrogate();
            if (glyph == value) return;
            glyph = value;
            var old = Image;
            Image = null;
            if (old != null) old.Dispose();
            if (value.Length > 0)
                using (var icon = EmojiIcon.Create(value)) Image = icon.ToBitmap();
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing && Image != null) { Image.Dispose(); Image = null; }
            base.Dispose(disposing);
        }
    }
}
