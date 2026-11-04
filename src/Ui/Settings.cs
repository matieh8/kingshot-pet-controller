namespace Kingshot.Ui;

/// <summary>Plain key=value settings, stored in the same file the previous version used so nothing is lost.</summary>
public sealed class Settings
{
    public static readonly string Path = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KingshotPetController", "settings.ini");

    public int Mode { get; set; }
    public int Pets { get; set; } = 15;
    public int Delay { get; set; } = 100;
    public int Retries { get; set; } = 5;
    public int AdbRestartMinutes { get; set; } = 90;
    public int MinStones { get; set; }
    public int MaxRate { get; set; } = 4200;
    public string Language { get; set; } = "en";
    public bool Ocr { get; set; } = true;
    public bool Thumbnails { get; set; } = true;
    public string Adb { get; set; } = @"C:\LDPlayer\LDPlayer9\adb.exe";
    public string Device { get; set; } = "emulator-5554";
    public string TelegramToken { get; set; } = "";
    public string TelegramChat { get; set; } = "";
    public int TargetColor { get; set; } = 5;
    public int OverallTargetColor { get; set; } = 3;
    public string[] Priority { get; set; } = { "Infantry Health", "Archer Lethality", "Cavalry Lethality", "Archer Health", "Infantry Lethality", "Cavalry Health" };

    public static Settings Load()
    {
        var settings = new Settings();
        if (!File.Exists(Path))
        {
            // First run: follow the Windows display language.
            settings.Language = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("zh", StringComparison.OrdinalIgnoreCase) ? "zh" : "en";
            return settings;
        }
        var values = File.ReadAllLines(Path)
            .Select(line => line.Split('=', 2))
            .Where(parts => parts.Length == 2)
            .ToDictionary(parts => parts[0].Trim(), parts => parts[1]);

        int Int(string key, int fallback) => values.TryGetValue(key, out var text) && int.TryParse(text.Split('.')[0], out var value) ? value : fallback;
        string Str(string key, string fallback) => values.TryGetValue(key, out var text) ? text : fallback;

        settings.Mode = Int("mode", settings.Mode);
        settings.Pets = Int("pets", settings.Pets);
        settings.Delay = Int("delay", settings.Delay);
        settings.Retries = Int("retries", settings.Retries);
        settings.AdbRestartMinutes = Int("adbRestartMinutes", settings.AdbRestartMinutes);
        settings.MinStones = Int("minStones", settings.MinStones);
        settings.MaxRate = Int("maxRate", settings.MaxRate);
        settings.Language = Str("language", "en") == "zh" ? "zh" : "en";
        settings.Ocr = Str("ocr", "1") != "0";
        settings.Thumbnails = Str("thumbnails", "1") != "0";
        settings.Adb = Str("adb", settings.Adb);
        settings.Device = Str("device", settings.Device);
        if (settings.Adb.Contains("Netease\\MuMuPlayer", StringComparison.OrdinalIgnoreCase) && settings.Device.Equals("emulator-5554", StringComparison.OrdinalIgnoreCase))
            settings.Device = "127.0.0.1:16384";
        settings.TelegramToken = Str("telegramToken", "");
        settings.TelegramChat = Str("telegramChat", "");
        settings.TargetColor = Int("targetColor", settings.TargetColor);
        settings.OverallTargetColor = Int("overallTargetColor", settings.OverallTargetColor);
        var priority = Str("priority", "").Split(',', StringSplitOptions.RemoveEmptyEntries);
        if (priority.Length == settings.Priority.Length && priority.All(name => settings.Priority.Contains(name)))
            settings.Priority = priority;
        return settings;
    }

    public void Save()
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
        File.WriteAllLines(Path, new[]
        {
            $"mode={Mode}",
            $"pets={Pets}",
            $"delay={Delay}",
            $"retries={Retries}",
            $"adbRestartMinutes={AdbRestartMinutes}",
            $"minStones={MinStones}",
            $"maxRate={MaxRate}",
            $"language={Language}",
            $"ocr={(Ocr ? 1 : 0)}",
            $"thumbnails={(Thumbnails ? 1 : 0)}",
            $"adb={Adb}",
            $"device={Device}",
            $"telegramToken={TelegramToken}",
            $"telegramChat={TelegramChat}",
            $"targetColor={TargetColor}",
            $"overallTargetColor={OverallTargetColor}",
            $"priority={string.Join(',', Priority)}"
        });
    }
}
