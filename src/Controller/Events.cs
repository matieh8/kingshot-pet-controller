using System.Text.Json;

namespace Kingshot.Controller;

/// <summary>
/// Structured event output. In JSON mode every line on stdout is one JSON object the UI can parse
/// without guessing at prefixes; in plain mode the same events print as readable text. Every event
/// is also appended to a log file for post-mortems.
/// </summary>
public sealed class Log : IDisposable
{
    static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    readonly bool json;
    readonly StreamWriter? file;
    readonly object gate = new();

    public string? FilePath { get; }

    public Log(bool json, string? logDirectory)
    {
        this.json = json;
        if (logDirectory is null) return;
        try
        {
            Directory.CreateDirectory(logDirectory);
            FilePath = Path.Combine(logDirectory, $"run-{DateTime.Now:yyyyMMdd-HHmmss}.log");
            file = new StreamWriter(FilePath, append: false) { AutoFlush = true };
            TrimOldLogs(logDirectory, keep: 30);
        }
        catch
        {
            file = null;
        }
    }

    static void TrimOldLogs(string directory, int keep)
    {
        foreach (var old in new DirectoryInfo(directory).GetFiles("run-*.log").OrderByDescending(f => f.Name).Skip(keep))
            try { old.Delete(); } catch { }
    }

    public void Info(string message) => Emit(new { t = "log", lvl = "info", msg = message }, message);
    public void Warn(string message) => Emit(new { t = "log", lvl = "warn", msg = message }, "WARN: " + message);
    public void Error(string message) => Emit(new { t = "log", lvl = "error", msg = message }, "ERROR: " + message);

    public void Stone(string action) => Emit(new { t = "stone", action }, $"STONE_CONSUMED {action}");

    public void Status(string? phase = null, string? pet = null, string? target = null, int? targetRow = null,
        int? phaseIndex = null, int? phasesTotal = null, int? petIndex = null, int? petsTotal = null, int[]? phaseRows = null)
        => Emit(new { t = "status", phase, pet, target, targetRow, phaseIndex, phasesTotal, petIndex, petsTotal, phaseRows },
            $"[status] phase={phase} pet={pet} target={target}");

    public void Paused(bool paused) => Emit(new { t = "paused", paused }, paused ? "Paused at a safe point." : "Resumed.");

    public void Progress(int done, int total) => Emit(new { t = "progress", done, total }, $"[progress] {done}/{total}");

    /// <summary>Stone counter read from the screen: current count, stones used since the run started (from the counter), taps sent, and the drift between the two.</summary>
    public void Stones(int count, int? used, int taps, int? drift)
        => Emit(new { t = "stones", count, used, taps, drift }, $"[stones] {count:N0} left" + (used is null ? "" : $", {used:N0} used (taps {taps}, drift {drift:+#;-#;0})"));

    public void Detected(string emulator, string adbPath, string device, bool online, string note)
        => Emit(new { t = "detected", emulator, adbPath, device, online, note }, $"[detected] {emulator}: {adbPath} device {device} ({(online ? "online" : "offline")}) - {note}");

    public void Frame(string jpegBase64, int width, int height) => Emit(new { t = "frame", jpeg = jpegBase64, width, height }, "[frame]");

    public void Attempt(string stat, int attempts, Sign sign, Sign overall)
        => Emit(new { t = "attempt", stat, attempts, sign = sign.ToString(), overall = overall.ToString() }, $"  Attempt {attempts} for {stat}: stat result {sign}; overall result {overall}");

    public void StatDone(string stat, int attempts, Level level)
        => Emit(new { t = "statDone", stat, attempts, level = level.ToString() }, $"  {stat} reached {level} after {attempts} attempts.");

    public void Levels(Stat[] stats, Level[] levels, double?[]? percents = null, double? cap = null)
    {
        var text = string.Join(" | ", stats.OrderBy(stat => stat.Row).Select(stat => $"{stat.Name}: {levels[stat.Row]}"));
        Emit(new { t = "levels", levels = levels.Select(level => level.ToString()).ToArray(), percents, cap, msg = text }, text);
    }

    /// <summary>Scheduler state for one task: started, done, finished, failed, dropped or waiting. <paramref name="nextInSeconds"/> is when it runs again.</summary>
    public void TaskState(string id, string state, int? nextInSeconds = null, int? run = null)
        => Emit(new { t = "task", id, state, nextInSeconds, run },
            $"[task] {id} {state}" + (run is null ? "" : $" (run {run})") + (nextInSeconds is null ? "" : $", next in {nextInSeconds} s"));

    public void Finished(string message, bool success) => Emit(new { t = "finished", success, msg = message }, message);

    void Emit(object payload, string plain)
    {
        var line = json ? JsonSerializer.Serialize(payload, JsonOptions) : plain;
        lock (gate)
        {
            Console.Out.WriteLine(line);
            Console.Out.Flush();
            file?.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {plain}");
        }
    }

    public void Dispose() => file?.Dispose();
}

/// <summary>Saves frames the detector could not make sense of, so thresholds can be tuned offline.</summary>
public sealed class Diagnostics
{
    readonly string? directory;
    readonly Log log;
    int saved;

    public Diagnostics(string? directory, Log log)
    {
        this.directory = directory;
        this.log = log;
    }

    public string? Save(Frame frame, string reason)
    {
        if (directory is null) return null;
        try
        {
            Directory.CreateDirectory(directory);
            if (saved == 0) Trim();
            var safe = string.Concat(reason.Select(c => char.IsLetterOrDigit(c) ? c : '-'));
            var path = Path.Combine(directory, $"{DateTime.Now:yyyyMMdd-HHmmss-fff}-{safe}.png");
            frame.Save(path);
            saved++;
            log.Info($"Saved diagnostic frame: {Path.GetFileName(path)}");
            return path;
        }
        catch (Exception error)
        {
            log.Warn("Could not save diagnostic frame: " + error.Message);
            return null;
        }
    }

    void Trim()
    {
        foreach (var old in new DirectoryInfo(directory!).GetFiles("*.png").OrderByDescending(f => f.Name).Skip(200))
            try { old.Delete(); } catch { }
    }
}
