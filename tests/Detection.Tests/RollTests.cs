using Kingshot.Controller;
using Xunit;

namespace Detection.Tests;

/// <summary>
/// Telling one roll from the next on the result screen, and the stone-floor check cadence. Frames
/// are live captures from 2026-12-01: "idle" a/b are the same roll about two seconds apart (the pet
/// and the MAX bar have moved between them), "roll" a/b are consecutive rolls on one pet.
/// </summary>
public class RollTests
{
    static Frame Load(string name) => Frame.FromFile(Path.Combine(AppContext.BaseDirectory, "fixtures", name));

    [Fact]
    public void The_same_roll_matches_even_though_the_screen_keeps_animating()
    {
        var a = Load("result-idle-a.png");
        var b = Load("result-idle-b.png");
        Assert.True(Detector.HasResultButtons(a));
        // The whole-region comparison the retry check used to rely on never matches on a live screen.
        Assert.False(a.SameRegion(b, 250, 240, 535, 700));
        Assert.True(Detector.SameRoll(a, b));
        Assert.True(Detector.RollDifference(a, b) <= 5);
    }

    [Fact]
    public void A_new_roll_is_told_apart()
    {
        var a = Load("result-roll-a.png");
        var b = Load("result-roll-b.png");
        Assert.True(Detector.HasResultButtons(a));
        Assert.True(Detector.HasResultButtons(b));
        Assert.False(Detector.SameRoll(a, b));
        Assert.True(Detector.RollDifference(a, b) > 300);
        Assert.False(Detector.SameRoll(Load("result-idle-a.png"), a));
    }

    [Fact]
    public void A_frame_matches_itself_and_sizes_must_agree()
    {
        var a = Load("result-roll-a.png");
        Assert.Equal(0, Detector.RollDifference(a, a));
        Assert.False(Detector.SameRoll(a, new Frame(100, 100, new byte[100 * 100 * 4])));
    }

    [Theory]
    [InlineData(null, 3640, 20)]   // counter not read yet
    [InlineData(3747, 0, 20)]      // no floor set
    [InlineData(64600, 3640, 20)]  // far from the floor
    [InlineData(3680, 3640, 20)]
    [InlineData(3660, 3640, 10)]
    [InlineData(3645, 3640, 2)]
    [InlineData(3642, 3640, 1)]
    [InlineData(3641, 3640, 1)]
    [InlineData(3640, 3640, 1)]
    [InlineData(3600, 3640, 1)]    // already below
    public void Stone_counter_is_read_more_often_near_the_floor(int? lastReading, int floor, int expected)
    {
        Assert.Equal(expected, Runner.StoneCheckInterval(lastReading, floor));
    }

    [Fact]
    public void Checking_at_that_cadence_never_runs_past_the_floor()
    {
        // Worst case: every attempt spends a stone. Read the counter on the schedule and stop at the floor.
        foreach (var start in new[] { 3747, 3661, 3645, 3641, 9000 })
        {
            const int floor = 3640;
            var stones = start;
            var lastReading = start;
            var sinceCheck = 0;
            while (true)
            {
                if (sinceCheck >= Runner.StoneCheckInterval(lastReading, floor))
                {
                    lastReading = stones;
                    sinceCheck = 0;
                    if (lastReading <= floor) break;
                }
                stones--;
                sinceCheck++;
            }
            Assert.Equal(floor, stones);
        }
    }
}
