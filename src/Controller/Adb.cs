using System.Diagnostics;
using System.Text;

namespace Kingshot.Controller;

/// <summary>
/// Thin ADB client tuned for speed: the device is verified once and only re-verified after a
/// failure, screenshots use the raw (uncompressed) screencap format fetched straight from the adb
/// server's socket (an adb.exe process per capture is only the fallback), and taps go through one
/// long-lived "adb shell" session instead of a new process per tap.
/// </summary>
public sealed class AdbClient : IDisposable
{
    const string KingshotPackage = "com.abc.defense2";
    const string KingshotActivity = "com.unity3d.player.MyMainPlayerActivity";

    readonly string adbPath;
    readonly Log log;
    Process? shell;
    readonly object shellLock = new();
    bool deviceVerified;
    bool rawCaptureSupported = true;
    bool socketCaptureSupported = true;
    int socketFailures;
    int lastRawLength;

    public string Device { get; private set; }
    public DateTime LastRestartUtc { get; private set; } = DateTime.UtcNow;
    public int RestartMinutes { get; init; } = 90;

    /// <summary>Real screen size, learned from the first capture; taps are scaled from 540x960 to it.</summary>
    public int DeviceWidth { get; private set; }
    public int DeviceHeight { get; private set; }

    /// <summary>How the last screenshot travelled; shown by the probe.</summary>
    public string CaptureTransport { get; private set; } = "adb.exe process";

    public AdbClient(string adbPath, string device, Log log)
    {
        this.adbPath = adbPath;
        Device = device;
        this.log = log;
    }

    // ------------------------------------------------------------------ process helpers

    public string Run(string arguments, int timeoutMs = 10000)
    {
        var psi = new ProcessStartInfo(adbPath, arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        using var process = Process.Start(psi) ?? throw new InvalidOperationException($"Could not start ADB at: {adbPath}");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(timeoutMs))
        {
            try { process.Kill(true); } catch { }
            return "";
        }
        return output.GetAwaiter().GetResult();
    }

    byte[] RunBinary(string arguments, out string errorOutput, int timeoutMs = 15000)
    {
        var psi = new ProcessStartInfo(adbPath, arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        using var process = Process.Start(psi) ?? throw new InvalidOperationException($"Could not start ADB at: {adbPath}");
        using var output = new MemoryStream();
        var errorTask = process.StandardError.ReadToEndAsync();
        var copy = process.StandardOutput.BaseStream.CopyToAsync(output);
        if (!process.WaitForExit(timeoutMs))
        {
            try { process.Kill(true); } catch { }
            errorOutput = "timeout";
            return Array.Empty<byte>();
        }
        copy.GetAwaiter().GetResult();
        errorOutput = errorTask.GetAwaiter().GetResult();
        return output.ToArray();
    }

    // ------------------------------------------------------------------ device management

    public List<string> OnlineDevices()
    {
        return Run("devices").Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Trim().Split('\t', StringSplitOptions.RemoveEmptyEntries))
            .Where(parts => parts.Length >= 2 && parts[1].Trim() == "device")
            .Select(parts => parts[0].Trim())
            .ToList();
    }

    /// <summary>Verifies the device once; later calls are free until a capture or tap fails.</summary>
    public bool EnsureDevice(bool force = false)
    {
        if (deviceVerified && !force) return true;
        var devices = OnlineDevices();
        if (!devices.Contains(Device, StringComparer.OrdinalIgnoreCase))
        {
            if (Device.Contains(':') || adbPath.Contains("MuMuPlayer", StringComparison.OrdinalIgnoreCase))
            {
                Run($"connect {(Device.Contains(':') ? Device : "127.0.0.1:16384")}");
                devices = OnlineDevices();
            }
        }
        if (devices.Contains(Device, StringComparer.OrdinalIgnoreCase))
        {
            deviceVerified = true;
            return true;
        }
        if (devices.Count == 0)
        {
            deviceVerified = false;
            return false;
        }
        log.Warn($"ADB device changed from '{Device}' to '{devices[0]}'.");
        Device = devices[0];
        deviceVerified = true;
        CloseShell();
        return true;
    }

    public void RequireDevice()
    {
        if (!EnsureDevice()) throw new InvalidOperationException("No online emulator device was found through ADB.");
    }

    public void MaybeRestartServer()
    {
        if ((DateTime.UtcNow - LastRestartUtc).TotalMinutes < RestartMinutes) return;
        log.Info($"Restarting ADB server after {RestartMinutes} minutes.");
        CloseShell();
        Run("kill-server");
        Run("start-server");
        socketCaptureSupported = true;
        socketFailures = 0;
        if (Device.Contains(':')) Run($"connect {Device}");
        else if (adbPath.Contains("MuMuPlayer", StringComparison.OrdinalIgnoreCase)) Run("connect 127.0.0.1:16384");
        for (var attempt = 0; attempt < 30; attempt++)
        {
            if (EnsureDevice(force: true))
            {
                LastRestartUtc = DateTime.UtcNow;
                LaunchKingshot();
                log.Info("ADB server restarted and emulator is online.");
                return;
            }
            if (attempt == 5) Run("reconnect device");
            Thread.Sleep(1000);
        }
        throw new InvalidOperationException("ADB restarted, but no online emulator device was found.");
    }

    public void LaunchKingshot()
    {
        for (var attempt = 1; attempt <= 5; attempt++)
        {
            log.Info($"Launching Kingshot ({attempt}/5).");
            Run($"-s {Device} shell am start -W -n {KingshotPackage}/{KingshotActivity}", 15000);
            Thread.Sleep(2000);
            if (IsKingshotForeground())
            {
                log.Info("Kingshot is in the foreground.");
                return;
            }
        }
        throw new InvalidOperationException("Kingshot did not reach the foreground; refusing to process the current screen.");
    }

    public bool IsKingshotForeground()
    {
        var output = Run($"-s {Device} shell dumpsys activity activities");
        return output.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Any(line => line.Contains(KingshotPackage, StringComparison.OrdinalIgnoreCase)
                && (line.Contains("ResumedActivity", StringComparison.OrdinalIgnoreCase) || line.Contains("topResumedActivity", StringComparison.OrdinalIgnoreCase)));
    }

    // ------------------------------------------------------------------ capture

    public Frame Capture()
    {
        MaybeRestartServer();
        RequireDevice();
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var frame = rawCaptureSupported ? CaptureRaw() : null;
            if (frame is null)
            {
                if (rawCaptureSupported)
                {
                    log.Warn("Raw screencap unavailable; falling back to PNG captures.");
                    rawCaptureSupported = false;
                }
                frame = CapturePng();
            }
            if (frame is not null)
            {
                if (frame.Width != DeviceWidth || frame.Height != DeviceHeight)
                {
                    DeviceWidth = frame.Width;
                    DeviceHeight = frame.Height;
                    var ratio = frame.Width / (double)frame.Height;
                    if (Math.Abs(ratio - 9.0 / 16.0) > 0.01)
                        log.Warn($"Emulator screen is {frame.Width}x{frame.Height}; the controller expects a 9:16 portrait screen (540x960 recommended). Detection and taps may be off.");
                    else if (frame.Width != Frame.LogicalWidth)
                        log.Info($"Emulator screen is {frame.Width}x{frame.Height}; taps are scaled from 540x960.");
                }
                return frame;
            }
            deviceVerified = false;
            Thread.Sleep(250);
            if (!EnsureDevice(force: true)) break;
        }
        throw new InvalidOperationException($"ADB screenshot failed for device '{Device}'.");
    }

    Frame? CaptureRaw()
    {
        if (socketCaptureSupported)
        {
            var viaSocket = AdbSocket.Screencap(Device, AdbSocket.DefaultPort, lastRawLength, out var rawLength);
            if (viaSocket is not null)
            {
                socketFailures = 0;
                lastRawLength = rawLength;
                CaptureTransport = "adb server socket";
                return viaSocket;
            }
        }
        var bytes = RunBinary($"-s {Device} exec-out screencap", out _);
        var frame = bytes.Length < 16 ? null : Frame.FromRawScreencap(bytes);
        if (frame is not null)
        {
            CaptureTransport = "adb.exe process";
            // The process path works where the socket did not: after a few such captures stop trying it.
            if (socketCaptureSupported && ++socketFailures >= 3)
            {
                socketCaptureSupported = false;
                log.Warn("Direct ADB server captures are not working here; using one adb.exe process per capture (slower).");
            }
        }
        return frame;
    }

    Frame? CapturePng()
    {
        var bytes = RunBinary($"-s {Device} exec-out screencap -p", out var error);
        var start = FindPngStart(bytes);
        if (start < 0)
        {
            log.Warn("ADB returned no PNG screenshot." + (string.IsNullOrWhiteSpace(error) ? "" : " " + error.Trim()));
            return null;
        }
        try
        {
            return Frame.FromPng(start == 0 ? bytes : bytes[start..]);
        }
        catch (ArgumentException)
        {
            log.Warn("ADB returned an incomplete PNG screenshot.");
            return null;
        }
    }

    static int FindPngStart(byte[] bytes)
    {
        for (var index = 0; index <= bytes.Length - 4; index++)
            if (bytes[index] == 0x89 && bytes[index + 1] == 0x50 && bytes[index + 2] == 0x4E && bytes[index + 3] == 0x47)
                return index;
        return -1;
    }

    // ------------------------------------------------------------------ input

    public void Tap(int x, int y)
    {
        // Workflow coordinates are in the 540x960 reference frame; the device may be larger.
        if (DeviceWidth > 0 && DeviceHeight > 0)
        {
            x = (int)Math.Round(x * DeviceWidth / (double)Frame.LogicalWidth);
            y = (int)Math.Round(y * DeviceHeight / (double)Frame.LogicalHeight);
        }
        lock (shellLock)
        {
            for (var attempt = 0; attempt < 2; attempt++)
            {
                try
                {
                    var process = shell ?? OpenShell();
                    process.StandardInput.Write($"input tap {x} {y}; echo __TAP_DONE__\n");
                    process.StandardInput.Flush();
                    if (WaitForMarker(process, "__TAP_DONE__", 5000)) return;
                    log.Warn("Tap shell did not acknowledge; restarting the shell session.");
                }
                catch (Exception error)
                {
                    log.Warn("Tap shell failed: " + error.Message);
                }
                CloseShell();
                deviceVerified = false;
                EnsureDevice(force: true);
            }
        }
        // Last resort: one-off process, the slow but reliable path.
        Run($"-s {Device} shell input tap {x} {y}");
    }

    Process OpenShell()
    {
        var psi = new ProcessStartInfo(adbPath, $"-s {Device} shell")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false)
        };
        shell = Process.Start(psi) ?? throw new InvalidOperationException("Could not open an ADB shell.");
        shell.BeginErrorReadLine();
        return shell;
    }

    static bool WaitForMarker(Process process, string marker, int timeoutMs)
    {
        var reader = process.StandardOutput;
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        var buffer = new StringBuilder();
        var chunk = new char[256];
        while (DateTime.UtcNow < deadline)
        {
            if (process.HasExited) return false;
            var readTask = reader.ReadAsync(chunk, 0, chunk.Length);
            if (!readTask.Wait(Math.Max(1, (int)(deadline - DateTime.UtcNow).TotalMilliseconds))) return false;
            if (readTask.Result <= 0) return false;
            buffer.Append(chunk, 0, readTask.Result);
            if (buffer.ToString().Contains(marker)) return true;
        }
        return false;
    }

    void CloseShell()
    {
        if (shell is null) return;
        try { if (!shell.HasExited) shell.Kill(true); } catch { }
        shell.Dispose();
        shell = null;
    }

    public void Dispose() => CloseShell();
}
