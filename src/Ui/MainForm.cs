using System.Diagnostics;
using System.Text;
using static Kingshot.Ui.L;

namespace Kingshot.Ui;

/// <summary>Dashboard shell: sidebar navigation, pages, and the controller event plumbing.</summary>
public sealed class MainForm : Form
{
    static readonly string DataDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KingshotPetController");
    static string[] ModeNames => PlanPage.ModeNames;

    readonly RunState state = new();
    readonly Settings settings = Settings.Load();
    readonly ControllerProcess controller = new();
    readonly RunPage runPage;
    readonly PlanPage planPage = new();
    readonly SettingsPage settingsPage = new();
    readonly DiagnosticsPage diagnosticsPage = new(Path.Combine(DataDirectory, "diagnostics"));
    readonly HistoryPage historyPage = new(Path.Combine(DataDirectory, "logs"));
    readonly HelpPage helpPage = new();
    readonly Panel content = new() { Dock = DockStyle.Fill, BackColor = Theme.Background };
    readonly Dictionary<string, (NavButton Button, Control Page)> pages = new();
    readonly Label emulatorLine = new() { AutoSize = true, ForeColor = Theme.Text, Font = new Font("Segoe UI", 8.5F) };
    readonly Label ocrLine = new() { AutoSize = true, ForeColor = Theme.Text, Font = new Font("Segoe UI", 8.5F) };
    readonly Label runLine = new() { AutoSize = true, ForeColor = Theme.Muted, Font = new Font("Segoe UI", 8.5F) };
    readonly System.Windows.Forms.Timer tick = new() { Interval = 1000 };
    string? currentLogFile;
    bool probing;

    static MainForm? current;

    /// <summary>Last-resort handler: stop the controller, record the error, and let the user decide.</summary>
    public static void HandleFatal(Exception? error)
    {
        try
        {
            current?.controller.Kill();
            var path = Path.Combine(DataDirectory, "logs", "ui-crash.log");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {error}\n\n");
            MessageBox.Show(T("The controller was stopped because the window hit an error:") + "\n\n" + error?.Message + "\n\n" + T("Details were written to ") + path, T("Kingshot Pet Controller"), MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch { }
    }

    public MainForm(bool autoStart = false, string? startPage = null)
    {
        current = this;
        if (startPage is not null) Shown += (_, _) => { if (pages.ContainsKey(startPage)) Show(startPage); };
        Text = T("Kingshot Pet Controller");
        if (autoStart) Shown += (_, _) => StartController(false);
        Width = 1280;
        Height = 860;
        MinimumSize = new Size(1100, 760);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        Font = new Font("Segoe UI", 9.5F);
        runPage = new RunPage(state);

        // Sidebar ---------------------------------------------------------------------
        var sidebar = new Panel { Dock = DockStyle.Left, Width = 212, BackColor = Theme.Header, Padding = new Padding(14, 20, 14, 16) };
        var brand = new Panel { Dock = DockStyle.Top, Height = 54, BackColor = Color.Transparent };
        var badge = new Panel { Width = 30, Height = 30, Left = 6, Top = 2, BackColor = Theme.Start };
        badge.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            e.Graphics.Clear(Theme.Header);
            using var brush = new SolidBrush(Theme.Start);
            using var path = Theme.RoundedPath(new Rectangle(0, 0, 29, 29), 9);
            e.Graphics.FillPath(brush, path);
            using var pen = new Pen(Color.FromArgb(8, 20, 31), 2.2f) { LineJoin = System.Drawing.Drawing2D.LineJoin.Round };
            e.Graphics.DrawPolygon(pen, new[] { new PointF(15, 6), new PointF(17.5f, 12), new PointF(23, 12.8f), new PointF(19, 16.7f), new PointF(20, 22), new PointF(15, 19.4f), new PointF(10, 22), new PointF(11, 16.7f), new PointF(7, 12.8f), new PointF(12.5f, 12) });
        };
        brand.Controls.Add(badge);
        brand.Controls.Add(new Label { Text = "KINGSHOT", AutoSize = true, Left = 44, Top = 1, ForeColor = Theme.Text, Font = new Font("Segoe UI Semibold", 9.5F, FontStyle.Bold) });
        brand.Controls.Add(new Label { Text = T("Pet Controller"), AutoSize = true, Left = 44, Top = 19, ForeColor = Theme.Muted, Font = new Font("Segoe UI", 8.5F) });
        var nav = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 272, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Color.Transparent };
        AddPage("Run", runPage, nav);
        AddPage("Plan", planPage, nav);
        AddPage("History", historyPage, nav);
        AddPage("Diagnostics", diagnosticsPage, nav);
        AddPage("Settings", settingsPage, nav);
        AddPage("Help", helpPage, nav);
        var status = new CardPanel { Dock = DockStyle.Bottom, Height = 96, Padding = new Padding(12, 10, 12, 10), BackColor = Color.FromArgb(27, 33, 54), Radius = 12 };
        var statusStack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Color.Transparent };
        statusStack.Controls.Add(new Label { Text = T("EMULATOR"), AutoSize = true, ForeColor = Theme.Muted, Font = new Font("Segoe UI Semibold", 7.5F, FontStyle.Bold), Margin = new Padding(0, 0, 0, 4) });
        emulatorLine.Margin = new Padding(0, 0, 0, 2); ocrLine.Margin = new Padding(0, 0, 0, 2); runLine.Margin = Padding.Empty;
        statusStack.Controls.AddRange(new Control[] { emulatorLine, ocrLine, runLine });
        status.Controls.Add(statusStack);
        sidebar.Controls.Add(nav);
        sidebar.Controls.Add(brand);
        sidebar.Controls.Add(status);

        Controls.Add(content);
        Controls.Add(sidebar);
        foreach (var (_, (_, page)) in pages) { page.Visible = false; content.Controls.Add(page); }
        Forms.Theme(this);
        planPage.Apply(settings);
        settingsPage.Apply(settings);
        Show("Run");
        UpdateSidebar();

        // Wiring ---------------------------------------------------------------------
        runPage.StartButton.Click += (_, _) => StartController(false);
        runPage.PauseButton.Click += async (_, _) => await TogglePause();
        runPage.StopButton.Click += async (_, _) => await StopController();
        runPage.OpenLogRequested += () => { if (currentLogFile is not null && File.Exists(currentLogFile)) Process.Start(new ProcessStartInfo(currentLogFile) { UseShellExecute = true }); };
        planPage.SaveRequested += () => { Collect().Save(); runPage.Append("All", Theme.Muted, Stamp(T("Plan saved."))); };
        settingsPage.SaveRequested += () => { Collect().Save(); runPage.Append("All", Theme.Muted, Stamp(T("Settings saved."))); UpdateSidebar(); };
        settingsPage.LanguageChanged += language =>
        {
            if (settingsPage.IsApplying || language == settings.Language) return;
            Collect().Save();
            if (controller.Running) return; // takes effect on the next start of the app
            if (MessageBox.Show(T("Restart now to switch the language?"), T("Kingshot Pet Controller"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                Process.Start(new ProcessStartInfo(Application.ExecutablePath) { UseShellExecute = true });
                Close();
            }
        };
        diagnosticsPage.ProbeRequested += () => StartController(true);
        settingsPage.DetectRequested += () => StartController(false, detectOnly: true);
        if (!File.Exists(settings.Adb))
            Shown += (_, _) =>
            {
                if (controller.Running) return;
                runPage.Append("All", Theme.Muted, Stamp(T("The saved ADB path does not exist; detecting the emulator.")));
                StartController(false, detectOnly: true);
            };
        controller.EventReceived += OnControllerEvent;
        controller.RawLine += line => runPage.Append("All", Color.FromArgb(160, 172, 200), Stamp(line));
        controller.Exited += code =>
        {
            state.Running = false; state.Paused = false; probing = false;
            if (code != 0) state.LastEvent = string.Format(T("Controller exited with code {0}."), code);
            runPage.Refresh(settings.MinStones, settings.Thumbnails);
            SetRunning(false);
            historyPage.Reload();
            diagnosticsPage.Reload();
        };
        tick.Tick += (_, _) =>
        {
            if (state.Running) state.RateSamples.Add(state.Used);
            runPage.Refresh(settings.MinStones, settings.Thumbnails);
            UpdateSidebar();
        };
        tick.Start();
        FormClosing += (_, _) => controller.Kill();
    }

    // ------------------------------------------------------------------ pages

    void AddPage(string name, Control page, FlowLayoutPanel nav)
    {
        var button = new NavButton(T(name)) { Width = 184, Margin = new Padding(0, 0, 0, 4) };
        button.Click += (_, _) => Show(name);
        nav.Controls.Add(button);
        pages[name] = (button, page);
    }

    void Show(string name)
    {
        foreach (var (key, (button, page)) in pages)
        {
            var active = key == name;
            button.Active = active;
            button.Invalidate();
            page.Visible = active;
        }
        if (name == "History") historyPage.Reload();
        if (name == "Diagnostics") diagnosticsPage.Reload();
    }

    void UpdateSidebar()
    {
        emulatorLine.Text = $"● {settings.Device}";
        emulatorLine.ForeColor = state.Running ? Color.FromArgb(74, 222, 128) : Theme.Text;
        ocrLine.Text = settings.Ocr ? "● " + T("OCR on") : "○ " + T("OCR off");
        runLine.Text = state.Running ? (state.Paused ? T("Paused") : $"{T("Running")} · {state.Elapsed:hh\\:mm\\:ss}") : T("Idle");
    }

    Settings Collect()
    {
        planPage.Collect(settings);
        settingsPage.Collect(settings);
        return settings;
    }

    static string Stamp(string text) => $"{DateTime.Now:HH:mm:ss} {text}";

    // ------------------------------------------------------------------ controller

    void StartController(bool probeOnly, bool detectOnly = false)
    {
        if (controller.Running) return;
        Collect().Save();
        var exe = ControllerProcess.FindExecutable();
        if (!File.Exists(exe)) { MessageBox.Show(T("KingshotPetController.exe was not found next to the UI."), T("Kingshot Pet Controller")); return; }

        if (detectOnly)
        {
            settingsPage.ShowDetection(T("Detecting the emulator…"));
            state.Reset();
            state.Mode = "Detect";
            state.Running = true;
            probing = true;
            try
            {
                controller.Start(exe, $"--json --detect --data-dir=\"{DataDirectory}\" --parent={Environment.ProcessId}", "", action => { if (!IsDisposed) BeginInvoke(action); });
            }
            catch (Exception error)
            {
                state.Running = false;
                MessageBox.Show(error.Message, T("Could not start the controller"));
                return;
            }
            SetRunning(true);
            return;
        }

        var order = settings.Priority.Select(name => Array.IndexOf(RunState.StatNames, name)).Where(row => row >= 0);
        var args = new StringBuilder();
        args.Append($"--json --delay={settings.Delay} --unknown-retries={settings.Retries} --adb-restart-minutes={settings.AdbRestartMinutes} --pets={settings.Pets} --min-stones={settings.MinStones} --max-rate={settings.MaxRate}");
        args.Append($" --adb=\"{settings.Adb}\" --device={settings.Device} --telegram-chat={settings.TelegramChat}");
        args.Append($" --target-color={planPage.TargetColorName} --overall-target-color={planPage.OverallTargetColorName} --priority={string.Join(',', order)}");
        args.Append($" --data-dir=\"{DataDirectory}\" --parent={Environment.ProcessId}");
        if (!settings.Ocr) args.Append(" --no-ocr");
        if (settings.Thumbnails && !probeOnly) args.Append(" --thumbnails");
        if (probeOnly) args.Append(" --probe");
        if (settings.Mode == 1) args.Append(" --sequence");
        if (settings.Mode == 2) args.Append(" --promote");
        if (settings.Mode == 3) args.Append(" --promote-three");

        state.Reset();
        state.Mode = probeOnly ? "Probe" : ModeNames[Math.Clamp(settings.Mode, 0, ModeNames.Length - 1)];
        state.TargetLevel = settings.TargetColor;
        state.PetsTotal = settings.Mode >= 1 ? settings.Pets : 1;
        state.Running = true;
        probing = probeOnly;
        runPage.ClearLog();
        currentLogFile = null;
        try
        {
            controller.Start(exe, args.ToString(), settings.TelegramToken, action => { if (!IsDisposed) BeginInvoke(action); });
        }
        catch (Exception error)
        {
            state.Running = false;
            MessageBox.Show(error.Message, T("Could not start the controller"));
            return;
        }
        SetRunning(true);
        if (!probeOnly) Show("Run");
        runPage.Refresh(settings.MinStones, settings.Thumbnails);
    }

    async Task TogglePause()
    {
        if (!controller.Running) return;
        await controller.SendAsync(state.Paused ? "resume" : "pause");
        runPage.PauseButton.Enabled = false; // re-enabled when the controller confirms
    }

    async Task StopController()
    {
        if (!controller.Running) return;
        runPage.StopButton.Enabled = false;
        runPage.PauseButton.Enabled = false;
        state.LastEvent = T("Stopping after the current step…");
        runPage.Append("All", Theme.Muted, Stamp(T("Stop requested; the controller finishes its current step first.")));
        await controller.StopAsync();
    }

    void SetRunning(bool running)
    {
        runPage.StartButton.Enabled = !running;
        runPage.PauseButton.Enabled = running && !probing;
        runPage.StopButton.Enabled = running;
        UpdateSidebar();
    }

    void OnControllerEvent(ControllerEvent e)
    {
        switch (e.Type)
        {
            case "log":
            {
                var level = e.Str("lvl") ?? "info";
                var message = e.Str("msg") ?? "";
                if (message.StartsWith("Log file: ", StringComparison.Ordinal)) currentLogFile = message["Log file: ".Length..];
                var milestone = message.Contains("complete", StringComparison.OrdinalIgnoreCase) || message.StartsWith("Phase ", StringComparison.Ordinal) || message.Contains(": pet ", StringComparison.Ordinal) || message.Contains("Moving to the next pet", StringComparison.Ordinal);
                var category = level == "warn" || level == "error" ? "Warnings" : milestone ? "Milestones" : "All";
                var color = level == "error" ? Color.FromArgb(255, 110, 125) : level == "warn" ? Color.FromArgb(255, 180, 110) : milestone ? Color.FromArgb(255, 205, 100) : message.StartsWith("OCR:", StringComparison.Ordinal) ? Color.FromArgb(130, 220, 150) : Color.FromArgb(160, 172, 200);
                if (level != "info") state.Warnings++;
                if (level != "info" || milestone) state.LastEvent = message;
                runPage.Append(category, color, Stamp(message));
                break;
            }
            case "task":
            {
                // "waiting" and "done" repeat on every cycle of a timed task; only state changes are worth a line.
                var taskState = e.Str("state") ?? "";
                if (taskState is "waiting" or "done") break;
                var failed = taskState is "failed" or "dropped";
                runPage.Append(failed ? "Warnings" : "All", failed ? Color.FromArgb(255, 180, 110) : Color.FromArgb(160, 172, 200), Stamp($"Task {e.Str("id")}: {taskState}"));
                break;
            }
            case "stone":
                state.Taps++;
                runPage.Append("Stones", Theme.Accent, Stamp(string.Format(T("Stone · {0}"), T(e.Str("action") ?? ""))));
                break;
            case "status":
                if (e.Str("phase") is { } phase) state.Phase = phase;
                if (e.Str("pet") is { } pet) state.Pet = pet;
                if (e.Str("target") is { } target) state.Target = target;
                if (e.Has("targetRow")) state.TargetRow = e.Int("targetRow");
                if (e.Has("phaseIndex")) state.PhaseIndex = e.Int("phaseIndex");
                if (e.Has("phasesTotal")) state.PhasesTotal = Math.Max(1, e.Int("phasesTotal"));
                if (e.Has("petIndex"))
                {
                    var index = e.Int("petIndex");
                    if (index != state.PetIndex)
                    {
                        state.TapsAtPetStart = state.Taps;
                        state.Percents = new double?[6];
                        state.Cap = null;
                        state.Rolls.Clear();
                    }
                    state.PetIndex = index;
                }
                if (e.Has("petsTotal")) state.PetsTotal = Math.Max(1, e.Int("petsTotal"));
                if (e.IntArray("phaseRows") is { } rows) state.PhaseRows = rows;
                break;
            case "paused":
                state.Paused = e.Bool("paused");
                runPage.PauseButton.Enabled = controller.Running;
                runPage.Append("Milestones", Color.FromArgb(255, 205, 100), Stamp(T(state.Paused ? "Paused at a safe point." : "Resumed.")));
                break;
            case "progress":
                state.ProgressDone = e.Int("done");
                state.ProgressTotal = e.Int("total");
                break;
            case "stones":
                state.StonesLeft = e.Int("count");
                if (e.Has("used")) state.StonesUsed = e.Int("used");
                if (e.Has("drift")) state.Drift = e.Int("drift");
                runPage.Append("Stones", Theme.Accent, Stamp(string.Format(T("Stone counter: {0} left"), state.StonesLeft?.ToString("N0")) + (state.StonesUsed is { } used ? string.Format(T(", {0} used this run"), used.ToString("N0")) : "")));
                break;
            case "levels":
            {
                var names = e.StringArray("levels");
                if (names is not null) for (var row = 0; row < Math.Min(6, names.Length); row++) state.Levels[row] = RunState.LevelIndex(names[row]);
                var percents = e.DoubleArray("percents");
                if (percents is not null) for (var row = 0; row < Math.Min(6, percents.Length); row++) if (percents[row] is not null) state.Percents[row] = percents[row];
                if (e.Has("cap")) state.Cap = e.Double("cap");
                runPage.Append("All", Color.FromArgb(200, 208, 230), Stamp(e.Str("msg") ?? ""));
                break;
            }
            case "attempt":
                state.Attempts[e.Str("stat") ?? "?"] = e.Int("attempts");
                state.Rolls.Add(e.Str("sign") ?? "Unknown");
                if (state.Rolls.Count > 200) state.Rolls.RemoveRange(0, 100);
                runPage.Append("All", e.Str("sign") == "Positive" ? Color.FromArgb(130, 220, 150) : e.Str("sign") == "Negative" ? Color.FromArgb(220, 150, 150) : Color.FromArgb(160, 172, 200), Stamp("  " + string.Format(T("{0} attempt {1}: stat {2}, overall {3}"), Stat(e.Str("stat") ?? ""), e.Int("attempts"), T(e.Str("sign") ?? ""), T(e.Str("overall") ?? ""))));
                break;
            case "statDone":
                state.StonesPerDoneStat.Add(e.Int("attempts"));
                state.Rolls.Clear();
                runPage.Append("Milestones", Color.FromArgb(255, 205, 100), Stamp(string.Format(T("{0} reached {1} after {2} attempts."), Stat(e.Str("stat") ?? ""), Level(RunState.LevelIndex(e.Str("level"))), e.Int("attempts"))));
                break;
            case "frame":
            {
                var jpeg = e.Str("jpeg");
                if (jpeg is null) break;
                try
                {
                    using var stream = new MemoryStream(Convert.FromBase64String(jpeg));
                    var image = Image.FromStream(stream);
                    state.Thumbnail?.Dispose();
                    state.Thumbnail = image;
                }
                catch { }
                break;
            }
            case "detected":
            {
                var emulator = e.Str("emulator") ?? "";
                var adbPath = e.Str("adbPath") ?? "";
                var device = e.Str("device") ?? "";
                var online = e.Bool("online");
                settingsPage.Adb.Text = adbPath;
                settingsPage.Device.Text = device;
                Collect().Save();
                UpdateSidebar();
                var note = online
                    ? string.Format(T("Detected {0}: {1}, device {2}."), emulator, adbPath, device)
                    : string.Format(T("{0} is installed but no device is online; start the emulator and detect again."), emulator);
                settingsPage.ShowDetection(note);
                runPage.Append("Milestones", Color.FromArgb(255, 205, 100), Stamp(note));
                if (!online) Show("Settings");
                break;
            }
            case "finished":
                if (state.Mode == "Detect" && !e.Bool("success") && !settingsPage.Adb.Text.Contains(':') && !File.Exists(settingsPage.Adb.Text))
                {
                    settingsPage.ShowDetection(T("No emulator was found. Install MuMu Player or LDPlayer, or enter the adb path by hand."));
                    Show("Settings");
                }
                state.LastEvent = e.Str("msg") ?? "";
                runPage.Append("Milestones", e.Bool("success") ? Color.FromArgb(255, 205, 100) : Color.FromArgb(255, 180, 110), Stamp(state.LastEvent));
                break;
            default:
                runPage.Append("All", Color.FromArgb(160, 172, 200), Stamp(e.Data.ToString()));
                break;
        }
        runPage.Refresh(settings.MinStones, settings.Thumbnails);
    }
}
