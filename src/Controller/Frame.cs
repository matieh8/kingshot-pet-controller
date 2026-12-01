using System.Buffers.Binary;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Kingshot.Controller;

/// <summary>
/// An immutable BGRA pixel buffer of one emulator frame. All detection code addresses pixels in the
/// 540x960 logical coordinate system; the frame scales to its real size on access.
/// </summary>
public sealed class Frame
{
    public const int LogicalWidth = 540;
    public const int LogicalHeight = 960;

    readonly byte[] bgra;
    readonly int origin; // index of the first pixel in bgra (a raw screencap keeps its header in front)
    public int Width { get; }
    public int Height { get; }
    public DateTime CapturedUtc { get; }

    public Frame(int width, int height, byte[] bgra, int origin = 0)
    {
        if (origin < 0 || bgra.Length - origin < width * height * 4)
            throw new ArgumentException("Pixel buffer is smaller than width * height * 4.");
        Width = width;
        Height = height;
        this.bgra = bgra;
        this.origin = origin;
        CapturedUtc = DateTime.UtcNow;
    }

    public static Frame FromPng(byte[] png)
    {
        using var stream = new MemoryStream(png);
        using var bitmap = new Bitmap(stream);
        return FromBitmap(bitmap);
    }

    public static Frame FromFile(string path)
    {
        using var bitmap = new Bitmap(path);
        return FromBitmap(bitmap);
    }

    public static Frame FromBitmap(Bitmap bitmap)
    {
        var rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
        var data = bitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var buffer = new byte[bitmap.Width * bitmap.Height * 4];
            var rowBytes = bitmap.Width * 4;
            for (var y = 0; y < bitmap.Height; y++)
                Marshal.Copy(data.Scan0 + y * data.Stride, buffer, y * rowBytes, rowBytes);
            return new Frame(bitmap.Width, bitmap.Height, buffer);
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }

    /// <summary>
    /// Builds a frame from Android's raw screencap output (RGBA_8888, 12 or 16 byte header). The frame
    /// takes over <paramref name="bytes"/> and converts the pixels to BGRA in place, so a 2 MB frame
    /// is not copied a second time; the caller must not use the buffer afterwards.
    /// <paramref name="length"/> is the number of valid bytes when the buffer is larger than the data.
    /// </summary>
    public static Frame? FromRawScreencap(byte[] bytes, int length = -1)
    {
        if (length < 0 || length > bytes.Length) length = bytes.Length;
        // MuMu sometimes prefixes a text warning; scan for a plausible header near the start.
        var limit = Math.Min(length - 16, 4096);
        for (var offset = 0; offset <= limit; offset++)
        {
            var width = BitConverter.ToInt32(bytes, offset);
            var height = BitConverter.ToInt32(bytes, offset + 4);
            var format = BitConverter.ToInt32(bytes, offset + 8);
            if (width < 100 || width > 8192 || height < 100 || height > 8192 || format != 1)
                continue;
            var pixelBytes = (long)width * height * 4;
            foreach (var headerSize in new[] { 16, 12 })
            {
                if (length - offset - headerSize != pixelBytes)
                    continue;
                var start = offset + headerSize;
                // RGBA -> BGRA with opaque alpha, one 32-bit word per pixel.
                var pixels = MemoryMarshal.Cast<byte, uint>(bytes.AsSpan(start, (int)pixelBytes));
                for (var i = 0; i < pixels.Length; i++)
                {
                    var value = pixels[i];
                    if (!BitConverter.IsLittleEndian) value = BinaryPrimitives.ReverseEndianness(value);
                    value = 0xFF000000u | (value & 0x0000FF00u) | ((value & 0xFFu) << 16) | ((value >> 16) & 0xFFu);
                    pixels[i] = BitConverter.IsLittleEndian ? value : BinaryPrimitives.ReverseEndianness(value);
                }
                return new Frame(width, height, bytes, start);
            }
        }
        return null;
    }

    public (byte R, byte G, byte B) Pixel(int logicalX, int logicalY)
    {
        var x = Math.Clamp((int)Math.Round(logicalX * Width / (double)LogicalWidth), 0, Width - 1);
        var y = Math.Clamp((int)Math.Round(logicalY * Height / (double)LogicalHeight), 0, Height - 1);
        var index = origin + (y * Width + x) * 4;
        return (bgra[index + 2], bgra[index + 1], bgra[index]);
    }

    public Hsv Hsv(int logicalX, int logicalY)
    {
        var (r, g, b) = Pixel(logicalX, logicalY);
        return ColorMath.ToHsv(r, g, b);
    }

    public Bitmap ToBitmap() => ToBitmap(new Rectangle(0, 0, Width, Height));

    /// <summary>Copies one region (in real pixels, inside the frame) into a new bitmap.</summary>
    Bitmap ToBitmap(Rectangle region)
    {
        var bitmap = new Bitmap(region.Width, region.Height, PixelFormat.Format32bppArgb);
        var data = bitmap.LockBits(new Rectangle(0, 0, region.Width, region.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            var rowBytes = region.Width * 4;
            for (var y = 0; y < region.Height; y++)
                Marshal.Copy(bgra, origin + ((region.Y + y) * Width + region.X) * 4, data.Scan0 + y * data.Stride, rowBytes);
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
        return bitmap;
    }

    public byte[] ToPng()
    {
        using var bitmap = ToBitmap();
        using var stream = new MemoryStream();
        bitmap.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }

    public void Save(string path)
    {
        using var bitmap = ToBitmap();
        bitmap.Save(path, ImageFormat.Png);
    }

    /// <summary>Crops a logical-coordinate region and upscales it (useful for OCR on small text).</summary>
    public Bitmap CropScaled(Rectangle logical, int scale)
    {
        var sx = Width / (double)LogicalWidth;
        var sy = Height / (double)LogicalHeight;
        var source = new Rectangle((int)(logical.X * sx), (int)(logical.Y * sy), (int)Math.Ceiling(logical.Width * sx), (int)Math.Ceiling(logical.Height * sy));
        source.Intersect(new Rectangle(0, 0, Width, Height));
        var target = new Bitmap(Math.Max(1, source.Width * scale), Math.Max(1, source.Height * scale), PixelFormat.Format32bppArgb);
        if (source.Width <= 0 || source.Height <= 0) return target;
        // Only the region is turned into a bitmap, not the whole frame. The margin gives the bicubic
        // filter the same neighbouring pixels it would see in the full image, so the result matches a
        // crop of the whole frame to within one level of rounding per channel.
        var padded = Rectangle.Inflate(source, CropMargin, CropMargin);
        padded.Intersect(new Rectangle(0, 0, Width, Height));
        using var region = ToBitmap(padded);
        using var graphics = Graphics.FromImage(target);
        graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
        var inner = new Rectangle(source.X - padded.X, source.Y - padded.Y, source.Width, source.Height);
        graphics.DrawImage(region, new Rectangle(0, 0, target.Width, target.Height), inner, GraphicsUnit.Pixel);
        return target;
    }

    const int CropMargin = 4;

    /// <summary>Exact-ish comparison of one logical region (every 2nd pixel), for "did this tap change anything".</summary>
    public bool SameRegion(Frame other, int x0, int y0, int x1, int y1, int tolerance = 10)
    {
        if (other.Width != Width || other.Height != Height) return false;
        for (var y = y0; y < y1; y += 2)
        for (var x = x0; x < x1; x += 2)
        {
            var a = Pixel(x, y);
            var b = other.Pixel(x, y);
            if (Math.Abs(a.R - b.R) > tolerance || Math.Abs(a.G - b.G) > tolerance || Math.Abs(a.B - b.B) > tolerance)
                return false;
        }
        return true;
    }

    /// <summary>Cheap similarity check over the stat panel; used to detect when the screen has settled.</summary>
    public bool SameStatPanel(Frame other)
    {
        if (other.Width != Width || other.Height != Height) return false;
        for (var y = 330; y < 700; y += 6)
        for (var x = 40; x < 500; x += 6)
        {
            var a = Pixel(x, y);
            var b = other.Pixel(x, y);
            if (Math.Abs(a.R - b.R) > 12 || Math.Abs(a.G - b.G) > 12 || Math.Abs(a.B - b.B) > 12)
                return false;
        }
        return true;
    }
}

public readonly record struct Hsv(double Hue, double Saturation, double Value);

public static class ColorMath
{
    public static Hsv ToHsv(byte r, byte g, byte b)
    {
        var red = r / 255.0;
        var green = g / 255.0;
        var blue = b / 255.0;
        var max = Math.Max(red, Math.Max(green, blue));
        var min = Math.Min(red, Math.Min(green, blue));
        var delta = max - min;
        var hue = 0.0;
        if (delta > 0)
        {
            if (max == red) hue = 60 * (((green - blue) / delta) % 6);
            else if (max == green) hue = 60 * (((blue - red) / delta) + 2);
            else hue = 60 * (((red - green) / delta) + 4);
        }
        if (hue < 0) hue += 360;
        return new Hsv(hue, max == 0 ? 0 : delta / max, max);
    }
}
