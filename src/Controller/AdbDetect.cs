using System.Diagnostics;

namespace Kingshot.Controller;

/// <summary>
/// Finds an emulator's adb.exe and a live device without the user typing paths. Candidates come
/// from running emulator processes, well-known install folders and the Android SDK; each is tried
/// with its emulator's usual connect address until one lists an online device.
/// </summary>
public static class AdbDetect
{
    public sealed record Candidate(string Emulator, string AdbPath, string[] ConnectAddresses);
    public sealed record Result(string Emulator, string AdbPath, string Device, bool Online, string Note);

    static string Pf => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
    static string Pf86 => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
    static string Local => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    // Process name -> emulator, relative adb paths tried from the process's folder upwards, connect addresses.
    static readonly (string Process, string Emulator, string[] AdbRelative, string[] Connect)[] ByProcess =
    {
        ("MuMuPlayer", "MuMu Player", new[] { "adb.exe", @"nx_main\adb.exe", @"..\nx_main\adb.exe", @"shell\adb.exe" }, new[] { "127.0.0.1:16384", "127.0.0.1:7555" }),
        ("MuMuNxDevice", "MuMu Player", new[] { "adb.exe", @"..\nx_main\adb.exe" }, new[] { "127.0.0.1:16384", "127.0.0.1:7555" }),
        ("NemuPlayer", "MuMu Player 6", new[] { "adb.exe", @"..\..\vmonitor\bin\adb_server.exe" }, new[] { "127.0.0.1:7555" }),
        ("dnplayer", "LDPlayer", new[] { "adb.exe" }, new[] { "emulator-5554", "127.0.0.1:5555" }),
        ("LDPlayer", "LDPlayer", new[] { "adb.exe" }, new[] { "emulator-5554", "127.0.0.1:5555" }),
        ("HD-Player", "BlueStacks", new[] { "HD-Adb.exe", "adb.exe" }, new[] { "127.0.0.1:5555", "127.0.0.1:5565" }),
        ("Nox", "Nox Player", new[] { "nox_adb.exe", "adb.exe" }, new[] { "127.0.0.1:62001", "127.0.0.1:62025" }),
        ("MEmu", "MEmu", new[] { "adb.exe" }, new[] { "127.0.0.1:21503" }),
    };

    static IEnumerable<Candidate> KnownFolders()
    {
        yield return new("MuMu Player", Path.Combine(Pf, @"Netease\MuMuPlayer\nx_main\adb.exe"), new[] { "127.0.0.1:16384", "127.0.0.1:7555" });
        yield return new("MuMu Player", Path.Combine(Pf, @"Netease\MuMuPlayer-12.0\shell\adb.exe"), new[] { "127.0.0.1:16384", "127.0.0.1:7555" });
        yield return new("MuMu Player", Path.Combine(Pf, @"Netease\MuMu Player 12\shell\adb.exe"), new[] { "127.0.0.1:16384" });
        yield return new("MuMu Player", Path.Combine(Pf86, @"Netease\MuMuPlayer\nx_main\adb.exe"), new[] { "127.0.0.1:16384", "127.0.0.1:7555" });
        yield return new("MuMu Player", @"C:\Program Files\MuMuPlayer\nx_main\adb.exe", new[] { "127.0.0.1:16384" });
        yield return new("MuMu Player 6", Path.Combine(Pf86, @"Nemu\vmonitor\bin\adb_server.exe"), new[] { "127.0.0.1:7555" });
        yield return new("LDPlayer", @"C:\LDPlayer\LDPlayer9\adb.exe", new[] { "emulator-5554", "127.0.0.1:5555" });
        yield return new("LDPlayer", @"C:\LDPlayer\LDPlayer4.0\adb.exe", new[] { "emulator-5554", "127.0.0.1:5555" });
        yield return new("LDPlayer", @"D:\LDPlayer\LDPlayer9\adb.exe", new[] { "emulator-5554", "127.0.0.1:5555" });
        yield return new("LDPlayer", @"C:\leidian\LDPlayer9\adb.exe", new[] { "emulator-5554", "127.0.0.1:5555" });
        yield return new("LDPlayer", @"D:\leidian\LDPlayer9\adb.exe", new[] { "emulator-5554", "127.0.0.1:5555" });
        yield return new("BlueStacks", Path.Combine(Pf, @"BlueStacks_nxt\HD-Adb.exe"), new[] { "127.0.0.1:5555", "127.0.0.1:5565" });
        yield return new("Nox Player", Path.Combine(Pf86, @"Nox\bin\nox_adb.exe"), new[] { "127.0.0.1:62001" });
        yield return new("Nox Player", Path.Combine(Pf, @"Nox\bin\nox_adb.exe"), new[] { "127.0.0.1:62001" });
        yield return new("MEmu", Path.Combine(Pf, @"Microvirt\MEmu\adb.exe"), new[] { "127.0.0.1:21503" });
        yield return new("Android SDK", Path.Combine(Local, @"Android\Sdk\platform-tools\adb.exe"), new[] { "emulator-5554" });
        yield return new("Android SDK", Path.Combine(Pf, @"Android\platform-tools\adb.exe"), new[] { "emulator-5554" });
    }

    /// <summary>All adb candidates, running emulators first, then known folders, then whatever is on PATH.</summary>
    public static List<Candidate> Candidates()
    {
        var list = new List<Candidate>();
        void Add(Candidate candidate)
        {
            if (File.Exists(candidate.AdbPath) && list.All(existing => !existing.AdbPath.Equals(candidate.AdbPath, StringComparison.OrdinalIgnoreCase)))
                list.Add(candidate);
        }

        foreach (var process in Process.GetProcesses())
        {
            foreach (var (name, emulator, relatives, connect) in ByProcess)
            {
                if (!process.ProcessName.StartsWith(name, StringComparison.OrdinalIgnoreCase)) continue;
                string? folder = null;
                try { folder = Path.GetDirectoryName(process.MainModule?.FileName); } catch { }
                if (folder is null) continue;
                for (var dir = new DirectoryInfo(folder); dir is not null; dir = dir.Parent)
                {
                    foreach (var relative in relatives)
                        Add(new Candidate(emulator, Path.GetFullPath(Path.Combine(dir.FullName, relative)), connect));
                    if (dir.Parent is null || dir.FullName.Length < 8) break;
                }
            }
        }
        foreach (var candidate in KnownFolders()) Add(candidate);
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
            Add(new Candidate("adb on PATH", Path.Combine(dir.Trim(), "adb.exe"), new[] { "emulator-5554", "127.0.0.1:5555" }));
        return list;
    }

    /// <summary>Tries each candidate and returns the first with an online device, else the best-looking install.</summary>
    public static Result? Detect(Action<string>? progress = null)
    {
        Result? installedOnly = null;
        foreach (var candidate in Candidates())
        {
            progress?.Invoke($"Trying {candidate.Emulator}: {candidate.AdbPath}");
            var devices = OnlineDevices(candidate.AdbPath);
            if (devices.Count == 0)
            {
                foreach (var address in candidate.ConnectAddresses)
                {
                    if (!address.Contains(':')) continue;
                    Run(candidate.AdbPath, $"connect {address}", 4000);
                    devices = OnlineDevices(candidate.AdbPath);
                    if (devices.Count > 0) break;
                }
            }
            if (devices.Count > 0)
            {
                var preferred = devices.FirstOrDefault(device => candidate.ConnectAddresses.Contains(device, StringComparer.OrdinalIgnoreCase)) ?? devices[0];
                return new Result(candidate.Emulator, candidate.AdbPath, preferred, true, $"{candidate.Emulator} is running and online.");
            }
            installedOnly ??= new Result(candidate.Emulator, candidate.AdbPath, candidate.ConnectAddresses[0], false, $"{candidate.Emulator} is installed but no device is online; start the emulator and detect again.");
        }
        return installedOnly;
    }

    static List<string> OnlineDevices(string adb)
    {
        return Run(adb, "devices", 6000).Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Trim().Split('\t', StringSplitOptions.RemoveEmptyEntries))
            .Where(parts => parts.Length >= 2 && parts[1].Trim() == "device")
            .Select(parts => parts[0].Trim())
            .ToList();
    }

    static string Run(string adb, string arguments, int timeoutMs)
    {
        try
        {
            var psi = new ProcessStartInfo(adb, arguments) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            using var process = Process.Start(psi);
            if (process is null) return "";
            var output = process.StandardOutput.ReadToEndAsync();
            _ = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(timeoutMs)) { try { process.Kill(true); } catch { } return ""; }
            return output.GetAwaiter().GetResult();
        }
        catch
        {
            return "";
        }
    }
}
