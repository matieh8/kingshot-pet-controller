namespace Kingshot.Controller;

public enum Mode { Priority, Sequence, Promote, PromoteThree }

public sealed class Options
{
    public string AdbPath { get; set; } = @"C:\LDPlayer\LDPlayer9\adb.exe";
    public string Device { get; set; } = "emulator-5554";
    public int TransitionDelayMs { get; set; } = 100;
    public int UnknownRetries { get; set; } = 5;
    public int AdbRestartMinutes { get; set; } = 90;
    public int Pets { get; set; } = 15;
    public int MinStones { get; set; }
    /// <summary>Upper bound on stones per hour; 0 = as fast as the game allows.</summary>
    public int MaxRate { get; set; } = 4200;
    public bool Ocr { get; set; } = true;
    public bool Json { get; set; }
    /// <summary>Capture one frame, report what the detector and OCR see, and exit without tapping.</summary>
    public bool Probe { get; set; }
    /// <summary>Find an emulator's adb and device, print the result, and exit.</summary>
    public bool Detect { get; set; }
    /// <summary>Emit a downscaled JPEG of the latest frame (with detection boxes) about once a second.</summary>
    public bool Thumbnails { get; set; }
    /// <summary>Process id of the UI that launched us; the controller stops when it disappears.</summary>
    public int ParentPid { get; set; }
    public string TelegramToken { get; set; } = "";
    public string TelegramChatId { get; set; } = "";
    public Level TargetColor { get; set; } = Level.Red;
    public Level OverallTargetColor { get; set; } = Level.Purple;
    public Stat[] Priority { get; set; } = Stats.ParsePriority("1,4,2,5,0,3");
    public Mode Mode { get; set; } = Mode.Priority;
    public string DataDirectory { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KingshotPetController");

    /// <summary>Tasks to run, in priority order: "pet,watchdog:600" (id, optional repeat interval in seconds).</summary>
    public string Tasks { get; set; } = "pet";

    public string LogDirectory => Path.Combine(DataDirectory, "logs");
    public string DiagnosticsDirectory => Path.Combine(DataDirectory, "diagnostics");
    public string CapturesDirectory => Path.Combine(DataDirectory, "captures");

    public static Options Parse(string[] args)
    {
        var options = new Options();
        string Get(string name, string fallback)
        {
            var prefix = name + "=";
            var value = args.FirstOrDefault(arg => arg.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
            return value is null ? fallback : value[prefix.Length..].Trim('"');
        }
        int GetInt(string name, int fallback, int min, int max)
            => int.TryParse(Get(name, fallback.ToString()), out var value) ? Math.Clamp(value, min, max) : fallback;
        bool Has(string flag) => args.Contains(flag, StringComparer.OrdinalIgnoreCase);

        options.AdbPath = Get("--adb", options.AdbPath);
        options.Device = Get("--device", options.Device);
        options.TransitionDelayMs = GetInt("--delay", 100, 0, 5000);
        options.UnknownRetries = GetInt("--unknown-retries", 5, 1, 50);
        options.AdbRestartMinutes = GetInt("--adb-restart-minutes", 90, 15, 1440);
        options.Pets = GetInt("--pets", 15, 1, 50);
        options.MinStones = GetInt("--min-stones", 0, 0, 10_000_000);
        options.MaxRate = GetInt("--max-rate", 4200, 0, 100_000);
        options.Ocr = !Has("--no-ocr");
        options.Json = Has("--json");
        options.Probe = Has("--probe");
        options.Detect = Has("--detect");
        options.Thumbnails = Has("--thumbnails");
        options.ParentPid = GetInt("--parent", 0, 0, int.MaxValue);
        options.TelegramToken = Environment.GetEnvironmentVariable("KINGSHOT_TELEGRAM_TOKEN") ?? Get("--telegram-token", "");
        options.TelegramChatId = Get("--telegram-chat", "");
        options.TargetColor = Stats.ParseLevel(Get("--target-color", "Red"), Level.Red);
        options.OverallTargetColor = Stats.ParseLevel(Get("--overall-target-color", "Purple"), Level.Purple);
        options.Priority = Stats.ParsePriority(Get("--priority", "1,4,2,5,0,3"));
        options.DataDirectory = Get("--data-dir", options.DataDirectory);
        options.Tasks = Get("--tasks", options.Tasks);
        options.Mode = Has("--promote") ? Mode.Promote
            : Has("--promote-three") ? Mode.PromoteThree
            : Has("--sequence") ? Mode.Sequence
            : Mode.Priority;
        return options;
    }
}
