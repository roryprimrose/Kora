using Kora.Core.Screen;

using SkiaSharp;

namespace Kora.Windows.Screen;

/// <summary>GDI pixel capture into an opaque BGRA bitmap. Every GDI handle is released before return.</summary>
internal static unsafe class ScreenPixelCapture
{
    public const int MaximumDimension = 16_384;

    public static SKBitmap CopyFromScreen(ScreenRectangle area)
    {
        using var dib = new DeviceBitmap(area.Width, area.Height);
        var screen = ScreenNative.GetDC(0);
        if (screen == 0)
        {
            throw ScreenNative.Failure("Screen device context acquisition");
        }
        var copied = ScreenNative.BitBlt(dib.DeviceContext, 0, 0, area.Width, area.Height, screen, area.X, area.Y,
            ScreenNative.SourceCopyWithLayers);
        var error = System.Runtime.InteropServices.Marshal.GetLastPInvokeError();
        var released = ScreenNative.ReleaseDC(0, screen) == 1;
        if (!copied)
        {
            throw new InvalidOperationException($"Screen copy failed with Windows error {error}.");
        }
        if (!released)
        {
            throw new InvalidOperationException("Screen device context release failed.");
        }
        ScreenNative.GdiFlush();
        return dib.ToBitmap(new(0, 0, area.Width, area.Height));
    }

    /// <summary>Renders a window with <c>PW_RENDERFULLCONTENT</c>, cropped to <paramref name="visible"/>; null when PrintWindow fails.</summary>
    public static SKBitmap? PrintWindow(nint window, ScreenRectangle frame, ScreenRectangle visible, out int error)
    {
        using var dib = new DeviceBitmap(frame.Width, frame.Height);
        if (!ScreenNative.PrintWindow(window, dib.DeviceContext, ScreenNative.RenderFullContent))
        {
            error = System.Runtime.InteropServices.Marshal.GetLastPInvokeError();
            return null;
        }
        error = 0;
        ScreenNative.GdiFlush();
        return dib.ToBitmap(new(visible.X - frame.X, visible.Y - frame.Y, visible.Width, visible.Height));
    }

    public static void EnsureCapturable(ScreenRectangle area)
    {
        if (area.IsEmpty || area.Width > MaximumDimension || area.Height > MaximumDimension)
        {
            throw new InvalidOperationException("The capture area is empty or exceeds the native capture bound.");
        }
    }

    private sealed class DeviceBitmap : IDisposable
    {
        private readonly nint bitmap;
        private readonly nint previous;
        private readonly nint pixels;
        private readonly int width;
        private readonly int height;
        private bool disposed;

        public DeviceBitmap(int width, int height)
        {
            EnsureCapturable(new(0, 0, width, height));
            this.width = width;
            this.height = height;
            try
            {
                DeviceContext = ScreenNative.CreateCompatibleDC(0);
                if (DeviceContext == 0)
                {
                    throw ScreenNative.Failure("Capture device context creation");
                }
                var info = new ScreenNative.BitmapInfo
                {
                    HeaderSize = (uint)sizeof(ScreenNative.BitmapInfo),
                    Width = width,
                    Height = -height,
                    Planes = 1,
                    BitCount = 32,
                };
                bitmap = ScreenNative.CreateDIBSection(DeviceContext, ref info, 0, out pixels, 0, 0);
                if (bitmap == 0 || pixels == 0)
                {
                    throw ScreenNative.Failure("Capture bitmap creation");
                }
                previous = ScreenNative.SelectObject(DeviceContext, bitmap);
                if (previous is 0 or -1)
                {
                    throw ScreenNative.Failure("Capture bitmap selection");
                }
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public nint DeviceContext { get; }

        /// <summary>Copies <paramref name="area"/> (bitmap-relative, clipped to the bitmap) and forces opaque alpha.</summary>
        public SKBitmap ToBitmap(ScreenRectangle area)
        {
            var left = Math.Clamp(area.X, 0, width);
            var top = Math.Clamp(area.Y, 0, height);
            var right = Math.Clamp(area.X + area.Width, left, width);
            var bottom = Math.Clamp(area.Y + area.Height, top, height);
            if (right - left <= 0 || bottom - top <= 0)
            {
                throw new InvalidOperationException("The captured area does not intersect the rendered bitmap.");
            }
            var result = new SKBitmap(new SKImageInfo(right - left, bottom - top, SKColorType.Bgra8888, SKAlphaType.Opaque));
            try
            {
                var target = (byte*)result.GetPixels();
                if (target is null)
                {
                    throw new InvalidOperationException("The capture bitmap could not be allocated.");
                }
                var stride = width * 4;
                for (var row = 0; row < result.Height; row++)
                {
                    var source = (uint*)((byte*)pixels + (long)(top + row) * stride + (long)left * 4);
                    var destination = (uint*)(target + (long)row * result.RowBytes);
                    for (var column = 0; column < result.Width; column++)
                    {
                        destination[column] = source[column] | 0xFF000000;
                    }
                }
                result.NotifyPixelsChanged();
                return result;
            }
            catch
            {
                result.Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            if (disposed)
            {
                return;
            }
            disposed = true;
            var released = true;
            if (previous is not (0 or -1))
            {
                var restored = ScreenNative.SelectObject(DeviceContext, previous);
                released &= restored is not (0 or -1);
            }
            if (bitmap != 0)
            {
                released &= ScreenNative.DeleteObject(bitmap);
            }
            if (DeviceContext != 0)
            {
                released &= ScreenNative.DeleteDC(DeviceContext);
            }
            if (!released)
            {
                throw ScreenNative.Failure("Capture GDI resource release");
            }
        }
    }
}
