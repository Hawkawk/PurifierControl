using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace PurifierControl
{
    internal static class EmojiIcon
    {
        private const int Size = 48;
        private const int EnableColorFont = 4;
        private static readonly Guid WicFactoryClass = new Guid("cacaf262-9370-4615-a13b-9f5539da4c0a");
        private static readonly Guid WicFactoryInterface = new Guid("ec5ec8a9-c395-4314-9c77-54d7a935ff70");
        private static readonly Guid PbgraFormat = new Guid("6fddc324-4e03-4bfe-b185-3d77768dc910");
        private static readonly Guid D2dFactory = new Guid("06152247-6f50-465a-9245-118bfd3b6007");
        private static readonly Guid DWriteFactory = new Guid("b859ee5a-d838-4b5b-a2e8-1adc7d93db48");

        [DllImport("ole32.dll")]
        private static extern int CoCreateInstance([In] ref Guid clsid, IntPtr outer, int context, [In] ref Guid iid, out IntPtr result);
        [DllImport("d2d1.dll")]
        private static extern int D2D1CreateFactory(int type, [In] ref Guid iid, IntPtr options, out IntPtr result);
        [DllImport("dwrite.dll")]
        private static extern int DWriteCreateFactory(int type, [In] ref Guid iid, out IntPtr result);
        [DllImport("user32.dll")]
        private static extern bool DestroyIcon(IntPtr handle);

        [StructLayout(LayoutKind.Sequential)]
        private struct TargetProperties
        {
            public int Type, PixelFormat, AlphaMode;
            public float DpiX, DpiY;
            public int Usage, MinimumFeatureLevel;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Rgba { public float R, G, B, A; }

        [StructLayout(LayoutKind.Sequential)]
        private struct Bounds { public float Left, Top, Right, Bottom; }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int CreateBitmap(IntPtr self, int width, int height, ref Guid format, int cache, out IntPtr bitmap);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int CreateWicTarget(IntPtr self, IntPtr bitmap, ref TargetProperties properties, out IntPtr target);
        [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
        private delegate int CreateTextFormat(IntPtr self, string family, IntPtr fonts, int weight, int style,
            int stretch, float size, string locale, out IntPtr format);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int SetTextOption(IntPtr self, int value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int CreateBrush(IntPtr self, ref Rgba color, IntPtr properties, out IntPtr brush);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void BeginDraw(IntPtr self);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate void Clear(IntPtr self, ref Rgba color);
        [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
        private delegate void DrawText(IntPtr self, string text, int length, IntPtr format, ref Bounds bounds,
            IntPtr brush, int options, int measuringMode);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int EndDraw(IntPtr self, IntPtr tag1, IntPtr tag2);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int CopyPixels(IntPtr self, IntPtr bounds, int stride, int length, [Out] byte[] pixels);

        // The slots below are from the Windows SDK interfaces, including IUnknown.
        private static T Method<T>(IntPtr instance, int slot) where T : class
        {
            var table = Marshal.ReadIntPtr(instance);
            return Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(table, slot * IntPtr.Size));
        }

        private static Bitmap Render(string glyph)
        {
            IntPtr wic = IntPtr.Zero, bitmap = IntPtr.Zero, d2d = IntPtr.Zero, target = IntPtr.Zero;
            IntPtr dwrite = IntPtr.Zero, format = IntPtr.Zero, brush = IntPtr.Zero;
            int width = Size * Math.Max(1, glyph.Length);
            try
            {
                Guid clsid = WicFactoryClass, iid = WicFactoryInterface;
                Marshal.ThrowExceptionForHR(CoCreateInstance(ref clsid, IntPtr.Zero, 1, ref iid, out wic));
                Guid pixelFormat = PbgraFormat;
                Marshal.ThrowExceptionForHR(Method<CreateBitmap>(wic, 17)(wic, width, Size, ref pixelFormat, 2, out bitmap));
                iid = D2dFactory;
                Marshal.ThrowExceptionForHR(D2D1CreateFactory(0, ref iid, IntPtr.Zero, out d2d));
                var properties = new TargetProperties { PixelFormat = 87, AlphaMode = 1, DpiX = 96, DpiY = 96 };
                Marshal.ThrowExceptionForHR(Method<CreateWicTarget>(d2d, 13)(d2d, bitmap, ref properties, out target));

                iid = DWriteFactory;
                Marshal.ThrowExceptionForHR(DWriteCreateFactory(0, ref iid, out dwrite));
                Marshal.ThrowExceptionForHR(Method<CreateTextFormat>(dwrite, 15)(dwrite, "Segoe UI Emoji",
                    IntPtr.Zero, 400, 0, 5, 40, "zh-CN", out format));
                Marshal.ThrowExceptionForHR(Method<SetTextOption>(format, 3)(format, 2)); // Center
                Marshal.ThrowExceptionForHR(Method<SetTextOption>(format, 4)(format, 2)); // Vertically center
                Marshal.ThrowExceptionForHR(Method<SetTextOption>(format, 5)(format, 1)); // No wrap
                var white = new Rgba { R = 1, G = 1, B = 1, A = 1 };
                Marshal.ThrowExceptionForHR(Method<CreateBrush>(target, 8)(target, ref white, IntPtr.Zero, out brush));
                Method<BeginDraw>(target, 48)(target);
                var transparent = new Rgba();
                Method<Clear>(target, 47)(target, ref transparent);
                var bounds = new Bounds { Right = width, Bottom = Size };
                Method<DrawText>(target, 27)(target, glyph, glyph.Length, format, ref bounds, brush, EnableColorFont, 0);
                Marshal.ThrowExceptionForHR(Method<EndDraw>(target, 49)(target, IntPtr.Zero, IntPtr.Zero));
                var pixels = new byte[width * Size * 4];
                Marshal.ThrowExceptionForHR(Method<CopyPixels>(bitmap, 7)(bitmap, IntPtr.Zero, width * 4, pixels.Length, pixels));
                return ToIconBitmap(pixels, width);
            }
            finally
            {
                foreach (var pointer in new[] { brush, format, dwrite, target, d2d, bitmap, wic })
                    if (pointer != IntPtr.Zero) Marshal.Release(pointer);
            }
        }

        private static Bitmap ToIconBitmap(byte[] pixels, int width)
        {
            int left = width, top = Size, right = -1, bottom = -1;
            for (int i = 0; i < pixels.Length; i += 4)
            {
                if (pixels[i + 3] == 0) continue;
                int x = (i / 4) % width, y = (i / 4) / width;
                left = Math.Min(left, x);
                right = Math.Max(right, x);
                top = Math.Min(top, y);
                bottom = Math.Max(bottom, y);
            }
            if (right < left) return RenderFallback("?");
            var content = Rectangle.FromLTRB(left, top, right + 1, bottom + 1);
            float scale = Math.Min(1f, (Size - 4f) / Math.Max(content.Width, content.Height));
            int w = (int)Math.Round(content.Width * scale), h = (int)Math.Round(content.Height * scale);
            var result = new Bitmap(Size, Size, PixelFormat.Format32bppArgb);
            using (var source = new Bitmap(width, Size, PixelFormat.Format32bppPArgb))
            using (var graphics = Graphics.FromImage(result))
            {
                var data = source.LockBits(new Rectangle(0, 0, width, Size), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                try { Marshal.Copy(pixels, 0, data.Scan0, pixels.Length); }
                finally { source.UnlockBits(data); }
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.DrawImage(source, new Rectangle((Size - w) / 2, (Size - h) / 2, w, h), content, GraphicsUnit.Pixel);
            }
            return result;
        }

        private static Bitmap RenderFallback(string glyph)
        {
            var bitmap = new Bitmap(Size, Size, PixelFormat.Format32bppArgb);
            using (var graphics = Graphics.FromImage(bitmap))
            using (var font = new Font("Segoe UI Emoji", 37, GraphicsUnit.Pixel))
            using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                graphics.DrawString(glyph, font, Brushes.White, new RectangleF(0, 0, Size, Size), format);
            }
            return bitmap;
        }

        internal static Icon Create(string glyph)
        {
            Bitmap image;
            try { image = Render(glyph); }
            catch (ExternalException) { image = RenderFallback(glyph); }
            using (image)
            {
                IntPtr handle = image.GetHicon();
                try { using (var icon = Icon.FromHandle(handle)) return (Icon)icon.Clone(); }
                finally { DestroyIcon(handle); }
            }
        }

        internal static string TrimEndHighSurrogate(this string value)
        {
            return value.Length > 0 && char.IsHighSurrogate(value[value.Length - 1]) ? value.Substring(0, value.Length - 1) : value;
        }
    }
}
