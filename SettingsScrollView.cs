using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PurifierControl
{
    internal sealed class SettingsScrollView : Panel
    {
        [DllImport("user32.dll")]
        private static extern int GetSystemMetricsForDpi(int index, uint dpi);

        private readonly Panel viewport, scroller;
        private readonly Control content;
        private readonly ScrollRail rail;
        private bool arranging;

        internal SettingsScrollView(Control content)
        {
            this.content = content;
            viewport = new Panel { TabStop = false };
            scroller = new Panel { AutoScroll = true, TabStop = false };
            rail = new ScrollRail(this) { Visible = false };
            Controls.Add(viewport);
            Controls.Add(rail);
            viewport.Controls.Add(scroller);
            scroller.Controls.Add(content);
            content.SizeChanged += (s, e) => Arrange();
            content.LocationChanged += (s, e) => rail.Invalidate();
            scroller.Scroll += (s, e) => rail.Invalidate();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (rail != null) Arrange();
        }

        private void Arrange()
        {
            if (arranging) return;
            arranging = true;
            try
            {
                int width = ClientSize.Width, height = ClientSize.Height;
                bool overflows = content.Height > height && height > 0;
                int gutter = overflows ? LogicalToDeviceUnits(18) : 0;
                int clipped = Math.Max(0, width - gutter);
                // Clip the WinForms native track while retaining its scrolling and focus behavior.
                int nativeBar = overflows ? ScrollBarWidth() : 0;
                viewport.SetBounds(0, 0, clipped, height);
                scroller.SetBounds(0, 0, clipped + nativeBar, height);
                rail.SetBounds(clipped, 0, gutter, height);
                rail.Visible = overflows;
                rail.Invalidate();
            }
            finally { arranging = false; }
        }

        private int ScrollBarWidth()
        {
            try { return GetSystemMetricsForDpi(2, (uint)DeviceDpi); } // SM_CXVSCROLL
            catch (EntryPointNotFoundException) { return SystemInformation.VerticalScrollBarWidth; }
        }

        private int Offset { get { return -scroller.AutoScrollPosition.Y; } }
        private int MaximumOffset { get { return Math.Max(0, content.Height - scroller.ClientSize.Height); } }
        private void ScrollTo(int target)
        {
            scroller.AutoScrollPosition = new Point(0, Math.Max(0, Math.Min(MaximumOffset, target)));
            rail.Invalidate();
        }

        internal void Reveal(Control control)
        {
            if (IsDisposed || control.IsDisposed) return;
            PerformLayout();
            scroller.ScrollControlIntoView(control);
            rail.Invalidate();
        }

        internal void ApplyTheme(FluentTheme theme)
        {
            rail.Palette = theme;
            rail.Invalidate();
        }

        private sealed class ScrollRail : Control
        {
            private readonly SettingsScrollView owner;
            private int dragOffset;
            private bool hovering, dragging;
            internal FluentTheme Palette;

            internal ScrollRail(SettingsScrollView owner)
            {
                this.owner = owner;
                TabStop = false;
                AccessibleName = "设置滚动条";
                AccessibleRole = AccessibleRole.ScrollBar;
                SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            }

            private Rectangle Thumb
            {
                get
                {
                    int height = ClientSize.Height - 2 * LogicalToDeviceUnits(4);
                    if (height < 1) return Rectangle.Empty;
                    int maximum = owner.MaximumOffset;
                    if (maximum == 0) return Rectangle.Empty;
                    int size = Math.Min(height, Math.Max(LogicalToDeviceUnits(28),
                        (int)Math.Round(height * (double)owner.scroller.ClientSize.Height / owner.content.Height)));
                    int y = LogicalToDeviceUnits(4) + (int)Math.Round((height - size) * (double)owner.Offset / maximum);
                    int width = LogicalToDeviceUnits(hovering || dragging ? 6 : 3);
                    return new Rectangle((ClientSize.Width - width) / 2, y, width, size);
                }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                if (Palette == null) return;
                e.Graphics.Clear(Palette.Canvas);
                var thumb = Thumb;
                if (thumb.IsEmpty) return;
                if (hovering || dragging)
                    FluentDrawing.Rounded(e.Graphics, new RectangleF(thumb.Left - 2, 1, thumb.Width + 4, Height - 2),
                        4, Palette.Surface, Color.Transparent);
                FluentDrawing.Rounded(e.Graphics, thumb, thumb.Width / 2f,
                    dragging || Palette.HighContrast ? Palette.Text : hovering ? Palette.Secondary : Palette.Track, Color.Transparent);
            }

            protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovering = true; Invalidate(); }
            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovering = false; Invalidate(); }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button != MouseButtons.Left) return;
                var thumb = Thumb;
                if (thumb.IsEmpty) return;
                if (e.Y >= thumb.Top && e.Y < thumb.Bottom)
                {
                    dragging = true;
                    dragOffset = e.Y - thumb.Top;
                    Capture = true;
                }
                else owner.ScrollTo(owner.Offset + (e.Y < thumb.Top ? -1 : 1) * owner.scroller.ClientSize.Height);
                Invalidate();
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                if (!dragging) return;
                int inset = LogicalToDeviceUnits(4);
                int travel = ClientSize.Height - 2 * inset - Thumb.Height;
                if (travel > 0)
                    owner.ScrollTo((int)Math.Round((e.Y - dragOffset - inset) * (double)owner.MaximumOffset / travel));
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                if (e.Button == MouseButtons.Left) Capture = false;
            }

            protected override void OnMouseCaptureChanged(EventArgs e)
            {
                base.OnMouseCaptureChanged(e);
                if (Capture) return;
                dragging = false;
                Invalidate();
            }

            protected override void OnMouseWheel(MouseEventArgs e)
            {
                if (SystemInformation.MouseWheelScrollLines == 0) return;
                int step = SystemInformation.MouseWheelScrollLines < 0 ? owner.scroller.ClientSize.Height
                    : LogicalToDeviceUnits(16) * SystemInformation.MouseWheelScrollLines;
                owner.ScrollTo(owner.Offset - e.Delta * step / SystemInformation.MouseWheelScrollDelta);
                var handled = e as HandledMouseEventArgs;
                if (handled != null) handled.Handled = true;
            }
        }
    }
}
