using System.Diagnostics;
using System.Text.Json;

namespace Kingshot.Ui;

public sealed record ControllerEvent(string Type, JsonElement Data)
{
    public bool Has(string name) => Data.TryGetProperty(name, out var value) && value.ValueKind is not JsonValueKind.Null and not JsonValueKind.Undefined;
    public string? Str(string name) => Data.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    public int Int(string name) => Data.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : 0;
    public double Double(string name) => Data.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetDouble() : 0;
    public bool Bool(string name) => Data.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
    public string?[]? StringArray(string name) => Data.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array ? value.EnumerateArray().Select(item => item.ValueKind == JsonValueKind.String ? item.GetString() : null).ToArray() : null;
    public int[]? IntArray(string name) => Data.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array ? value.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.Number).Select(item => item.GetInt32()).ToArray() : null;
    public double?[]? DoubleArray(string name) => Data.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array ? value.EnumerateArray().Select(item => item.ValueKind == JsonValueKind.Number ? item.GetDouble() : (double?)null).ToArray() : null;
}

/// <summary>Launches the controller, parses its JSON event stream, and stops it gracefully.</summary>
public sealed class ControllerProcess
{
    Process? process;
    public bool Running => process is not null && !process.HasExited;
    public event Action<ControllerEvent>? EventReceived;
    public event Action<string>? RawLine;
    public event Action<int>? Exited;

    public static string FindExecutable()
    {
        var candidates = new List<string>
        {
            Path.Combine(AppContext.BaseDirectory, "KingshotPetController.exe"),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "Controller", "KingshotPetController.exe")),
        };
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            candidates.Add(Path.Combine(directory.FullName, "dist", "KingshotPetController.exe"));
        return candidates.FirstOrDefault(File.Exists) ?? candidates[0];
    }

    public void Start(string exe, string arguments, string telegramToken, Action<Action> invoke)
    {
        if (Running) return;
        var psi = new ProcessStartInfo(exe, arguments)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetDirectoryName(exe)!
        };
        // The token travels through the environment, not the command line, so it never shows in a process list.
        psi.Environment["KINGSHOT_TELEGRAM_TOKEN"] = telegramToken;
        process = new Process { StartInfo = psi, EnableRaisingEvents = true };
        process.OutputDataReceived += (_, e) => { if (e.Data is not null) invoke(() => Handle(e.Data)); };
        process.ErrorDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) invoke(() => RawLine?.Invoke("stderr: " + e.Data)); };
        var current = process;
        process.Exited += (_, _) => invoke(() =>
        {
            var code = 0;
            try { code = current.ExitCode; } catch { }
            if (process == current) process = null;
            Exited?.Invoke(code);
        });
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
    }

    void Handle(string line)
    {
        if (line.StartsWith('{'))
        {
            try
            {
                using var document = JsonDocument.Parse(line);
                var root = document.RootElement.Clone();
                var type = root.TryGetProperty("t", out var t) ? t.GetString() ?? "log" : "log";
                EventReceived?.Invoke(new ControllerEvent(type, root));
                return;
            }
            catch (JsonException) { }
        }
        RawLine?.Invoke(line);
    }

    /// <summary>Sends one command line ("pause", "resume", "stop") to the controller's stdin.</summary>
    public async Task SendAsync(string command)
    {
        var current = process;
        if (current is null) return;
        try
        {
            await current.StandardInput.WriteLineAsync(command);
            await current.StandardInput.FlushAsync();
        }
        catch { }
    }

    /// <summary>Asks the controller to finish its current step; kills it if it has not exited in time.</summary>
    public async Task StopAsync(int graceMs = 12000)
    {
        var current = process;
        if (current is null) return;
        await SendAsync("stop");
        var deadline = DateTime.UtcNow.AddMilliseconds(graceMs);
        while (!current.HasExited && DateTime.UtcNow < deadline)
            await Task.Delay(200);
        if (!current.HasExited)
        {
            try { current.Kill(true); } catch { }
        }
    }

    public void Kill()
    {
        var current = process;
        if (current is null) return;
        try { if (!current.HasExited) current.Kill(true); } catch { }
    }
}
