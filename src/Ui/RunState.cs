namespace Kingshot.Ui;

/// <summary>Everything the dashboard shows, rebuilt from the controller's event stream.</summary>
public sealed class RunState
{
    public static readonly string[] StatNames = { "Infantry Lethality", "Infantry Health", "Cavalry Lethality", "Cavalry Health", "Archer Lethality", "Archer Health" };
    public static readonly string[] LevelNames = { "Grey", "Green", "Blue", "Purple", "Orange", "Red", "Max" };

    public bool Running;
    public bool Paused;
    public DateTime StartedUtc;
    public string Mode = "";
    public int TargetLevel = 6;            // index into LevelNames (priority threshold)

    public int[] Levels = { -1, -1, -1, -1, -1, -1 };
    public double?[] Percents = new double?[6];
    public double? Cap;
    public int TargetRow = -1;
    public string Phase = "";
    public string Pet = "";
    public string Target = "";
    public int PhaseIndex;
    public int PhasesTotal = 1;
    public int PetIndex = 1;
    public int PetsTotal = 1;
    public int[] PhaseRows = Array.Empty<int>();

    public int ProgressDone;
    public int ProgressTotal;

    public int Taps;                       // stone taps sent this run
    public int? StonesLeft;
    public int? StonesUsed;                // from the counter, when anchored
    public int? Drift;
    public int TapsAtPetStart;
    public readonly List<int> RateSamples = new();   // stones used at each tick, for the recent-rate figure

    public readonly List<string> Rolls = new();       // "Positive"/"Negative"/"Unknown", newest last
    public readonly Dictionary<string, int> Attempts = new();
    public readonly List<int> StonesPerDoneStat = new();
    public int Warnings;
    public string LastEvent = "";
    public Image? Thumbnail;

    public void Reset()
    {
        Running = false; Paused = false; StartedUtc = DateTime.UtcNow;
        Levels = new[] { -1, -1, -1, -1, -1, -1 }; Percents = new double?[6]; Cap = null; TargetRow = -1;
        Phase = ""; Pet = ""; Target = ""; PhaseIndex = 0; PhasesTotal = 1; PetIndex = 1; PetsTotal = 1; PhaseRows = Array.Empty<int>();
        ProgressDone = ProgressTotal = 0; Taps = 0; StonesLeft = null; StonesUsed = null; Drift = null; TapsAtPetStart = 0;
        RateSamples.Clear(); Rolls.Clear(); Attempts.Clear(); StonesPerDoneStat.Clear(); Warnings = 0; LastEvent = "";
        Thumbnail?.Dispose(); Thumbnail = null;
    }

    public TimeSpan Elapsed => StartedUtc == default ? TimeSpan.Zero : DateTime.UtcNow - StartedUtc;

    /// <summary>
    /// Stones used this run. Taps are exact per stone; the on-screen counter only moves in steps of
    /// 100, so it anchors the figure (shown as a note and a drift warning) rather than replacing it.
    /// </summary>
    public int Used => Taps;

    public double RatePerHour => Elapsed.TotalHours <= 0 ? 0 : Used / Elapsed.TotalHours;

    public TimeSpan? Eta => ProgressTotal > 0 && ProgressDone > 0 && Running
        ? TimeSpan.FromSeconds(Elapsed.TotalSeconds / ProgressDone * (ProgressTotal - ProgressDone))
        : null;

    public double? AverageStonesPerStat => StonesPerDoneStat.Count == 0 ? null : StonesPerDoneStat.Average();

    public int StonesThisPet => Math.Max(0, Taps - TapsAtPetStart);

    /// <summary>Dots filled for a pet in the chain map: 3 for finished pets, live count for the current one.</summary>
    public int DotsFor(int pet, int phase)
    {
        if (phase < PhaseIndex) return PhaseRows.Length == 0 ? 3 : PhaseRows.Length;
        if (phase > PhaseIndex) return 0;
        if (pet < PetIndex) return PhaseRows.Length == 0 ? 3 : PhaseRows.Length;
        if (pet > PetIndex) return 0;
        return PhaseRows.Count(row => row >= 0 && row < 6 && Levels[row] >= TargetLevel);
    }

    public static int LevelIndex(string? name) => Array.IndexOf(LevelNames, name ?? "");
}
