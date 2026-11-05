using Kingshot.Controller;
using Xunit;

namespace Detection.Tests;

/// <summary>
/// Regression tests against real emulator frames in /fixtures. Add a frame plus its expected
/// readings here whenever detection misbehaves, so the fix stays fixed.
/// </summary>
public class DetectionTests
{
    static Frame Load(string name) => Frame.FromFile(Path.Combine(AppContext.BaseDirectory, "fixtures", name));

    // Giant Rhino, 2026-11-03: Infantry Health 58%/58% and Archer Lethality 58%/58% are maxed;
    // Cavalry Lethality 54.1%/58% is a near-full bar that must NOT read as Max.
    const string GiantRhino = "giant-rhino-two-max.png";

    [Fact]
    public void Frame_decodes_at_emulator_resolution()
    {
        var frame = Load(GiantRhino);
        Assert.Equal(540, frame.Width);
        Assert.Equal(960, frame.Height);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(2, false)]
    [InlineData(3, false)]
    [InlineData(4, true)]
    [InlineData(5, false)]
    public void IsMaxedBar_matches_the_glowing_bars_only(int row, bool expected)
    {
        Assert.Equal(expected, Detector.IsMaxedBar(Load(GiantRhino), row));
    }

    [Fact]
    public void DetectLevels_reports_max_for_the_two_full_bars()
    {
        var levels = Detector.DetectLevels(Load(GiantRhino));
        Assert.Equal(Level.Max, levels[1]);
        Assert.Equal(Level.Max, levels[4]);
        Assert.NotEqual(Level.Max, levels[2]);
        Assert.All(new[] { 0, 2, 3, 5 }, row => Assert.NotEqual(Level.Max, levels[row]));
    }

    [Fact]
    public void Main_screen_has_no_result_buttons_or_dialogs()
    {
        var frame = Load(GiantRhino);
        Assert.False(Detector.HasResultButtons(frame));
        Assert.False(Detector.HasConfirmDialog(frame));
        Assert.False(Detector.HasGetMoreDialog(frame));
    }

    [Fact]
    public void Raw_screencap_round_trips_through_the_header_parser()
    {
        var frame = Load(GiantRhino);
        var raw = new byte[16 + frame.Width * frame.Height * 4];
        BitConverter.GetBytes(frame.Width).CopyTo(raw, 0);
        BitConverter.GetBytes(frame.Height).CopyTo(raw, 4);
        BitConverter.GetBytes(1).CopyTo(raw, 8);
        for (var y = 0; y < frame.Height; y++)
        for (var x = 0; x < frame.Width; x++)
        {
            var (r, g, b) = frame.Pixel(x * 540 / frame.Width, y * 960 / frame.Height);
            var index = 16 + (y * frame.Width + x) * 4;
            raw[index] = r; raw[index + 1] = g; raw[index + 2] = b; raw[index + 3] = 255;
        }
        var parsed = Frame.FromRawScreencap(raw);
        Assert.NotNull(parsed);
        Assert.Equal(frame.Pixel(300, 420), parsed!.Pixel(300, 420));
        Assert.Equal(Level.Max, Detector.DetectLevels(parsed)[1]);
    }

    [Fact]
    public void Ocr_reads_the_maxed_percentage_when_available()
    {
        var ocr = new OcrReader();
        if (!ocr.Available) return; // No language pack on this machine; pixel detection still covers Max.
        var reading = ocr.ReadStatPercent(Load(GiantRhino), 1);
        Assert.NotNull(reading);
        Assert.Equal(58, reading!.Value.Current, 1);
        Assert.Equal(58, reading.Value.Max, 1);

        var partial = ocr.ReadStatPercent(Load(GiantRhino), 2);
        Assert.NotNull(partial);
        Assert.True(partial!.Value.Current < partial.Value.Max);
    }

    [Fact]
    public void Ocr_reads_the_stone_counter_when_available()
    {
        var ocr = new OcrReader();
        if (!ocr.Available) return;
        var stones = ocr.ReadStoneCount(Load(GiantRhino));
        Assert.NotNull(stones);
        Assert.InRange(stones!.Value, 64_000, 65_000);
    }

    // Below 10,000 the game drops "10.0K/1" for the plain number "9,656/1"; the comma is a thousands
    // separator and was once parsed as a decimal point (9.656 -> "10 stones left").
    [Theory]
    [InlineData("9,656/1", 9656)]
    [InlineData("9.656/1", 9656)]
    [InlineData("9 ,656 / 1", 9656)]
    [InlineData("9656/1", 9656)]
    [InlineData("1,005/1", 1005)]
    [InlineData("656/1", 656)]
    [InlineData("7/1", 7)]
    [InlineData("0/1", 0)]
    [InlineData("10.0K/1", 10000)]
    [InlineData("64.6K/1", 64600)]
    [InlineData("64,6K/1", 64600)]
    [InlineData("1.2M/1", 1200000)]
    [InlineData("10.0/1", 10000)]
    public void Stone_counter_text_is_parsed_in_both_formats(string text, int expected)
    {
        Assert.Equal(expected, OcrReader.ParseStoneText(text));
    }

    [Fact]
    public void Stone_counter_uses_the_previous_reading_for_a_dropped_decimal()
    {
        Assert.Equal(63500, OcrReader.ParseStoneText("635K/1", 63600));
        Assert.Equal(9656, OcrReader.ParseStoneText("9,656/1", 10000));
    }

    // Live probe, 2026-11-03: a 17.4% cap pet (the case behind the original false "Max" report) on the
    // result screen. Infantry Health and Archer Lethality are 17.4%/17.4%; the rest are 13.4-14.1%.
    const string Pet174 = "pet-17-4-two-max-result-screen.png";

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(2, false)]
    [InlineData(3, false)]
    [InlineData(4, true)]
    [InlineData(5, false)]
    public void IsMaxedBar_on_a_17_4_percent_pet(int row, bool expected)
    {
        Assert.Equal(expected, Detector.IsMaxedBar(Load(Pet174), row));
    }

    [Fact]
    public void Result_screen_is_recognised()
    {
        var frame = Load(Pet174);
        Assert.True(Detector.HasResultButtons(frame));
        Assert.False(Detector.HasConfirmDialog(frame));
        Assert.False(Detector.HasGetMoreDialog(frame));
    }

    [Fact]
    public void Ocr_reads_17_4_percent_rows_when_available()
    {
        var ocr = new OcrReader();
        if (!ocr.Available) return;
        var frame = Load(Pet174);
        var maxed = ocr.ReadStatPercent(frame, 1);
        Assert.NotNull(maxed);
        Assert.Equal(17.4, maxed!.Value.Current, 1);
        Assert.Equal(17.4, maxed.Value.Max, 1);
        var partial = ocr.ReadStatPercent(frame, 0);
        Assert.NotNull(partial);
        Assert.True(partial!.Value.Current < partial.Value.Max);
    }

    [Fact]
    public void Priority_parsing_keeps_order_and_fills_missing_rows()
    {
        var stats = Stats.ParsePriority("1,4,2");
        Assert.Equal(new[] { 1, 4, 2, 0, 3, 5 }, stats.Select(stat => stat.Row));
    }
}
