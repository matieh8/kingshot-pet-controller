using Kingshot.Controller;

var options = Options.Parse(args);
using var log = new Log(options.Json, options.LogDirectory);
var diagnostics = new Diagnostics(options.DiagnosticsDirectory, log);
var telegram = new Telegram(options.TelegramToken, options.TelegramChatId, log);
OcrReader? ocr = null;
if (options.Ocr)
{
    var reader = new OcrReader();
    if (reader.Available) ocr = reader;
    else log.Warn("OCR unavailable; using pixel detection only. " + reader.UnavailableReason);
}

if (!options.Detect && !File.Exists(options.AdbPath))
{
    // Wrong or missing adb path (a teammate's emulator lives elsewhere): detect before anything else.
    log.Warn($"adb was not found at {options.AdbPath}; trying to detect the emulator.");
    var found = AdbDetect.Detect();
    if (found is not null)
    {
        log.Detected(found.Emulator, found.AdbPath, found.Device, found.Online, found.Note);
        options.AdbPath = found.AdbPath;
        options.Device = found.Device;
    }
}
using var adb = new AdbClient(options.AdbPath, options.Device, log) { RestartMinutes = options.AdbRestartMinutes };
var session = new Session(options, adb, log, diagnostics, telegram, ocr);

List<IGameTask> tasks;
List<(string Id, TimeSpan? Interval)> taskSpecs;
try
{
    taskSpecs = Scheduler.ParseSpec(options.Tasks);
    if (taskSpecs.Count == 0) throw new ArgumentException("--tasks is empty.");
    tasks = taskSpecs.Select(spec => TaskRegistry.Create(spec.Id)).ToList();
}
catch (ArgumentException error)
{
    log.Error(error.Message);
    log.Finished("Controller did not start: bad --tasks value.", false);
    return 1;
}
var petTask = tasks.OfType<PetRefineTask>().FirstOrDefault();

log.Info($"Kingshot Pet Controller v2 starting: tasks {options.Tasks}, mode {options.Mode}, priority {options.TargetColor}, overall {options.OverallTargetColor}, pets {options.Pets}, OCR {(ocr is null ? "off" : "on")}, stone floor {options.MinStones}, max rate {(options.MaxRate > 0 ? options.MaxRate + "/h" : "unlimited")}.");
if (log.FilePath is not null) log.Info("Log file: " + log.FilePath);

Console.CancelKeyPress += (_, e) => { e.Cancel = true; session.RequestStop(); log.Info("Stop requested (Ctrl+C); finishing the current step."); };
var stdin = new Thread(() =>
{
    try
    {
        string? line;
        while ((line = Console.In.ReadLine()) is not null)
        {
            var command = line.Trim().ToLowerInvariant();
            if (command == "stop")
            {
                session.RequestPause(false);
                session.RequestStop();
                log.Info("Stop requested; finishing the current step.");
            }
            else if (command == "pause")
            {
                session.RequestPause(true);
                log.Info("Pause requested; pausing at the next safe point.");
            }
            else if (command == "resume")
            {
                session.RequestPause(false);
            }
        }
    }
    catch { }
}) { IsBackground = true };
stdin.Start();

// A UI that crashes or is killed must not leave a headless run spending stones.
if (options.ParentPid > 0)
{
    var watchdog = new Thread(() =>
    {
        while (true)
        {
            Thread.Sleep(2000);
            try { if (!System.Diagnostics.Process.GetProcessById(options.ParentPid).HasExited) continue; }
            catch { }
            log.Warn("The UI process is gone; stopping after the current step.");
            session.RequestPause(false);
            session.RequestStop();
            Thread.Sleep(20000);
            log.Error("Stop did not complete in 20 s; exiting.");
            Environment.Exit(2);
        }
    }) { IsBackground = true };
    watchdog.Start();
}

try
{
    if (options.Detect)
    {
        log.Info("Looking for an Android emulator and its adb...");
        var found = AdbDetect.Detect(message => log.Info("  " + message));
        if (found is null)
        {
            log.Warn("No emulator adb was found. Install MuMu Player or LDPlayer, or enter the adb path by hand.");
            log.Finished("Detection found nothing.", false);
            return 1;
        }
        log.Detected(found.Emulator, found.AdbPath, found.Device, found.Online, found.Note);
        log.Finished(found.Note, found.Online);
        return found.Online ? 0 : 1;
    }

    adb.RequireDevice();
    if (options.Probe)
    {
        var started = DateTime.UtcNow;
        var frame = adb.Capture();
        var captureMs = (DateTime.UtcNow - started).TotalMilliseconds;
        log.Info($"Probe: captured {frame.Width}x{frame.Height} in {captureMs:0} ms.");
        var levels = Detector.DetectLevels(frame);
        log.Levels(Stats.All, levels);
        for (var row = 0; row < 6; row++)
        {
            var reading = ocr?.ReadStatPercent(frame, row);
            log.Info($"  Row {row + 1} {Stats.All[row].Name}: pixel {levels[row]}, maxed-bar {Detector.IsMaxedBar(frame, row)}, OCR {(reading is null ? "n/a" : $"{reading.Value.Current}%/{reading.Value.Max}%")}");
        }
        var stones = ocr?.ReadStoneCount(frame);
        if (stones is not null) log.Stones(stones.Value, null, 0, null);
        log.Info($"  Stones: {(stones is null ? "n/a" : stones.Value.ToString("N0"))}; result buttons {Detector.HasResultButtons(frame)}; confirm dialog {Detector.HasConfirmDialog(frame)}; get-more {Detector.HasGetMoreDialog(frame)}.");
        var saved = diagnostics.Save(frame, "probe");
        log.Finished("Probe complete" + (saved is null ? "." : $"; frame saved to {saved}"), true);
        return 0;
    }
    adb.LaunchKingshot();
    var scheduled = tasks.Select((task, index) => new ScheduledTask(task.Id, taskSpecs[index].Interval, () => task.Run(session)));
    var scheduler = new Scheduler(scheduled, () => DateTime.UtcNow, session.Idle, log)
    {
        // One task failing must not take the others down: record it and carry on.
        OnTaskError = (id, error) =>
        {
            var text = $"Kingshot task {id} failed: {error.GetType().Name}: {error.Message}";
            if (session.LastFrame is { } last)
            {
                diagnostics.Save(last, "task-error-" + id);
                telegram.SendPhoto(last, text);
            }
            else telegram.Send(text);
        }
    };
    scheduler.Run();
    var stoppedForStones = petTask?.StoppedForStones == true;
    log.Finished(stoppedForStones ? "Controller stopped safely (out of stones or stone floor reached)." : "Controller finished.", !stoppedForStones);
    return 0;
}
catch (StopRequestedException)
{
    log.Finished("Controller stopped by request.", false);
    return 0;
}
catch (Exception error)
{
    var message = $"{error.GetType().Name}: {error.Message}";
    log.Error(message);
    var frame = session.LastFrame;
    if (frame is not null)
    {
        diagnostics.Save(frame, "error");
        telegram.SendPhoto(frame, "Kingshot controller error: " + message);
    }
    else
    {
        telegram.Send("Kingshot controller error: " + message);
    }
    log.Finished("Controller stopped on an error.", false);
    return 1;
}
