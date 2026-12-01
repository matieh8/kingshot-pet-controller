namespace Kingshot.Controller;

/// <summary>
/// Pure pixel-based detection over a 540x960 logical frame. Every method here is deterministic and
/// covered by the fixture tests, so threshold changes can be verified against saved screenshots.
/// </summary>
public static class Detector
{
    public const int RowSpacing = 59;
    public const int FirstRowY = 347;

    public static int RowCenterY(int row) => FirstRowY + row * RowSpacing;

    public static Level[] DetectLevels(Frame frame)
    {
        var levels = new Level[6];
        for (var row = 0; row < 6; row++)
        {
            var y = RowCenterY(row);
            var samples = new List<Hsv>();
            // Sample the clean row fill between the label and the percentage text.
            for (var x = 200; x <= 215; x += 3)
            {
                samples.Add(frame.Hsv(x, y - 15));
                samples.Add(frame.Hsv(x, y - 8));
                samples.Add(frame.Hsv(x, y + 8));
            }
            levels[row] = ClassifyBorder(samples);
            if (levels[row] == Level.Red && IsMaxedBar(frame, row))
                levels[row] = Level.Max;
        }
        return levels;
    }

    /// <summary>
    /// Measured on a 540x960 capture: a normal bar fill is 8px tall and stops before x=462 unless it is
    /// nearly full. A MAX bar gains a glowing halo: the fill reads ~13px tall, the right endpoint at
    /// x=462..464 is bright, and the glow continues past the end of the bar track (x=466..468), where
    /// a non-max bar only shows the dark track.
    /// </summary>
    public static bool IsMaxedBar(Frame frame, int row)
    {
        var y = 361 + row * RowSpacing;
        var thickColumns = 0;
        var endpointPixels = 0;
        var overshootPixels = 0;
        const int columnCount = 21;
        for (var x = 330; x <= 430; x += 5)
        {
            var brightPixels = 0;
            for (var yy = y - 9; yy <= y + 9; yy++)
                if (IsBarGlow(frame.Hsv(x, yy))) brightPixels++;
            if (brightPixels >= 11) thickColumns++;
        }

        for (var x = 462; x <= 464; x++)
        for (var yy = y - 2; yy <= y + 2; yy += 2)
            if (IsBarGlow(frame.Hsv(x, yy))) endpointPixels++;

        for (var x = 466; x <= 468; x++)
        for (var yy = y - 6; yy <= y - 4; yy++)
            if (IsBarGlow(frame.Hsv(x, yy))) overshootPixels++;

        return thickColumns >= columnCount - 3 && endpointPixels >= 7 && overshootPixels >= 5;
    }

    static bool IsBarGlow(Hsv hsv) => hsv.Hue >= 25 && hsv.Hue < 65 && hsv.Saturation > 0.35 && hsv.Value > 0.65;

    public static Level ClassifyBorder(IEnumerable<Hsv> samples)
    {
        var saturated = samples.Where(value => value.Saturation > 0.12).Select(value => value.Hue).OrderBy(value => value).ToArray();
        if (saturated.Length == 0) return Level.Grey;
        var hue = saturated[saturated.Length / 2];
        if (hue < 15 || hue >= 345) return Level.Red;
        if (hue < 55) return Level.Orange;
        if (hue < 140) return Level.Green;
        if (hue < 200) return Level.Blue;
        return Level.Purple;
    }

    public static Sign DetectResultSign(Frame frame, int row)
    {
        var y = RowCenterY(row);
        var green = 0;
        var red = 0;
        for (var x = 350; x < 535; x++)
        for (var yy = y - 22; yy <= y + 22; yy++)
        {
            var hsv = frame.Hsv(x, yy);
            if (hsv.Saturation < 0.45 || hsv.Value < 0.72) continue;
            if (hsv.Hue >= 70 && hsv.Hue < 140) green++;
            if (hsv.Hue < 20 || hsv.Hue >= 345) red++;
        }
        if (green > red && green > 8) return Sign.Positive;
        if (red > green && red > 8) return Sign.Negative;
        return Sign.Unknown;
    }

    public static Sign DetectOverallSign(Frame frame)
    {
        var green = 0;
        var red = 0;
        for (var x = 250; x < 500; x++)
        for (var y = 245; y < 315; y++)
        {
            var hsv = frame.Hsv(x, y);
            if (hsv.Saturation < 0.45 || hsv.Value < 0.72) continue;
            if (hsv.Hue >= 70 && hsv.Hue < 140) green++;
            if (hsv.Hue < 20 || hsv.Hue >= 345) red++;
        }
        if (green > red && green > 8) return Sign.Positive;
        if (red > green && red > 8) return Sign.Negative;
        return Sign.Unknown;
    }

    static bool IsCyan(Hsv hsv) => hsv.Hue >= 165 && hsv.Hue < 210 && hsv.Saturation > 0.35 && hsv.Value > 0.65;

    public static bool HasConfirmDialog(Frame frame)
    {
        var cyan = 0;
        for (var x = 280; x < 480; x += 3)
        for (var y = 550; y < 625; y += 3)
            if (IsCyan(frame.Hsv(x, y))) cyan++;
        return cyan >= 20;
    }

    public static bool HasRefinementDialog(Frame frame) => HasConfirmDialog(frame);

    public static bool HasGetMoreDialog(Frame frame)
    {
        var orange = 0;
        var orangeTotal = 0;
        for (var x = 370; x < 480; x += 2)
        for (var y = 265; y < 305; y += 2)
        {
            orangeTotal++;
            var hsv = frame.Hsv(x, y);
            if (hsv.Hue >= 15 && hsv.Hue < 55 && hsv.Saturation > 0.55 && hsv.Value > 0.75) orange++;
        }

        var cream = 0;
        var creamTotal = 0;
        for (var x = 60; x < 480; x += 6)
        for (var y = 180; y < 230; y += 6)
        {
            creamTotal++;
            var hsv = frame.Hsv(x, y);
            if (hsv.Value > 0.82 && hsv.Saturation < 0.3) cream++;
        }
        return orange > orangeTotal * 0.45 && cream > creamTotal * 0.5;
    }

    public static bool HasResultButtons(Frame frame)
    {
        var left = 0;
        var right = 0;
        for (var x = 70; x < 150; x += 3)
        for (var y = 790; y < 900; y += 3)
            if (IsCyan(frame.Hsv(x, y))) left++;
        for (var x = 390; x < 480; x += 3)
        for (var y = 790; y < 900; y += 3)
            if (IsCyan(frame.Hsv(x, y))) right++;
        return left >= 25 && right >= 25;
    }

    /// <summary>
    /// How many pixels differ between two result screens in the places that only change with a new
    /// roll: the per-row change figures ("+0.02%") and the overall power change. Everything else on
    /// the result screen moves on its own (the pet breathes, MAX bars shimmer, bar ends sparkle), so a
    /// plain region comparison never matches even when nothing happened. Measured on live captures:
    /// 0 for the same roll, 500+ for two different rolls.
    /// </summary>
    public static int RollDifference(Frame a, Frame b)
    {
        if (a.Width != b.Width || a.Height != b.Height) return int.MaxValue;
        var differing = 0;
        void Box(int x0, int y0, int x1, int y1)
        {
            for (var y = y0; y < y1; y++)
            for (var x = x0; x < x1; x++)
            {
                var p = a.Pixel(x, y);
                var q = b.Pixel(x, y);
                if (Math.Abs(p.R - q.R) > 24 || Math.Abs(p.G - q.G) > 24 || Math.Abs(p.B - q.B) > 24) differing++;
            }
        }
        for (var row = 0; row < 6; row++)
        {
            var y = RowCenterY(row);
            Box(392, y - 17, 470, y - 5);
        }
        Box(300, 280, 372, 298);
        return differing;
    }

    /// <summary>True when both frames show the same roll result (see <see cref="RollDifference"/>).</summary>
    public static bool SameRoll(Frame a, Frame b) => RollDifference(a, b) <= 40;

    public static string Describe(Level[] levels) => string.Join(" | ", levels.Select((level, row) => $"{row + 1}:{level}"));
}

/// <summary>Screen coordinates (540x960 logical) of the controls the workflow taps.</summary>
public static class Taps
{
    public static readonly (int X, int Y) Refine = (270, 830);
    public static readonly (int X, int Y) Retry = (160, 820);
    public static readonly (int X, int Y) Replace = (380, 820);
    public static readonly (int X, int Y) ConfirmYes = (380, 588);
    public static readonly (int X, int Y) DialogCancel = (160, 588);
    public static readonly (int X, int Y) NextPet = (518, 480);
    public static readonly (int X, int Y) PreviousPet = (22, 480);
}
