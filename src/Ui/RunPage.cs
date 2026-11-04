using static Kingshot.Ui.L;

namespace Kingshot.Ui;

/// <summary>The live dashboard: header, KPI row, pet card + chain map, filtered activity log.</summary>
public sealed class RunPage : UserControl
{
    readonly RunState state;
    readonly Label title = new() { AutoSize = true, ForeColor = Theme.Text, Font = new Font("Segoe UI Semibold", 15F, FontStyle.Bold) };
    readonly Label subtitle = new() { AutoSize = true, ForeColor = Theme.Muted, Font = new Font("Segoe UI", 9F) };
    readonly PillLabel statusPill = new() { Text = T("IDLE"), Accent = Theme.Idle };
    public readonly RoundedButton StartButton = new() { Text = T("Start"), Width = 100, Height = 34, BackColor = Theme.Start, ForeColor = Color.FromArgb(8, 20, 31) };
    public readonly RoundedButton PauseButton = new() { Text = T("Pause"), Width = 100, Height = 34, Enabled = false };
    public readonly RoundedButton StopButton = new() { Text = T("Stop after step"), Width = Chinese ? 170 : 124, Height = 34, Enabled = false, BackColor = Theme.Stop };
    readonly KpiCard stonesLeft = new(T("Stones left"));
    readonly KpiCard stonesUsed = new(T("Used this run"));
    readonly KpiCard rate = new(T("Rate"));
    readonly KpiCard progress = new(T("Progress"));
    readonly KpiCard eta = new(T("ETA"));
    readonly Label petTitle = new() { AutoSize = true, ForeColor = Theme.Text, Font = new Font("Segoe UI Semibold", 10.5F, FontStyle.Bold) };
    readonly Label petNote = new() { AutoSize = true, ForeColor = Theme.Muted, Font = new Font("Segoe UI", 8.5F), Padding = new Padding(0, 3, 0, 0) };
    readonly PillLabel targetPill = new() { Text = "", Font = new Font("Segoe UI", 8.5F), Padding = new Padding(10, 4, 10, 4) };
    readonly StatBarsControl bars = new() { Dock = DockStyle.Fill };
    readonly RollStrip rolls = new() { Dock = DockStyle.Bottom };
    readonly PictureBox thumbnail = new() { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.FromArgb(10, 13, 23) };
    readonly Panel thumbnailHost = new() { Dock = DockStyle.Right, Width = 180, Padding = new Padding(12, 0, 0, 0), BackColor = Color.Transparent };
    readonly Label chainTitle = new() { AutoSize = true, ForeColor = Theme.Text, Font = new Font("Segoe UI Semibold", 10.5F, FontStyle.Bold) };
    readonly Label chainNote = new() { AutoSize = true, ForeColor = Theme.Muted, Font = new Font("Segoe UI", 8.5F), Padding = new Padding(0, 3, 0, 0) };
    readonly ChainMapControl chain = new() { Dock = DockStyle.Fill };
    readonly KpiCard avgPerStat = new(T("Avg / stat"), compact: true);
    readonly KpiCard thisPet = new(T("This pet"), compact: true);
    readonly KpiCard floor = new(T("Floor"), compact: true);
    readonly RichTextBox log = new() { ReadOnly = true, Dock = DockStyle.Fill, DetectUrls = false, HideSelection = false, BorderStyle = BorderStyle.None, BackColor = Color.FromArgb(9, 12, 22), ForeColor = Color.FromArgb(183, 195, 220), Font = new Font("Consolas", 9F) };
    readonly List<(string Category, Color Color, string Text)> entries = new();
    readonly Dictionary<string, RoundedButton> filters = new();
    readonly Label warningsCount = new() { AutoSize = true, ForeColor = Theme.Muted, Font = new Font("Segoe UI", 8.5F), Padding = new Padding(0, 9, 0, 0) };
    string activeFilter = "All";
    public event Action? OpenLogRequested;

    public RunPage(RunState runState)
    {
        state = runState;
        Dock = DockStyle.Fill;
        BackColor = Theme.Background;
        Padding = new Padding(22, 18, 24, 18);

        // Header --------------------------------------------------------------------
        var header = new Panel { Dock = DockStyle.Top, Height = 54, BackColor = Color.Transparent };
        var titles = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Color.Transparent };
        title.Margin = Padding.Empty; subtitle.Margin = new Padding(1, 0, 0, 0);
        titles.Controls.AddRange(new Control[] { title, subtitle });
        var actions = new FlowLayoutPanel { Dock = DockStyle.Right, Width = 640, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, BackColor = Color.Transparent };
        StopButton.Margin = new Padding(0, 8, 0, 0); PauseButton.Margin = new Padding(0, 8, 8, 0); StartButton.Margin = new Padding(0, 8, 8, 0);
        statusPill.Margin = new Padding(0, 10, 14, 0);
        actions.Controls.AddRange(new Control[] { StopButton, PauseButton, StartButton, statusPill });
        header.Controls.Add(titles);
        header.Controls.Add(actions);

        // KPI row -------------------------------------------------------------------
        var kpis = new TableLayoutPanel { Dock = DockStyle.Top, Height = 104, ColumnCount = 5, RowCount = 1, BackColor = Color.Transparent, Padding = new Padding(0, 12, 0, 0) };
        kpis.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        foreach (var card in new[] { stonesLeft, stonesUsed, rate, progress, eta })
        {
            kpis.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20));
            card.Dock = DockStyle.Fill;
            card.Margin = new Padding(0, 0, 10, 0);
            kpis.Controls.Add(card);
        }
        eta.Margin = Padding.Empty;
        rate.ValueColor = Theme.Start;

        // Middle: pet card + chain -----------------------------------------------
        var middle = new TableLayoutPanel { Dock = DockStyle.Top, Height = 300, ColumnCount = 2, RowCount = 1, BackColor = Color.Transparent, Padding = new Padding(0, 14, 0, 0) };
        middle.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        middle.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        middle.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));

        var petCard = new CardPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 8, 0), Padding = new Padding(18, 14, 18, 12) };
        var petHeader = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 26, WrapContents = false, BackColor = Color.Transparent };
        petTitle.Margin = new Padding(0, 0, 10, 0);
        targetPill.Margin = new Padding(0, 0, 0, 0);
        petHeader.Controls.AddRange(new Control[] { petTitle, petNote, targetPill });
        var petBody = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Padding = new Padding(0, 8, 0, 0) };
        thumbnailHost.Controls.Add(thumbnail);
        petBody.Controls.Add(bars);
        petBody.Controls.Add(thumbnailHost);
        rolls.BackColor = Theme.Card;
        petCard.Controls.Add(petBody);
        petCard.Controls.Add(rolls);
        petCard.Controls.Add(petHeader);
        middle.Controls.Add(petCard, 0, 0);

        var chainCard = new CardPanel { Dock = DockStyle.Fill, Margin = new Padding(8, 0, 0, 0), Padding = new Padding(18, 14, 18, 12) };
        var chainHeader = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 26, WrapContents = false, BackColor = Color.Transparent };
        chainTitle.Margin = new Padding(0, 0, 10, 0);
        chainHeader.Controls.AddRange(new Control[] { chainTitle, chainNote });
        var chainStats = new TableLayoutPanel { Dock = DockStyle.Bottom, Height = 76, ColumnCount = 3, RowCount = 1, BackColor = Color.Transparent, Padding = new Padding(0, 8, 0, 0) };
        chainStats.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        foreach (var card in new[] { avgPerStat, thisPet, floor })
        {
            chainStats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3f));
            card.Dock = DockStyle.Fill;
            card.Margin = new Padding(0, 0, 8, 0);
            card.BackColor = Color.FromArgb(26, 32, 48);
            card.Radius = 10;
            chainStats.Controls.Add(card);
        }
        floor.Margin = Padding.Empty;
        var chainBody = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Padding = new Padding(0, 8, 0, 0) };
        chainBody.Controls.Add(chain);
        chainCard.Controls.Add(chainBody);
        chainCard.Controls.Add(chainStats);
        chainCard.Controls.Add(chainHeader);
        middle.Controls.Add(chainCard, 1, 0);

        // Log ------------------------------------------------------------------------
        var logCard = new CardPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(2), BackColor = Color.FromArgb(9, 12, 22), Border = true };
        var logHeader = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, WrapContents = false, BackColor = Color.FromArgb(9, 12, 22), Padding = new Padding(12, 5, 12, 0) };
        var activity = new Label { Text = T("Activity"), AutoSize = true, ForeColor = Theme.Text, Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold), Padding = new Padding(0, 8, 8, 0) };
        logHeader.Controls.Add(activity);
        foreach (var name in new[] { "All", "Stones", "Milestones", "Warnings" })
        {
            var button = new RoundedButton { Text = T(name), Width = name == "Milestones" ? 92 : 76, Height = 26, Margin = new Padding(0, 3, 6, 0), Font = new Font("Segoe UI", 8.5F) };
            button.Click += (_, _) => { activeFilter = name; RenderLog(); UpdateFilterButtons(); };
            filters[name] = button;
            logHeader.Controls.Add(button);
        }
        logHeader.Controls.Add(warningsCount);
        var openLog = new RoundedButton { Text = T("Open log file"), Width = 110, Height = 26, Margin = new Padding(16, 3, 0, 0), Font = new Font("Segoe UI", 8.5F) };
        openLog.Click += (_, _) => OpenLogRequested?.Invoke();
        logHeader.Controls.Add(openLog);
        var logHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 4, 10, 8), BackColor = Color.FromArgb(9, 12, 22) };
        logHost.Controls.Add(log);
        logCard.Controls.Add(logHost);
        logCard.Controls.Add(logHeader);
        var logWrap = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Padding = new Padding(0, 14, 0, 0) };
        logWrap.Controls.Add(logCard);

        Controls.Add(logWrap);
        Controls.Add(middle);
        Controls.Add(kpis);
        Controls.Add(header);
        bars.Bind(state);
        chain.Bind(state);
        rolls.Bind(state);
        UpdateFilterButtons();
        Refresh(stoneFloor: 0, thumbnails: true);
    }

    void UpdateFilterButtons()
    {
        foreach (var (name, button) in filters)
        {
            button.BackColor = name == activeFilter ? Color.FromArgb(26, 34, 56) : Color.FromArgb(14, 18, 30);
            button.ForeColor = name == activeFilter ? Theme.Text : Theme.Muted;
            button.Invalidate();
        }
    }

    public void ShowThumbnails(bool show) => thumbnailHost.Visible = show;

    /// <summary>Repaints every widget from the state. Cheap enough to call on every event and once a second.</summary>
    public void Refresh(int stoneFloor, bool thumbnails)
    {
        title.Text = string.IsNullOrEmpty(state.Mode) ? T("Ready") : T(state.Mode);
        var phaseText = string.IsNullOrEmpty(state.Phase) ? "" : state.Phase;
        var statNames = string.Join(", ", state.PhaseRows.Where(row => row >= 0 && row < 6).Select(row => Stat(row)));
        subtitle.Text = state.Running
            ? $"{phaseText}{(statNames.Length > 0 ? " · " + statNames : "")} → {(Chinese ? Level(Math.Clamp(state.TargetLevel, 0, 6)) : RunState.LevelNames[Math.Clamp(state.TargetLevel, 0, 6)].ToUpperInvariant())}"
            : T("Press Start, or probe the screen from Diagnostics first.");
        statusPill.Text = state.Paused ? T("PAUSED") : state.Running ? $"{T("RUNNING")} · {state.Elapsed:hh\\:mm\\:ss}" : T("IDLE");
        statusPill.Accent = state.Paused ? Color.FromArgb(140, 110, 30) : state.Running ? Color.FromArgb(16, 38, 31) : Theme.Idle;
        statusPill.ForeColor = state.Running && !state.Paused ? Color.FromArgb(74, 222, 128) : Color.FromArgb(225, 230, 242);
        statusPill.Invalidate();
        PauseButton.Text = state.Paused ? T("Resume") : T("Pause");

        stonesLeft.Set(state.StonesLeft is { } left ? Compact(left) : "—", state.StonesLeft is null ? T("not read yet") : T("read from screen"));
        stonesUsed.Set(state.Used.ToString("N0"), state.StonesUsed is null ? T("taps sent") : string.Format(T("counter says ~{0}"), state.StonesUsed.Value.ToString("N0")) + (state.Drift is { } d && Math.Abs(d) > 150 ? $" ({d:+#;-#;0})" : ""));
        rate.Set($"{state.RatePerHour:N0}/h", RecentRate());
        progress.Set(state.ProgressTotal > 0 ? $"{state.ProgressDone} / {state.ProgressTotal}" : "—", T("stat slots at target"));
        var remaining = state.Eta;
        eta.Set(remaining is null ? "—" : remaining.Value.TotalHours >= 1 ? $"{(int)remaining.Value.TotalHours}h {remaining.Value.Minutes:00}m" : $"{remaining.Value.Minutes}m {remaining.Value.Seconds:00}s", T("at current rate"));

        petTitle.Text = state.PetsTotal > 1 ? string.Format(T("Pet {0} of {1}"), state.PetIndex, state.PetsTotal) : T("Current pet");
        petNote.Text = state.Cap is { } cap ? string.Format(T("cap {0}%"), cap.ToString("0.#")) : "";
        targetPill.Text = state.TargetRow >= 0
            ? string.Format(T("refining {0}"), Stat(state.TargetRow)) + (state.Attempts.TryGetValue(RunState.StatNames[state.TargetRow], out var attempts) ? " · " + string.Format(T("attempt {0}"), attempts) : "")
            : string.IsNullOrEmpty(state.Target) ? "" : state.Target;
        targetPill.Visible = targetPill.Text.Length > 0;
        chainTitle.Text = state.PetsTotal > 1 ? string.Format(T("Chain · {0} pets"), state.PetsTotal) : T("Chain");
        chainNote.Text = state.PhasesTotal > 1 ? string.Format(T("phase {0} of {1}"), state.PhaseIndex + 1, state.PhasesTotal) : "";
        avgPerStat.Set(state.AverageStonesPerStat is { } avg ? $"{avg:N0}" : "—", string.Format(T("{0} stats done"), state.StonesPerDoneStat.Count));
        thisPet.Set(state.StonesThisPet.ToString("N0"), T("stones"));
        floor.Set(stoneFloor > 0 ? Compact(stoneFloor) : T("off"), T("stop below"));
        warningsCount.Text = state.Warnings > 0 ? string.Format(T(state.Warnings == 1 ? "{0} warning" : "{0} warnings"), state.Warnings) : "";
        thumbnail.Image = state.Thumbnail;
        thumbnailHost.Visible = thumbnails && state.Thumbnail is not null;
        bars.Invalidate();
        chain.Invalidate();
        rolls.Invalidate();
    }

    string RecentRate()
    {
        var samples = state.RateSamples;
        if (samples.Count < 120) return T("warming up");
        var window = Math.Min(600, samples.Count - 1);
        var used = samples[^1] - samples[^(window + 1)];
        return string.Format(T("last {0} min: {1}/h"), window / 60, (used * 3600.0 / window).ToString("N0"));
    }

    static string Compact(int value) => value >= 1_000_000 ? $"{value / 1_000_000.0:0.##}M" : value >= 10_000 ? $"{value / 1000.0:0.#}K" : value.ToString("N0");

    // ------------------------------------------------------------------ log
    // Writes are queued and flushed a few times a second. Appending and scrolling the RichTextBox
    // on every event crashed the process inside the native control at high event rates.

    readonly List<(Color Color, string Text)> pending = new();
    readonly System.Windows.Forms.Timer flush = new() { Interval = 200 };
    int linesInControl;
    bool flushHooked;

    public void ClearLog() { entries.Clear(); pending.Clear(); log.Clear(); linesInControl = 0; }

    public void Append(string category, Color color, string text)
    {
        entries.Add((category, color, text));
        if (entries.Count > 3000) entries.RemoveRange(0, 500);
        if (activeFilter == "All" || activeFilter == category)
        {
            pending.Add((color, text));
            if (!flushHooked) { flush.Tick += (_, _) => Flush(); flushHooked = true; }
            if (!flush.Enabled) flush.Start();
        }
    }

    void RenderLog()
    {
        pending.Clear();
        log.Clear();
        linesInControl = 0;
        foreach (var (category, color, text) in entries.Where(entry => activeFilter == "All" || entry.Category == activeFilter).TakeLast(600))
            pending.Add((color, text));
        Flush();
    }

    void Flush()
    {
        flush.Stop();
        if (pending.Count == 0 || log.IsDisposed || !log.IsHandleCreated) return;
        try
        {
            if (linesInControl > 1200)
            {
                var keep = entries.Where(entry => activeFilter == "All" || entry.Category == activeFilter).TakeLast(600).Select(entry => (entry.Color, entry.Text)).ToList();
                keep.AddRange(pending);
                pending.Clear();
                pending.AddRange(keep);
                log.Clear();
                linesInControl = 0;
            }
            SendMessage(log.Handle, WM_SETREDRAW, (IntPtr)0, IntPtr.Zero);
            foreach (var (color, text) in pending)
            {
                log.SelectionStart = log.TextLength;
                log.SelectionLength = 0;
                log.SelectionColor = color;
                log.AppendText(text + Environment.NewLine);
                linesInControl++;
            }
            pending.Clear();
            SendMessage(log.Handle, WM_SETREDRAW, (IntPtr)1, IntPtr.Zero);
            SendMessage(log.Handle, WM_VSCROLL, (IntPtr)SB_BOTTOM, IntPtr.Zero);
            log.Invalidate();
        }
        catch
        {
            pending.Clear();
        }
    }

    const int WM_SETREDRAW = 0x000B;
    const int WM_VSCROLL = 0x0115;
    const int SB_BOTTOM = 7;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
}
