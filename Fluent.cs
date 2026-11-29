using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PurifierControl
{
    internal sealed class FluentTheme
    {
        private const string Personalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        internal readonly bool Dark, HighContrast, Transparency;
        internal readonly Color Canvas, Text, Secondary, Surface, Field, Stroke, Hover, Accent, OnAccent, Selected, Track, Success;

        private FluentTheme(bool dark, bool highContrast, bool transparency)
        {
            Dark = dark;
            HighContrast = highContrast;
            Transparency = transparency;
            if (highContrast)
            {
                Canvas = Surface = Field = SystemColors.Window;
                Text = Secondary = Stroke = Track = Success = SystemColors.WindowText;
                Selected = Hover = Accent = SystemColors.Highlight;
                OnAccent = SystemColors.HighlightText;
                return;
            }
            Canvas = dark ? Rgb(0x202329) : Rgb(0xEEF2F8);
            Text = dark ? Rgb(0xF4F4F5) : Rgb(0x1B1D22);
            Secondary = dark ? Rgb(0xC3C5CA) : Rgb(0x535961);
            Surface = dark ? Rgb(0x2B2D32) : Rgb(0xF6F8FC);
            Field = dark ? Rgb(0x33353B) : Rgb(0xFFFFFF);
            Stroke = dark ? Rgb(0x50535C) : Rgb(0xC8D0DC);
            Hover = dark ? Rgb(0x3C4048) : Rgb(0xE9EFF8);
            Accent = dark ? Rgb(0x79C0FF) : Rgb(0x0067C0);
            OnAccent = dark ? Rgb(0x11283A) : Color.White;
            Selected = dark ? Rgb(0x243D53) : Rgb(0xDDEEFF);
            Track = dark ? Rgb(0x686C76) : Rgb(0xA6AEBA);
            Success = dark ? Rgb(0x78DB9B) : Rgb(0x136D3E);
        }

        private static Color Rgb(int value) { return Color.FromArgb(unchecked((int)0xFF000000) | value); }

        internal static FluentTheme Read()
        {
            bool dark = false, transparency = true;
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(Personalize))
                {
                    if (key != null)
                    {
                        dark = Equals(key.GetValue("AppsUseLightTheme"), 0);
                        transparency = !Equals(key.GetValue("EnableTransparency"), 0);
                    }
                }
            }
            catch (UnauthorizedAccessException) { }
            catch (System.Security.SecurityException) { }
#if PREVIEW_LIGHT
            dark = false;
#endif
            return new FluentTheme(dark, SystemInformation.HighContrast, transparency);
        }
    }

    internal abstract class MicaWindow : Form
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Margins { public int Left, Right, Top, Bottom; }
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
        [DllImport("dwmapi.dll")] private static extern int DwmExtendFrameIntoClientArea(IntPtr window, ref Margins margins);

        protected FluentTheme Theme { get; private set; }
        protected virtual bool ExtendBackdrop { get { return true; } }
        protected MicaWindow() { Theme = FluentTheme.Read(); }

        protected void RefreshTheme()
        {
            if (IsDisposed || !IsHandleCreated) return;
            Theme = FluentTheme.Read();
            int dark = Theme.Dark && !Theme.HighContrast ? 1 : 0;
            DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int)); // DWMWA_USE_IMMERSIVE_DARK_MODE
            int backdrop = Theme.Transparency && !Theme.HighContrast ? 2 : 1; // Mica / none
            bool mica = DwmSetWindowAttribute(Handle, 38, ref backdrop, sizeof(int)) == 0 && backdrop == 2 && ExtendBackdrop;
            var margins = mica ? new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 } : new Margins();
            mica = DwmExtendFrameIntoClientArea(Handle, ref margins) == 0 && mica;
            BackColor = mica ? Color.Black : Theme.Canvas;
            ApplyColors(this);
            OnThemeApplied();
            Invalidate(true);
        }

        private void ApplyColors(Control parent)
        {
            foreach (Control control in parent.Controls)
            {
                var label = control as FluentLabel;
                var button = control as FluentButton;
                var group = control as FluentSurface;
                var slider = control as FluentSlider;
                var toggle = control as FluentToggle;
                var field = control as TextBox;
                var combo = control as FluentCombo;
                if (label != null) label.ApplyTheme(Theme);
                if (button != null) button.ApplyTheme(Theme);
                if (group != null) group.Palette = Theme;
                if (slider != null) { slider.Palette = Theme; slider.BackColor = Theme.Surface; }
                if (toggle != null) toggle.Palette = Theme;
                if (field != null) { field.BackColor = Theme.Field; field.ForeColor = Theme.Text; }
                if (combo != null) combo.ApplyTheme(Theme);
                ApplyColors(control);
            }
        }

        protected virtual void OnThemeApplied() { }

        protected override void WndProc(ref Message message)
        {
            base.WndProc(ref message);
            const int settingChange = 0x001A, themeChange = 0x031A, dwmCompositionChange = 0x031E;
            if (message.Msg == settingChange || message.Msg == themeChange || message.Msg == dwmCompositionChange)
                RefreshTheme();
        }
    }

    internal static class FluentDrawing
    {
        internal static void Rounded(Graphics graphics, RectangleF bounds, float radius, Color fill, Color stroke)
        {
            if (bounds.Width <= 1 || bounds.Height <= 1) return;
            float d = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
            using (var path = new GraphicsPath())
            using (var brush = new SolidBrush(fill))
            using (var pen = new Pen(stroke))
            {
                path.AddArc(bounds.Left, bounds.Top, d, d, 180, 90);
                path.AddArc(bounds.Right - d, bounds.Top, d, d, 270, 90);
                path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
                path.AddArc(bounds.Left, bounds.Bottom - d, d, d, 90, 90);
                path.CloseFigure();
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.FillPath(brush, path);
                if (stroke.A != 0) graphics.DrawPath(pen, path);
            }
        }

        internal static void Text(Graphics graphics, string text, Font font, Rectangle bounds, Color ink, bool center = false)
        {
            if (bounds.Width <= 0 || bounds.Height <= 0) return;
            using (var brush = new SolidBrush(ink))
            using (var format = new StringFormat { Alignment = center ? StringAlignment.Center : StringAlignment.Near,
                LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter,
                FormatFlags = StringFormatFlags.NoWrap })
            {
                graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                graphics.DrawString(text, font, brush, bounds, format);
            }
        }
    }

    internal sealed class FluentLabel : Label
    {
        internal bool Secondary, Positive;
        internal void ApplyTheme(FluentTheme palette)
        {
            ForeColor = Positive ? palette.Success : Secondary ? palette.Secondary : palette.Text;
        }

        internal FluentLabel(string text, float size = 10, bool strong = false)
        {
            Text = text;
            Font = new Font("Microsoft YaHei UI", size, strong ? FontStyle.Bold : FontStyle.Regular);
            AutoSize = true;
            BackColor = Color.Transparent;
            UseMnemonic = false;
            UseCompatibleTextRendering = true;
        }
    }

    internal sealed class FluentSurface : Panel
    {
        internal FluentTheme Palette;
        internal bool Field;
        internal FluentSurface()
        {
            BackColor = Color.Transparent;
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true);
        }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            base.OnPaintBackground(e);
            if (Palette != null)
                FluentDrawing.Rounded(e.Graphics, new RectangleF(.5f, .5f, Width - 1f, Height - 1f), 8,
                    Field ? Palette.Field : Palette.Surface, Palette.Stroke);
        }
    }

    internal sealed class FluentButton : Button
    {
        private FluentTheme palette;
        private bool hovered, pressed, selected;
        internal bool Primary;
        internal bool Selected
        {
            get { return selected; }
            set { if (selected != value) { selected = value; Invalidate(); } }
        }

        internal FluentButton()
        {
            FlatStyle = FlatStyle.Flat;
            UseVisualStyleBackColor = false;
            BackColor = Color.Transparent;
            UseMnemonic = false;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        internal void ApplyTheme(FluentTheme theme)
        {
            palette = theme;
            ForeColor = theme.Text;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (palette == null) { base.OnPaint(e); return; }
            Color fill = Primary ? (hovered || pressed ? ControlPaint.Light(palette.Accent, .22f) : palette.Accent)
                : hovered || pressed ? palette.Hover : Selected ? palette.Selected : palette.Surface;
            Color ink = Primary || (palette.HighContrast && (Selected || hovered)) ? palette.OnAccent : palette.Text;
            Color border = Focused && ShowFocusCues || Selected || Primary ? palette.Accent : palette.Stroke;
            FluentDrawing.Rounded(e.Graphics, new RectangleF(.5f, .5f, Width - 1f, Height - 1f), 6, fill, border);
            int padding = 8;
            int imageWidth = Image == null ? 0 : Math.Min(Image.Width, Height - 10);
            int gap = imageWidth == 0 || Text.Length == 0 ? 0 : 5;
            if (imageWidth == 0)
                FluentDrawing.Text(e.Graphics, Text, Font, new Rectangle(padding, 0, Width - padding * 2, Height),
                    Enabled ? ink : palette.Secondary, true);
            else
            {
                int textWidth = Text.Length == 0 ? 0 : (int)Math.Ceiling(e.Graphics.MeasureString(Text, Font).Width) + 4;
                int width = Math.Min(Width - padding * 2, imageWidth + gap + textWidth);
                int left = (Width - width) / 2;
                e.Graphics.DrawImage(Image, new Rectangle(left, (Height - imageWidth) / 2, imageWidth, imageWidth));
                FluentDrawing.Text(e.Graphics, Text, Font, new Rectangle(left + imageWidth + gap, 0,
                    Math.Max(0, Width - padding - left - imageWidth - gap), Height), Enabled ? ink : palette.Secondary);
            }
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -4, -4), ink, fill);
        }

        protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hovered = pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { pressed = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    }

    internal sealed class FluentSlider : Control
    {
        internal const int TrackHeight = 44;
        private const int TrackInset = 14;
        private const float RailWidth = 7f;
        private const float ThumbDiameter = 26f;
        private const float ThumbCenterDiameter = 16f;
        internal FluentTheme Palette;
        internal int Minimum, Maximum = 14;
        private int value;
        internal int Value
        {
            get { return value; }
            set
            {
                int next = Math.Max(Minimum, Math.Min(Maximum, value));
                if (this.value == next) return;
                this.value = next;
                Invalidate();
                AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
                if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
            }
        }
        internal event EventHandler ValueChanged;

        internal FluentSlider()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.Opaque
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            Height = TrackHeight;
        }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { Focus(); Capture = true; }
            base.OnMouseDown(e);
            if (Capture && e.Button == MouseButtons.Left) SetFromPointer(e.X);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (Capture && (e.Button & MouseButtons.Left) != 0) SetFromPointer(e.X);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (Capture && e.Button == MouseButtons.Left) { SetFromPointer(e.X); Capture = false; }
            base.OnMouseUp(e);
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (Focused) Value += Math.Sign(e.Delta);
            base.OnMouseWheel(e);
        }
        private void SetFromPointer(int x)
        {
            Value = Minimum + (int)Math.Round((double)(x - TrackInset) * (Maximum - Minimum)
                / Math.Max(1, Width - 2 * TrackInset));
        }
        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Left: case Keys.Right: case Keys.Up: case Keys.Down: case Keys.Home: case Keys.End: return true;
                default: return base.IsInputKey(keyData);
            }
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            switch (e.KeyCode)
            {
                case Keys.Left: case Keys.Down: Value--; break;
                case Keys.Right: case Keys.Up: Value++; break;
                case Keys.Home: Value = Minimum; break;
                case Keys.End: Value = Maximum; break;
                default: base.OnKeyDown(e); return;
            }
            e.Handled = true;
        }
        protected override AccessibleObject CreateAccessibilityInstance() { return new SliderAccessibility(this); }
        private sealed class SliderAccessibility : ControlAccessibleObject
        {
            private readonly FluentSlider slider;
            internal SliderAccessibility(FluentSlider slider) : base(slider) { this.slider = slider; }
            public override AccessibleRole Role { get { return AccessibleRole.Slider; } }
            public override string Value
            {
                get { return slider.Value.ToString(); }
                set { int level; if (Int32.TryParse(value, out level)) slider.Value = level; }
            }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            using (var background = new SolidBrush(Palette == null ? BackColor : Palette.Surface))
                e.Graphics.FillRectangle(background, e.ClipRectangle);
            if (Palette == null) return;
            float start = TrackInset, end = Width - TrackInset;
            float x = start + (end - start) * (Value - Minimum) / Math.Max(1, Maximum - Minimum), y = Height / 2f;
            float radius = ThumbDiameter / 2;
            float centerRadius = ThumbCenterDiameter / 2;
            Color thumbRim = Palette.HighContrast ? Palette.Field : Palette.Dark ? Color.FromArgb(230, 234, 240) : Color.White;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var track = new Pen(Palette.Track, RailWidth) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (var fill = new Pen(Palette.Accent, RailWidth) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            using (var rim = new SolidBrush(thumbRim))
            using (var dot = new SolidBrush(Palette.Accent))
            using (var edge = new Pen(Palette.Stroke))
            {
                e.Graphics.DrawLine(track, start, y, end, y);
                if (x > start) e.Graphics.DrawLine(fill, start, y, x, y);
                e.Graphics.FillEllipse(rim, x - radius, y - radius, ThumbDiameter, ThumbDiameter);
                e.Graphics.DrawEllipse(edge, x - radius, y - radius, ThumbDiameter, ThumbDiameter);
                e.Graphics.FillEllipse(dot, x - centerRadius, y - centerRadius, ThumbCenterDiameter, ThumbCenterDiameter);
            }
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -2, -1), Palette.Text, BackColor);
        }
    }

    internal sealed class FluentSliderHint : Control
    {
        internal FluentTheme Palette;
        private string hint = "";
        public override string Text
        {
            get { return hint; }
            set
            {
                if (hint == value) return;
                hint = value;
                Invalidate();
                AccessibilityNotifyClients(AccessibleEvents.NameChange, -1);
            }
        }

        internal FluentSliderHint()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.Opaque
                | ControlStyles.OptimizedDoubleBuffer, true);
            AccessibleRole = AccessibleRole.StaticText;
            Height = 21;
            TabStop = false;
            Font = new Font("Microsoft YaHei UI", 9);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Palette == null) return;
            using (var fill = new SolidBrush(Palette.Surface))
            using (var ink = new SolidBrush(Palette.Accent))
            using (var format = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center,
                FormatFlags = StringFormatFlags.NoWrap })
            {
                e.Graphics.FillRectangle(fill, e.ClipRectangle);
                if (!String.IsNullOrEmpty(hint))
                {
                    e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    e.Graphics.DrawString(hint, Font, ink, ClientRectangle, format);
                }
            }
        }
    }

    internal sealed class FluentToggle : CheckBox
    {
        internal FluentTheme Palette;
        internal FluentToggle()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Size = new Size(48, 28);
        }
        protected override void OnCheckedChanged(EventArgs e) { base.OnCheckedChanged(e); Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Palette == null) { base.OnPaint(e); return; }
            e.Graphics.Clear(Palette.Surface);
            int y = (Height - 20) / 2;
            bool active = Enabled && Checked;
            FluentDrawing.Rounded(e.Graphics, new RectangleF(3, y, 40, 20), 10,
                active ? Palette.Accent : Palette.Field, active ? Palette.Accent : Enabled ? Palette.Secondary : Palette.Stroke);
            using (var knob = new SolidBrush(active ? Palette.OnAccent : Enabled ? Palette.Secondary : Palette.Stroke))
                e.Graphics.FillEllipse(knob, Checked ? 26 : 7, y + 4, 12, 12);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, ClientRectangle, Palette.Text, BackColor);
        }
    }

    internal sealed class FluentCombo : ComboBox
    {
        private FluentTheme palette;
        internal FluentCombo()
        {
            FlatStyle = FlatStyle.Flat;
            DrawMode = DrawMode.OwnerDrawFixed;
            DropDownStyle = ComboBoxStyle.DropDownList;
            IntegralHeight = false;
        }
        internal void ApplyTheme(FluentTheme theme)
        {
            palette = theme;
            BackColor = theme.Field;
            ForeColor = theme.Text;
            Invalidate();
        }
        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (palette == null || e.Index < 0 || e.Index >= Items.Count) { base.OnDrawItem(e); return; }
            bool active = (e.State & DrawItemState.Selected) != 0;
            using (var fill = new SolidBrush(active ? palette.Selected : palette.Field))
                e.Graphics.FillRectangle(fill, e.Bounds);
            TextRenderer.DrawText(e.Graphics, GetItemText(Items[e.Index]), Font, e.Bounds,
                active && palette.HighContrast ? palette.OnAccent : palette.Text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            if ((e.State & DrawItemState.Focus) != 0) e.DrawFocusRectangle();
        }

        protected override void WndProc(ref Message message)
        {
            base.WndProc(ref message);
            if (message.Msg != 0x000F || palette == null || !IsHandleCreated) return;
            using (var graphics = Graphics.FromHwnd(Handle))
            using (var pen = new Pen(palette.Secondary, 1.3f))
            {
                graphics.Clear(palette.Surface);
                FluentDrawing.Rounded(graphics, new RectangleF(.5f, .5f, ClientSize.Width - 1, ClientSize.Height - 1),
                    5, palette.Field, Focused ? palette.Accent : palette.Stroke);
                TextRenderer.DrawText(graphics, Text, Font, new Rectangle(7, 0, Math.Max(0, ClientSize.Width - 26), ClientSize.Height), Enabled ? palette.Text : palette.Secondary,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
                int x = ClientSize.Width - 13, y = ClientSize.Height / 2;
                graphics.DrawLines(pen, new[] { new Point(x - 3, y - 2), new Point(x, y + 1), new Point(x + 3, y - 2) });
            }
        }
    }
}
