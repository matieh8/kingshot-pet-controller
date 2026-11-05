using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text.RegularExpressions;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace Kingshot.Controller;

/// <summary>
/// Reads the on-screen text with the OCR engine built into Windows 10/11. Used to confirm MAX
/// (current == max) exactly and to read the stone counter. Everything degrades gracefully when the
/// engine is unavailable: callers get null and fall back to pixel detection.
/// </summary>
public sealed class OcrReader
{
    // The engine renders the small "%" glyph as "0/0" ("58%/58%" -> "580/0/580/0"), so accept both.
    static readonly Regex Percent = new(@"(\d+(?:[.,]\d+)?)(?:%|0/0|º|°)?\s*/\s*(\d+(?:[.,]\d+)?)(?:%|0/0|º|°)", RegexOptions.Compiled);
    static readonly Regex Stones = new(@"(\d+(?:[.,]\d+)*)\s*([KkMm]?)\s*/", RegexOptions.Compiled);
    static readonly int[] Scales = { 3, 2, 4 };

    readonly OcrEngine? engine;
    public bool Available => engine is not null;
    public string? UnavailableReason { get; }

    public OcrReader()
    {
        try
        {
            engine = OcrEngine.TryCreateFromUserProfileLanguages() ?? OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("en-US"));
            if (engine is null) UnavailableReason = "No OCR language pack is installed (Settings > Language > add English with optional features).";
        }
        catch (Exception error)
        {
            UnavailableReason = error.GetType().Name + ": " + error.Message;
        }
    }

    public string? Read(Frame frame, Rectangle logicalRegion, int scale = 3)
    {
        if (engine is null) return null;
        try
        {
            using var crop = frame.CropScaled(logicalRegion, scale);
            using var bitmap = ToSoftwareBitmap(crop);
            var result = engine.RecognizeAsync(bitmap).AsTask().GetAwaiter().GetResult();
            return result.Text;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Reads "17.04%/17.4%" above a stat bar. Returns null when the text cannot be parsed.</summary>
    public (double Current, double Max)? ReadStatPercent(Frame frame, int row)
    {
        var y = Detector.RowCenterY(row);
        var region = new Rectangle(255, y - 16, 230, 22);
        foreach (var scale in Scales)
        {
            var text = Read(frame, region, scale);
            if (string.IsNullOrWhiteSpace(text)) continue;
            var match = Percent.Match(text.Replace(" ", ""));
            if (!match.Success) continue;
            if (TryParseNumber(match.Groups[1].Value, out var current) && TryParseNumber(match.Groups[2].Value, out var max) && max > 0 && current <= max + 0.01)
                return (current, max);
        }
        return null;
    }

    /// <summary>
    /// Reads the stone counter ("64.6K/1") next to the refinement stone icon. The engine sometimes
    /// drops the decimal point ("635K" for "63.5K"); when a previous reading is known, the variant
    /// closest to it wins.
    /// </summary>
    public int? ReadStoneCount(Frame frame, int? previous = null)
    {
        var region = new Rectangle(112, 710, 150, 40);
        foreach (var scale in Scales)
        {
            var text = Read(frame, region, scale);
            if (string.IsNullOrWhiteSpace(text)) continue;
            var parsed = ParseStoneText(text, previous);
            if (parsed is not null) return parsed;
        }
        return null;
    }

    /// <summary>
    /// Turns the counter text into a stone count. Two formats exist: abbreviated with a decimal
    /// ("64.6K/1", "1.2M/1") at 10,000 and above, and the plain number with a thousands separator
    /// ("9,656/1") below that. Without a K/M suffix a separator followed by three digits is a
    /// thousands separator, never a decimal point.
    /// </summary>
    public static int? ParseStoneText(string text, int? previous = null)
    {
        var compact = text.Replace(" ", "");
        var match = Stones.Match(compact);
        if (!match.Success) return null;
        var digits = match.Groups[1].Value;
        var suffix = match.Groups[2].Value.ToUpperInvariant();
        var candidates = new List<double>();

        if (suffix.Length == 0)
        {
            var parts = digits.Split('.', ',');
            if (parts.Length == 1)
            {
                if (!TryParseNumber(digits, out var plain)) return null;
                candidates.Add(plain); // "656" or "9656" (separator missed)
            }
            else if (parts.Skip(1).All(part => part.Length == 3))
            {
                if (!double.TryParse(string.Concat(parts), NumberStyles.None, CultureInfo.InvariantCulture, out var grouped)) return null;
                candidates.Add(grouped); // "9,656" -> 9656
            }
            else
            {
                // "10.0" with the K missed by the engine; the abbreviated format is the only one with a decimal.
                if (parts.Length != 2 || !TryParseNumber(digits, out var abbreviated)) return null;
                candidates.Add(abbreviated * 1000);
            }
        }
        else
        {
            if (digits.Count(c => c is '.' or ',') > 1 || !TryParseNumber(digits, out var value)) return null;
            var multiplier = suffix == "K" ? 1000 : 1_000_000;
            candidates.Add(value * multiplier);
            var hasDecimal = digits.Contains('.') || digits.Contains(',');
            if (!hasDecimal && value >= 100)
                candidates.Add(value / 10 * multiplier); // "635K" -> 63.5K
        }

        var best = previous is null
            ? candidates[0]
            : candidates.OrderBy(candidate => Math.Abs(candidate - previous.Value)).First();
        return (int)Math.Round(best);
    }

    static bool TryParseNumber(string text, out double value) =>
        double.TryParse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value);

    static SoftwareBitmap ToSoftwareBitmap(Bitmap bitmap)
    {
        var rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
        var data = bitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        try
        {
            var buffer = new byte[data.Stride * bitmap.Height];
            Marshal.Copy(data.Scan0, buffer, 0, buffer.Length);
            return SoftwareBitmap.CreateCopyFromBuffer(buffer.AsBuffer(), BitmapPixelFormat.Bgra8, bitmap.Width, bitmap.Height, BitmapAlphaMode.Premultiplied);
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }
}
