using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Reflection;

// Kingshot Pet Controller installer.
// Self-contained: needs no .NET on the target PC. Unpacks the embedded app (which carries its own
// runtime) to the user's local programs folder, creates shortcuts and offers to launch.
// Options: --dir <folder>   install somewhere else
//          --no-shortcuts   skip Desktop and Start Menu shortcuts
//          --no-launch      do not offer to start the app
//          --silent         no prompts (implies --no-launch)

var zh = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("zh", StringComparison.OrdinalIgnoreCase);
string Say(string en, string cn) => zh ? cn : en;

var silent = args.Contains("--silent", StringComparer.OrdinalIgnoreCase);
var noShortcuts = args.Contains("--no-shortcuts", StringComparer.OrdinalIgnoreCase);
var noLaunch = silent || args.Contains("--no-launch", StringComparer.OrdinalIgnoreCase);
var dirIndex = Array.FindIndex(args, a => a.Equals("--dir", StringComparison.OrdinalIgnoreCase));
var target = dirIndex >= 0 && dirIndex + 1 < args.Length
    ? Path.GetFullPath(args[dirIndex + 1])
    : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "KingshotPetController");

Console.OutputEncoding = System.Text.Encoding.UTF8;
Console.WriteLine();
Console.WriteLine("  Kingshot Pet Controller " + Say("Setup", "安装程序"));
Console.WriteLine("  " + Say("Installs to:", "安装位置：") + " " + target);
Console.WriteLine();

try
{
    // 1. Running copies would lock the files.
    var running = Process.GetProcesses().Where(p => p.ProcessName.StartsWith("KingshotPetController", StringComparison.OrdinalIgnoreCase)).ToList();
    if (running.Count > 0)
    {
        // Never close someone's run for them: ask, and in silent mode refuse.
        if (silent) throw new InvalidOperationException(Say("The app is running; close it and run setup again.", "应用正在运行；请关闭后重新运行安装程序。"));
        Console.WriteLine(Say("The app is running. Close it, then press Enter to continue.", "应用正在运行。请先关闭它，然后按回车继续。"));
        Console.ReadLine();
        if (Process.GetProcesses().Any(p => p.ProcessName.StartsWith("KingshotPetController", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException(Say("The app is still running; close it and run setup again.", "应用仍在运行；请关闭后重新运行安装程序。"));
    }

    // 2. Unpack the embedded payload.
    using var payload = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip")
        ?? throw new InvalidOperationException(Say("This installer has no payload; rebuild it with publish.ps1 -Installer.", "此安装程序不含程序文件；请用 publish.ps1 -Installer 重新生成。"));
    Directory.CreateDirectory(target);
    using (var archive = new ZipArchive(payload, ZipArchiveMode.Read))
    {
        var count = 0;
        foreach (var entry in archive.Entries)
        {
            var destination = Path.GetFullPath(Path.Combine(target, entry.FullName));
            if (!destination.StartsWith(target, StringComparison.OrdinalIgnoreCase)) continue; // zip-slip guard
            if (entry.FullName.EndsWith('/')) { Directory.CreateDirectory(destination); continue; }
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            entry.ExtractToFile(destination, overwrite: true);
            if (++count % 50 == 0) Console.Write(".");
        }
        Console.WriteLine();
        Console.WriteLine("  " + string.Format(Say("{0} files installed.", "已安装 {0} 个文件。"), count));
    }

    // 3. Uninstall helper.
    File.WriteAllText(Path.Combine(target, "Uninstall.cmd"),
        "@echo off\r\n" +
        "echo Removing Kingshot Pet Controller...\r\n" +
        "taskkill /IM KingshotPetControllerUi.exe /F >nul 2>&1\r\n" +
        "taskkill /IM KingshotPetController.exe /F >nul 2>&1\r\n" +
        "del \"%USERPROFILE%\\Desktop\\Kingshot Pet Controller.lnk\" >nul 2>&1\r\n" +
        "del \"%APPDATA%\\Microsoft\\Windows\\Start Menu\\Programs\\Kingshot Pet Controller.lnk\" >nul 2>&1\r\n" +
        "del \"%APPDATA%\\Microsoft\\Windows\\Start Menu\\Programs\\Kingshot Pet Controller Setup Guide.lnk\" >nul 2>&1\r\n" +
        "del \"%APPDATA%\\Microsoft\\Windows\\Start Menu\\Programs\\Kingshot 宠物控制器 安装指南.lnk\" >nul 2>&1\r\n" +
        "cd /d \"%TEMP%\"\r\n" +
        $"rmdir /s /q \"{target}\"\r\n" +
        "echo Done.\r\n");

    // 4. Shortcuts.
    var exe = Path.Combine(target, "KingshotPetControllerUi.exe");
    if (!noShortcuts)
    {
        foreach (var folder in new[] { Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.Programs) })
        {
            try
            {
                CreateShortcut(Path.Combine(folder, "Kingshot Pet Controller.lnk"), exe, target);
            }
            catch (Exception error)
            {
                Console.WriteLine("  " + Say("Could not create a shortcut in ", "无法在以下位置创建快捷方式：") + folder + " (" + error.Message + ")");
            }
        }
        var guide = Path.Combine(target, "Setup Guide.html");
        if (File.Exists(guide))
        {
            try { CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Say("Kingshot Pet Controller Setup Guide", "Kingshot 宠物控制器 安装指南") + ".lnk"), guide, target); } catch { }
        }
        Console.WriteLine("  " + Say("Shortcuts created on the Desktop and in the Start Menu (app and setup guide).", "已在桌面和开始菜单创建快捷方式（程序和安装指南）。"));
    }

    Console.WriteLine();
    Console.WriteLine("  " + Say("Done. Before the first run: start the Android emulator with Kingshot on the pet screen;", "安装完成。首次运行前：启动安卓模拟器并打开 Kingshot 的宠物界面；"));
    Console.WriteLine("  " + Say("the app finds the emulator by itself. Step-by-step help: Setup Guide.html in the install folder.", "程序会自动查找模拟器。分步说明见安装目录中的 Setup Guide.html。"));
    Console.WriteLine();

    // 5. Launch.
    if (!noLaunch)
    {
        Console.Write("  " + Say("Start Kingshot Pet Controller now? [Y/n] ", "现在启动 Kingshot 宠物控制器？[Y/n] "));
        var answer = Console.ReadLine()?.Trim();
        if (string.IsNullOrEmpty(answer) || answer.StartsWith("y", StringComparison.OrdinalIgnoreCase))
            Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = target });
    }
    return 0;
}
catch (Exception error)
{
    Console.WriteLine();
    Console.WriteLine("  " + Say("Setup failed: ", "安装失败：") + error.Message);
    if (!silent) { Console.WriteLine("  " + Say("Press Enter to close.", "按回车关闭。")); Console.ReadLine(); }
    return 1;
}

static void CreateShortcut(string linkPath, string targetExe, string workingDirectory)
{
    var shellType = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("WScript.Shell is unavailable.");
    dynamic shell = Activator.CreateInstance(shellType)!;
    dynamic link = shell.CreateShortcut(linkPath);
    link.TargetPath = targetExe;
    link.WorkingDirectory = workingDirectory;
    link.IconLocation = targetExe + ",0";
    link.Description = "Kingshot Pet Controller";
    link.Save();
}
