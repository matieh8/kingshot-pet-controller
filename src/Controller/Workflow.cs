namespace Kingshot.Controller;

/// <summary>
/// The refinement workflow. Screen transitions are polled (capture until the expected state shows
/// up, bounded by a timeout) instead of fixed sleeps, frames are reused between steps, and every
/// step checks for a stop or pause request between taps.
/// </summary>
public sealed class Runner
{
    const int MaxAttemptsPerStat = 1000;

    readonly Options options;
    readonly AdbClient adb;
    readonly Log log;
    readonly Diagnostics diagnostics;
    readonly Telegram telegram;
    readonly OcrReader? ocr;
    readonly Dictionary<string, int> attemptsByStat = new();
    volatile bool stopRequested;
    volatile bool pauseRequested;
    bool outOfStones;
    int progressBase;
    int progressTotal;
    int attemptsSinceStoneCheck = 99;

    // Stone counter anchoring (see ReadStones).
    int? stonesAtStart;
    int? stonesLast;
    int? stonesPending;
    int tapsTotal;
    int tapsAtAnchor;

    // Chain position, reported in status events so the UI can draw the chain map.
    int phaseIndex;
    int phasesTotal = 1;
    int petIndex = 1;
    int[] phaseRows = Array.Empty<int>();
    int currentTargetRow = -1;
    Level[]? lastLevels;
    double?[] lastPercents = new double?[6];
    DateTime lastThumbnailUtc;

    public Frame? LastFrame { get; private set; }
    public bool StoppedForStones => outOfStones;

    public Runner(Options options, AdbClient adb, Log log, Diagnostics diagnostics, Telegram telegram, OcrReader? ocr)
    {
        this.options = options;
        this.adb = adb;
        this.log = log;
        this.diagnostics = diagnostics;
        this.telegram = telegram;
        this.ocr = ocr;
    }

    public void RequestStop() => stopRequested = true;
    public void RequestPause(bool pause) => pauseRequested = pause;

    // ------------------------------------------------------------------ primitives

    void CheckStop()
    {
        if (stopRequested) throw new StopRequestedException();
    }

    /// <summary>A point between game actions where pausing leaves the screen in a sane state.</summary>
    void PausePoint()
    {
        CheckStop();
        if (!pauseRequested) return;
        log.Paused(true);
        while (pauseRequested)
        {
            Thread.Sleep(200);
            CheckStop();
        }
        log.Paused(false);
    }

    Frame Capture()
    {
        CheckStop();
        LastFrame = adb.Capture();
        MaybeEmitThumbnail(LastFrame);
        return LastFrame;
    }

    void MaybeEmitThumbnail(Frame frame)
    {
        if (!options.Thumbnails || (DateTime.UtcNow - lastThumbnailUtc).TotalMilliseconds < 1000) return;
        lastThumbnailUtc = DateTime.UtcNow;
        try
        {
            var (base64, width, height) = Thumbnail.Render(frame, currentTargetRow, lastLevels);
            log.Frame(base64, width, height);
        }
        catch { }
    }

    void Tap((int X, int Y) point)
    {
        CheckStop();
        adb.Tap(point.X, point.Y);
    }

    /// <summary>Waits the minimum transition delay, then polls until the predicate holds or the timeout passes.</summary>
    Frame? WaitFor(Func<Frame, bool> predicate, int timeoutMs, int intervalMs = 60)
    {
        Thread.Sleep(options.TransitionDelayMs);
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (true)
        {
            var frame = Capture();
            if (predicate(frame)) return frame;
            if (DateTime.UtcNow > deadline) return null;
            Thread.Sleep(intervalMs);
        }
    }

    /// <summary>Polls until two consecutive frames show the same stat panel (animations finished).</summary>
    Frame WaitForSettle(int maxMs, Frame? first = null)
    {
        if (first is null) Thread.Sleep(options.TransitionDelayMs);
        var previous = first ?? Capture();
        var deadline = DateTime.UtcNow.AddMilliseconds(maxMs);
        while (DateTime.UtcNow < deadline)
        {
            Thread.Sleep(80);
            var current = Capture();
            if (current.SameStatPanel(previous)) return current;
            previous = current;
        }
        return previous;
    }

    // ------------------------------------------------------------------ reading the screen

    /// <summary>
    /// Pixel detection, with OCR confirming or overriding MAX when the percentage text is readable.
    /// OCR costs ~50 ms per row, so it only runs on rows the pixels call Max (to confirm) and on the
    /// stat being refined (so a Max misread as Red cannot be refined forever).
    /// </summary>
    Level[] Levels(Frame frame, int focusRow = -1)
    {
        var levels = Detector.DetectLevels(frame);
        var percents = new double?[6];
        if (ocr is not null && !Detector.HasConfirmDialog(frame))
        {
            for (var row = 0; row < levels.Length; row++)
            {
                if (levels[row] != Level.Max && !(row == focusRow && levels[row] == Level.Red)) continue;
                var reading = ocr.ReadStatPercent(frame, row);
                if (reading is null) continue;
                percents[row] = reading.Value.Current;
                lastCap = reading.Value.Max;
                if (IsMaxReading(reading.Value) && levels[row] != Level.Max)
                {
                    log.Info($"OCR: row {row + 1} reads {reading.Value.Current}%/{reading.Value.Max}%; treating as Max.");
                    levels[row] = Level.Max;
                }
                else if (!IsMaxReading(reading.Value) && levels[row] == Level.Max && ConfirmDemotion(row, reading.Value))
                {
                    levels[row] = Level.Red;
                }
            }
        }
        for (var row = 0; row < 6; row++)
        {
            if (percents[row] is not null) lastPercents[row] = percents[row];
            else if (lastLevels is not null && lastLevels[row] != levels[row]) lastPercents[row] = null; // stale once the bar changed
        }
        lastLevels = levels;
        return levels;
    }

    /// <summary>Forget everything read from the previous pet's panel.</summary>
    void ForgetPet()
    {
        Array.Clear(lastPercents);
        lastCap = null;
        lastLevels = null;
    }

    /// <summary>
    /// The glow of the post-replace animation makes every bar read as Max for a second or two. A
    /// first reading with four or more Max rows that OCR could not confirm is re-captured.
    /// </summary>
    Level[] SuspiciousMaxGuard(ref Frame frame, Level[] levels)
    {
        for (var attempt = 0; attempt < 4; attempt++)
        {
            var maxRows = Enumerable.Range(0, 6).Where(row => levels[row] == Level.Max).ToArray();
            if (maxRows.Length < 4 || maxRows.Any(row => lastPercents[row] is not null)) return levels;
            log.Warn($"  {maxRows.Length} rows read as Max with no OCR confirmation; waiting for the screen to settle.");
            if (attempt == 0) diagnostics.Save(frame, "suspicious-all-max");
            Thread.Sleep(500);
            frame = EnsureMainScreen(Capture());
            levels = Levels(frame);
        }
        return levels;
    }

    double? Cap => ocr is null ? null : lastCap;
    double? lastCap;

    static bool IsMaxReading((double Current, double Max) reading) => reading.Current >= reading.Max - 0.005;

    /// <summary>
    /// Demoting a pixel-Max to Red makes the controller refine that stat, so a single OCR reading is
    /// not enough: a blurred or animating frame can drop a digit ("7.4%" for "17.4%"). Demote only when
    /// a fresh capture, with no dialog up, reads the same conclusion and the value is not absurdly low.
    /// </summary>
    bool ConfirmDemotion(int row, (double Current, double Max) first)
    {
        lastCap = first.Max;
        Thread.Sleep(250);
        var fresh = Capture();
        if (Detector.HasConfirmDialog(fresh)) return false;
        if (Detector.DetectLevels(fresh)[row] != Level.Max) { log.Info($"OCR: row {row + 1} read {first.Current}%/{first.Max}%; fresh pixels agree it is not Max."); return true; }
        var second = ocr!.ReadStatPercent(fresh, row);
        if (second is null || IsMaxReading(second.Value) || second.Value.Current < second.Value.Max * 0.5)
        {
            log.Info($"OCR: row {row + 1} read {first.Current}%/{first.Max}% but a fresh read did not confirm; keeping Max.");
            return false;
        }
        log.Info($"OCR: row {row + 1} reads {second.Value.Current}%/{second.Value.Max}% twice; not Max.");
        return true;
    }

    void EmitLevels(Stat[] stats, Level[] levels)
    {
        // Fill in the cap from any OCR reading we have made so the UI can show "14.59 / 17.4".
        if (lastCap is null && ocr is not null)
        {
            for (var row = 0; row < 6 && lastCap is null; row++)
                if (levels[row] == Level.Max && lastPercents[row] is { } value) lastCap = value;
        }
        log.Levels(stats, levels, lastPercents.ToArray(), lastCap);
    }

    /// <summary>
    /// A Confirm Replacement dialog that is still open blurs the whole screen and makes every reading
    /// wrong. Confirm it straight away: it is the prompt for the replacement we just asked for.
    /// </summary>
    Frame EnsureNoDialog(Frame frame)
    {
        if (!Detector.HasConfirmDialog(frame)) return frame;
        log.Info("  Confirm dialog is open; confirming.");
        ConfirmDialog();
        return WaitFor(f => !Detector.HasConfirmDialog(f) && !Detector.HasResultButtons(f), 2000) ?? Capture();
    }

    /// <summary>
    /// The main loops expect the pet screen. A result screen left over from an earlier run (Retry and
    /// Replace showing) reads as nonsense levels and swallows the next-pet tap, so settle it first:
    /// replace on an overall-positive roll, retry otherwise, then wait for the pet screen.
    /// </summary>
    Frame EnsureMainScreen(Frame frame)
    {
        frame = EnsureNoDialog(frame);
        if (!Detector.HasResultButtons(frame)) return frame;
        log.Warn("Result screen is open from an earlier action; resolving it before reading the pet.");
        diagnostics.Save(frame, "leftover-result");
        var sign = DetectOverallWithRetries(ref frame);
        if (sign == Sign.Positive)
        {
            TapReplace();
            return AcceptReplacement();
        }
        return RetryAndVerify(frame, sign) ?? Capture();
    }

    /// <summary>
    /// Records one stone as spent. A stone goes on every roll: a Refine from the pet screen and every
    /// Retry that the game actually took. Replace only keeps the roll already paid for, so it is free.
    /// </summary>
    void CountStone(string action)
    {
        tapsTotal++;
        log.Stone(action);
    }

    void TapReplace()
    {
        log.Info("  Replace: keeping this roll.");
        Tap(Taps.Replace);
    }

    /// <summary>
    /// True when a Refine tap from this frame starts a new roll (and so costs a stone). On the result
    /// screen the Refine position falls between Retry and Replace and does nothing.
    /// </summary>
    bool IsFreshRefine(Frame current) => !ReferenceEquals(current, retryFrame) && !Detector.HasResultButtons(current);

    /// <summary>The frame a verified Retry returned. It can be mid-transition with the buttons hidden, yet a roll is open.</summary>
    Frame? retryFrame;

    /// <summary>The last result frame known to be fully drawn; a retry from it needs no second settle.</summary>
    Frame? settledResult;

    DateTime lastAttemptUtc;

    /// <summary>Holds each attempt to the configured pace (max stones per hour) so the loop never runs flat out.</summary>
    void Pace()
    {
        if (options.MaxRate <= 0) return;
        var interval = TimeSpan.FromMilliseconds(3_600_000.0 / options.MaxRate);
        var wait = lastAttemptUtc + interval - DateTime.UtcNow;
        if (wait > TimeSpan.Zero) Thread.Sleep(wait);
        lastAttemptUtc = DateTime.UtcNow;
    }

    /// <summary>
    /// Waits for the result screen after Refine, then for the roll to finish drawing. The buttons show
    /// before the change figures have faded in; a frame from that moment is no baseline for telling
    /// whether a later Retry registered, and a tap sent during the fade-in is dropped by the game.
    /// </summary>
    Frame? WaitForResultScreen()
    {
        var result = WaitFor(Detector.HasResultButtons, 4000, 40);
        return result is null ? null : SettleResult(result);
    }

    /// <summary>
    /// Captures until two consecutive frames show the same roll (bounded), and returns the last one.
    /// Returns a frame without result buttons as soon as one turns up: the screen moved on.
    /// </summary>
    Frame SettleResult(Frame frame)
    {
        if (ReferenceEquals(frame, settledResult)) return frame;
        var deadline = DateTime.UtcNow.AddMilliseconds(900);
        while (DateTime.UtcNow < deadline)
        {
            var next = Capture();
            if (!Detector.HasResultButtons(next)) return next;
            var same = Detector.SameRoll(next, frame);
            frame = next;
            if (same)
            {
                settledResult = frame;
                return frame;
            }
        }
        return frame;
    }

    /// <summary>
    /// Taps Retry and only counts the stone once the result screen actually shows a new roll. A tap
    /// sent while the screen is still fading in is dropped by the game; without this check the same
    /// roll is re-read, counted as another attempt, and the tap count races ahead of the real spend.
    /// Returns the new frame, or null when the warning dialog took over and a Replace was done
    /// instead, or when there was no result screen to retry.
    /// </summary>
    Frame? RetryAndVerify(Frame before, Sign sign)
    {
        // The comparison below needs a finished frame of the current roll as its baseline.
        before = SettleResult(before);
        if (!Detector.HasResultButtons(before)) return null;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            Tap(Taps.Retry);
            Thread.Sleep(options.TransitionDelayMs);
            var deadline = DateTime.UtcNow.AddMilliseconds(attempt == 0 ? 700 : 1200);
            while (DateTime.UtcNow < deadline)
            {
                var frame = Capture();
                if (Detector.HasRefinementDialog(frame))
                {
                    if (sign != Sign.Negative) { ConfirmDialog(); continue; }
                    Tap(Taps.DialogCancel);
                    WaitFor(f => !Detector.HasRefinementDialog(f), 1500);
                    TapReplace();
                    AcceptReplacement();
                    return null;
                }
                if (!Detector.HasResultButtons(frame) || !Detector.SameRoll(frame, before))
                {
                    CountStone("Retry");
                    retryFrame = frame;
                    return frame;
                }
                Thread.Sleep(30);
            }
            log.Warn("  Retry tap was not registered (same roll still showing); tapping again.");
        }
        log.Warn("  Retry did not take after three taps; re-reading the screen.");
        return null;
    }

    /// <summary>
    /// Reads the on-screen stone counter and anchors the "used" figure on it: the tap count only fills
    /// the gap between readings. A reading that jumps more than 20% from the last one is held back
    /// until a second read agrees, which filters OCR slips.
    /// </summary>
    void ReadStones(Frame frame, bool force = false)
    {
        if (ocr is null) return;
        if (!force && attemptsSinceStoneCheck < StoneCheckInterval(stonesLast, options.MinStones)) return;
        var reading = ocr.ReadStoneCount(frame, stonesLast);
        if (reading is null) return; // unreadable frame: try again on the next attempt rather than a full interval later
        attemptsSinceStoneCheck = 0;
        if (stonesLast is not null && Math.Abs(reading.Value - stonesLast.Value) > stonesLast.Value * 0.2)
        {
            if (stonesPending == reading) { stonesPending = null; }
            else { stonesPending = reading; log.Info($"Stone counter read {reading:N0}, far from {stonesLast:N0}; waiting for a second read."); return; }
        }
        stonesPending = null;
        if (stonesAtStart is null) { stonesAtStart = reading; tapsAtAnchor = tapsTotal; }
        stonesLast = reading;
        // "Used" is the stones counted from verified rolls; drift compares that count with the drop on
        // the counter. Above 10,000 the counter only shows hundreds, so small drift there is rounding.
        var counterDelta = stonesAtStart.Value - reading.Value;
        var tapsSinceAnchor = tapsTotal - tapsAtAnchor;
        var drift = tapsSinceAnchor - counterDelta;
        var used = tapsTotal;
        log.Stones(reading.Value, used, tapsTotal, drift);
        if (Math.Abs(drift) > 150)
            log.Warn($"Tap count ({tapsTotal}) and stone counter ({used:N0} used) disagree by {drift:+#;-#;0}; some taps may have been dropped or missed.");
        if (options.MinStones > 0 && reading.Value <= options.MinStones)
        {
            log.Warn($"Stone count {reading.Value:N0} has reached the floor of {options.MinStones:N0}; stopping safely.");
            telegram.Send($"Kingshot stopped: {reading.Value:N0} stones left, at your floor of {options.MinStones:N0}.");
            outOfStones = true;
        }
    }

    /// <summary>
    /// How many attempts may pass between reads of the stone counter. Reading costs an OCR pass, so
    /// far from the floor it happens every 20 attempts. An attempt spends at most one stone, so
    /// checking after half the remaining margin cannot run past the floor; close to it every attempt
    /// is checked. (Above 10,000 the counter is shown in hundreds, which limits the precision there.)
    /// </summary>
    public static int StoneCheckInterval(int? lastReading, int floor)
    {
        const int Relaxed = 20;
        if (floor <= 0 || lastReading is null) return Relaxed;
        return Math.Clamp((lastReading.Value - floor) / 2, 1, Relaxed);
    }

    /// <summary>True when the run must stop: the Get More popup is up or the stone floor was crossed.</summary>
    bool MustStop(Frame frame)
    {
        if (Detector.HasGetMoreDialog(frame))
        {
            log.Warn("Get More page detected; stopping safely.");
            diagnostics.Save(frame, "get-more");
            outOfStones = true;
            return true;
        }
        ReadStones(frame);
        return outOfStones;
    }

    void Progress(int doneInCurrentUnit)
    {
        if (progressTotal > 0) log.Progress(Math.Min(progressTotal, progressBase + doneInCurrentUnit), progressTotal);
    }

    void EmitStatus(string? phase = null, string? pet = null, string? target = null)
    {
        log.Status(phase, pet, target, currentTargetRow, phaseIndex, phasesTotal, petIndex, options.Pets, phaseRows);
    }

    // ------------------------------------------------------------------ entry

    public void Run()
    {
        var stats = options.Priority;
        switch (options.Mode)
        {
            case Mode.Priority:
                progressTotal = stats.Length;
                phaseRows = stats.Select(stat => stat.Row).ToArray();
                EmitStatus(phase: "Priority", pet: "current");
                RunPriorityMode(stats, notify: true);
                break;
            case Mode.Sequence:
                progressTotal = options.Pets * stats.Length;
                phaseRows = stats.Select(stat => stat.Row).ToArray();
                RunSequence(stats, "Chain", notifyCompletion: true);
                break;
            case Mode.Promote:
                RunPromotion(stats);
                break;
            case Mode.PromoteThree:
                RunPromotion(new[] { Stats.All[1], Stats.All[4], Stats.All[2] });
                break;
        }
    }

    // ------------------------------------------------------------------ modes

    void RunOverallMode()
    {
        log.Info($"Overall-power mode; stopping at all {options.OverallTargetColor} or higher.");
        currentTargetRow = -1;
        EmitStatus(target: "Overall power");
        Frame? current = null;
        while (true)
        {
            PausePoint();
            current = EnsureMainScreen(current ?? Capture());
            if (MustStop(current)) return;
            var levels = Levels(current);
            EmitLevels(Stats.All, levels);
            var purpleOrHigher = levels.Count(level => level >= Level.Purple);
            var blueCount = levels.Count(level => level == Level.Blue);
            if (options.Mode != Mode.Priority && purpleOrHigher == 5 && blueCount == 1)
            {
                log.Info("Five stats reached purple or higher and one remains blue; handing off to priority mode.");
                return;
            }
            if (levels.All(level => level >= options.OverallTargetColor))
            {
                if (options.Mode == Mode.Priority) telegram.Send($"Kingshot overall mode finished: all six stats reached {options.OverallTargetColor} or higher.");
                return;
            }

            attemptsSinceStoneCheck++;
            Pace();
            var fresh = IsFreshRefine(current);
            Tap(Taps.Refine);
            var result = WaitForResultScreen();
            if (result is null)
            {
                log.Warn("Result screen did not appear after Refine.");
                diagnostics.Save(LastFrame!, "no-result-screen");
                current = null;
                continue;
            }
            if (fresh) CountStone("Refine");
            var sign = DetectOverallWithRetries(ref result);
            if (sign == Sign.Positive)
            {
                TapReplace();
                current = AcceptReplacement(levels);
            }
            else if (sign == Sign.Negative)
            {
                current = RetryAndVerify(result, sign);
            }
            else
            {
                log.Warn("Could not detect the overall result; stopping safely.");
                diagnostics.Save(result, "unknown-overall");
                outOfStones = true;
                return;
            }
        }
    }

    Sign DetectOverallWithRetries(ref Frame result)
    {
        var sign = Detector.DetectOverallSign(result);
        for (var retry = 0; sign == Sign.Unknown && retry < options.UnknownRetries; retry++)
        {
            Thread.Sleep(300);
            result = Capture();
            sign = Detector.DetectOverallSign(result);
        }
        return sign;
    }

    void RunPriorityMode(Stat[] stats, bool notify)
    {
        log.Info($"Priority mode; stopping at all {options.TargetColor} or higher for: {string.Join(", ", stats.Select(stat => stat.Name))}.");
        var priorityStart = 0;
        Level[]? previous = null;
        while (!outOfStones)
        {
            PausePoint();
            var frame = EnsureMainScreen(Capture());
            if (MustStop(frame)) return;
            if (stonesAtStart is null) ReadStones(frame, force: true);
            var levels = PlausibleLevels(ref frame, previous);
            levels = SuspiciousMaxGuard(ref frame, levels);
            previous = levels;
            EmitLevels(Stats.All, levels);
            Progress(stats.Count(stat => levels[stat.Row] >= options.TargetColor));
            if (stats.All(stat => levels[stat.Row] >= options.TargetColor))
            {
                // Declaring a pet finished moves the chain on, so insist on a second reading that agrees.
                Thread.Sleep(400);
                var check = EnsureMainScreen(Capture());
                var again = Levels(check);
                if (!stats.All(stat => again[stat.Row] >= options.TargetColor))
                {
                    log.Warn("  Second reading disagrees that every stat is at target; continuing.");
                    previous = again;
                    continue;
                }
                if (notify) telegram.Send($"Kingshot priority mode finished: all {stats.Length} stats reached {options.TargetColor} or higher.");
                return;
            }

            // If an earlier stat regressed or was misdetected, restart the cycle instead of skipping it.
            if (stats.Take(priorityStart).Any(stat => levels[stat.Row] < options.TargetColor))
                priorityStart = 0;

            Stat? target = null;
            var targetIndex = -1;
            for (var offset = 0; offset < stats.Length; offset++)
            {
                var index = (priorityStart + offset) % stats.Length;
                if (levels[stats[index].Row] < options.TargetColor)
                {
                    target = stats[index];
                    targetIndex = index;
                    break;
                }
            }
            if (target is null) return;
            log.Info($"Priority target: {target.Name} ({levels[target.Row]}); cursor {targetIndex + 1}/{stats.Length}");
            currentTargetRow = target.Row;
            EmitStatus(target: $"{target.Name} ({levels[target.Row]})");
            RunPriorityAttempt(target, stats, targetIndex, frame);
            priorityStart = (targetIndex + 1) % stats.Length;
        }
    }

    void RunPriorityAttempt(Stat target, Stat[] stats, int targetIndex, Frame? current)
    {
        var attempts = 0;
        while (!outOfStones && attempts < MaxAttemptsPerStat)
        {
            PausePoint();
            current = EnsureNoDialog(current ?? Capture());
            if (MustStop(current)) return;
            var levels = Levels(current, target.Row);
            if (stats.Take(targetIndex).Any(stat => levels[stat.Row] < options.TargetColor))
            {
                log.Info("  Earlier priority stat is below the threshold; restarting priority selection.");
                return;
            }
            var startingLevel = levels[target.Row];
            if (startingLevel >= options.TargetColor)
            {
                log.Info($"  {target.Name} is already {startingLevel}; skipping Refine.");
                return;
            }

            attempts++;
            attemptsSinceStoneCheck++;
            attemptsByStat[target.Name] = attemptsByStat.GetValueOrDefault(target.Name) + 1;
            Pace();
            var fresh = IsFreshRefine(current);
            Tap(Taps.Refine);
            var result = WaitForResultScreen();
            if (result is null)
            {
                log.Warn("  Result screen did not appear after Refine.");
                diagnostics.Save(LastFrame!, "no-result-screen");
                current = null;
                continue;
            }
            if (fresh) CountStone("Refine");

            var sign = Detector.DetectResultSign(result, target.Row);
            var overall = Detector.DetectOverallSign(result);
            for (var retry = 0; sign == Sign.Unknown && overall == Sign.Unknown && retry < options.UnknownRetries; retry++)
            {
                Thread.Sleep(300);
                result = Capture();
                sign = Detector.DetectResultSign(result, target.Row);
                overall = Detector.DetectOverallSign(result);
            }
            if (sign == Sign.Unknown && overall == Sign.Unknown)
                diagnostics.Save(result, $"unknown-result-row{target.Row + 1}");
            log.Attempt(target.Name, attemptsByStat[target.Name], sign, overall);

            if (sign == Sign.Positive || (sign == Sign.Unknown && overall == Sign.Positive))
            {
                TapReplace();
                var accepted = AcceptReplacement(levels);
                var acceptedLevels = Levels(accepted, target.Row);
                EmitLevels(Stats.All, acceptedLevels);
                current = accepted;
                var newLevel = acceptedLevels[target.Row];
                if (newLevel >= options.TargetColor)
                {
                    log.StatDone(target.Name, attemptsByStat[target.Name], newLevel);
                    return;
                }
                if (newLevel != startingLevel) return;
            }
            else
            {
                current = RetryAndVerify(result, sign);
            }
        }
    }

    /// <summary>After Replace: confirm the prompt the moment it shows, then wait until the main screen settles.</summary>
    Frame AcceptReplacement(Level[]? before = null)
    {
        Thread.Sleep(options.TransitionDelayMs);
        var deadline = DateTime.UtcNow.AddMilliseconds(3000);
        var cleanFrames = 0;
        Frame? main = null;
        while (DateTime.UtcNow < deadline)
        {
            var frame = Capture();
            if (Detector.HasConfirmDialog(frame))
            {
                ConfirmDialog();
                cleanFrames = 0;
                deadline = DateTime.UtcNow.AddMilliseconds(3000);
                continue;
            }
            if (!Detector.HasResultButtons(frame))
            {
                if (++cleanFrames >= 2) { main = frame; break; }
            }
            else cleanFrames = 0;
            Thread.Sleep(30);
        }
        var settled = WaitForSettle(600, main);
        return before is null ? settled : WaitForPlausibleLevels(settled, before);
    }

    /// <summary>Taps Confirm right away and makes sure the dialog actually closed (a tap during the fade-in is dropped).</summary>
    void ConfirmDialog()
    {
        for (var attempt = 0; attempt < 4; attempt++)
        {
            Tap(Taps.ConfirmYes);
            var deadline = DateTime.UtcNow.AddMilliseconds(700);
            while (DateTime.UtcNow < deadline)
            {
                if (!Detector.HasConfirmDialog(Capture())) return;
                Thread.Sleep(40);
            }
            log.Warn("  Confirm dialog is still open after tapping Confirm; tapping again.");
        }
    }

    /// <summary>
    /// A replacement changes one stat, so a frame where two or more rows changed level was captured
    /// mid-animation (bars fading read as Grey/Orange). Re-capture until the reading is plausible.
    /// </summary>
    Frame WaitForPlausibleLevels(Frame frame, Level[] before)
    {
        for (var attempt = 0; attempt < 4; attempt++)
        {
            frame = EnsureNoDialog(frame);
            var levels = Detector.DetectLevels(frame);
            var changed = levels.Where((level, row) => level != before[row]).Count();
            if (changed <= 1) return frame;
            log.Warn($"  Implausible reading ({changed} stats changed at once); re-capturing.");
            if (attempt == 0) diagnostics.Save(frame, "implausible-levels");
            Thread.Sleep(350);
            frame = Capture();
        }
        return frame;
    }

    /// <summary>Priority-mode levels with the same mid-animation guard, so a fading panel never picks a wrong target.</summary>
    Level[] PlausibleLevels(ref Frame frame, Level[]? previous)
    {
        frame = EnsureNoDialog(frame);
        var levels = Levels(frame);
        if (previous is null) return levels;
        for (var attempt = 0; attempt < 4; attempt++)
        {
            var changed = levels.Where((level, row) => level != previous[row]).Count();
            if (changed <= 1) return levels;
            log.Warn($"  Implausible reading ({changed} stats changed at once); re-capturing.");
            Thread.Sleep(350);
            frame = EnsureNoDialog(Capture());
            levels = Levels(frame);
        }
        return levels;
    }

    // ------------------------------------------------------------------ chains

    bool RunSequence(Stat[] stats, string phaseLabel, bool notifyCompletion)
    {
        var pets = options.Pets;
        for (var pet = 1; pet <= pets && !outOfStones; pet++)
        {
            petIndex = pet;
            EmitStatus(phase: phaseLabel, pet: $"{pet}/{pets}");
            log.Info($"{phaseLabel}: pet {pet}/{pets}");
            RunOverallMode();
            if (outOfStones) return false;
            RunPriorityMode(stats, notify: false);
            if (outOfStones) return false;

            progressBase += stats.Length;
            Progress(0);
            log.Info($"{phaseLabel}: pet {pet}/{pets} reached both thresholds.");
            if (pet == pets) break;

            log.Info("Moving to the next pet.");
            var settled = SwitchPet(Taps.NextPet);
            ReadStones(settled, force: true);
        }
        if (outOfStones) return false;
        var message = $"Kingshot chain complete: all {pets} pets reached the configured thresholds ({phaseLabel}).";
        log.Info(message);
        if (notifyCompletion) telegram.Send(message);
        return true;
    }

    /// <summary>
    /// Taps a pet arrow and verifies the stat panel actually changed; a tap into an animation or a
    /// leftover screen is swallowed, which would otherwise count a phantom pet.
    /// </summary>
    Frame SwitchPet((int X, int Y) arrow)
    {
        var before = EnsureMainScreen(Capture());
        Frame after = before;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            Tap(arrow);
            after = WaitForSettle(2500);
            if (!after.SameStatPanel(before)) break;
            log.Warn("  Pet did not change after the arrow tap; tapping again.");
            before = EnsureMainScreen(after);
        }
        ForgetPet();
        return after;
    }

    void ReturnToFirstPet()
    {
        log.Info("Returning to the first pet.");
        for (var pet = 1; pet < options.Pets; pet++)
        {
            Tap(Taps.PreviousPet);
            WaitForSettle(800);
        }
        ForgetPet();
    }

    /// <summary>
    /// Phase 1: the first three priority stats to the target on every pet.
    /// Phase 2: back to the first pet, the remaining stats to the target on every pet.
    /// </summary>
    void RunPromotion(Stat[] stats)
    {
        var groups = new[] { stats.Take(3).ToArray(), stats.Skip(3).ToArray() }.Where(group => group.Length > 0).ToArray();
        progressTotal = groups.Sum(group => group.Length) * options.Pets;
        phasesTotal = groups.Length;
        log.Info($"Promotion mode: {options.Pets} pets, threshold {options.TargetColor}.");
        for (var phase = 0; phase < groups.Length; phase++)
            log.Info($"Phase {phase + 1} stats: {string.Join(", ", groups[phase].Select(stat => stat.Name))}");

        for (var phase = 0; phase < groups.Length; phase++)
        {
            phaseIndex = phase;
            phaseRows = groups[phase].Select(stat => stat.Row).ToArray();
            var label = $"Phase {phase + 1}/{groups.Length}";
            log.Info($"{label}: {string.Join(", ", groups[phase].Select(stat => stat.Name))} to {options.TargetColor} on {options.Pets} pets.");
            if (!RunSequence(groups[phase], label, notifyCompletion: false)) return;
            if (phase == groups.Length - 1)
            {
                telegram.Send($"Kingshot promotion complete: all {stats.Length} priority stats reached {options.TargetColor} on all {options.Pets} pets.");
                return;
            }
            telegram.Send($"Kingshot promotion phase {phase + 1} complete on all {options.Pets} pets; returning to the first pet for phase {phase + 2}.");
            ReturnToFirstPet();
        }
    }
}
