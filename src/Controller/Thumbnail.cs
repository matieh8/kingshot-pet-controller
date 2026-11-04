using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace Kingshot.Controller;

/// <summary>
/// Renders a half-size JPEG of a frame with the detector's sample regions drawn over it, so the UI
/// can show exactly where the controller is looking.
/// </summary>
public static class Thumbnail
{
    static readonly ImageCodecInfo Jpeg = ImageCodecInfo.GetImageEncoders().First(codec => codec.FormatID == ImageFormat.Jpeg.Guid);

    public static (string Base64, int Width, int Height) Render(Frame frame, int targetRow, Level[]? levels)
    {
        const int width = 270;
        const int height = 480;
        using var full = frame.ToBitmap();
        using var small = new Bitmap(width, height, PixelFormat.Format24bppRgb);
        using (var graphics = Graphics.FromImage(small))
        {
            graphics.InterpolationMode = InterpolationMode.HighQualityBilinear;
            graphics.DrawImage(full, new Rectangle(0, 0, width, height));
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var sx = width / (double)Frame.LogicalWidth;
            var sy = height / (double)Frame.LogicalHeight;
            Rectangle Scale(int x, int y, int w, int h) => new((int)(x * sx), (int)(y * sy), Math.Max(1, (int)(w * sx)), Math.Max(1, (int)(h * sy)));

            using var rowPen = new Pen(Color.FromArgb(200, 117, 224, 255), 1.5f);
            using var maxPen = new Pen(Color.FromArgb(220, 245, 197, 66), 1.5f);
            using var targetPen = new Pen(Color.FromArgb(255, 54, 200, 215), 2.5f);
            using var signPen = new Pen(Color.FromArgb(200, 130, 220, 150), 1.5f);
            for (var row = 0; row < 6; row++)
            {
                var y = Detector.RowCenterY(row);
                graphics.DrawRectangle(rowPen, Scale(198, y - 17, 20, 27));                // border colour samples
                var barPen = levels is not null && levels[row] == Level.Max ? maxPen : rowPen;
                graphics.DrawRectangle(barPen, Scale(328, 361 + row * Detector.RowSpacing - 10, 142, 20)); // max-bar window
                if (row == targetRow)
                    graphics.DrawRectangle(targetPen, Scale(40, y - 28, 460, 56));
            }
            graphics.DrawRectangle(signPen, Scale(250, 245, 250, 70));   // overall sign region
            graphics.DrawRectangle(signPen, Scale(112, 710, 150, 40));   // stone counter
        }

        using var stream = new MemoryStream();
        using var parameters = new EncoderParameters(1);
        parameters.Param[0] = new EncoderParameter(Encoder.Quality, 60L);
        small.Save(stream, Jpeg, parameters);
        return (Convert.ToBase64String(stream.ToArray()), width, height);
    }
}
