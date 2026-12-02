namespace Kingshot.Controller;

/// <summary>
/// What every task shares: the device, the log, and the stop/pause switches. Tasks capture and tap
/// through here so a stop or pause request reaches whichever task is running.
/// </summary>
public sealed class Session
{
    volatile bool stopRequested;
    volatile bool pauseRequested;
    DateTime lastThumbnailUtc;

    public Options Options { get; }
    public AdbClient Adb { get; }
    public Log Log { get; }
    public Diagnostics Diagnostics { get; }
    public Telegram Telegram { get; }
    public OcrReader? Ocr { get; }
    public Frame? LastFrame { get; private set; }

    /// <summary>Draws the running task's overlay on the live thumbnail; null sends the plain frame.</summary>
    public Func<Frame, (string Base64, int Width, int Height)>? ThumbnailRenderer { get; set; }

    public Session(Options options, AdbClient adb, Log log, Diagnostics diagnostics, Telegram telegram, OcrReader? ocr)
    {
        Options = options;
        Adb = adb;
        Log = log;
        Diagnostics = diagnostics;
        Telegram = telegram;
        Ocr = ocr;
    }

    public void RequestStop() => stopRequested = true;
    public void RequestPause(bool pause) => pauseRequested = pause;

    public void CheckStop()
    {
        if (stopRequested) throw new StopRequestedException();
    }

    /// <summary>A point between game actions where pausing leaves the screen in a sane state.</summary>
    public void PausePoint()
    {
        CheckStop();
        if (!pauseRequested) return;
        Log.Paused(true);
        while (pauseRequested)
        {
            Thread.Sleep(200);
            CheckStop();
        }
        Log.Paused(false);
    }

    public Frame Capture()
    {
        CheckStop();
        LastFrame = Adb.Capture();
        MaybeEmitThumbnail(LastFrame);
        return LastFrame;
    }

    void MaybeEmitThumbnail(Frame frame)
    {
        if (!Options.Thumbnails || (DateTime.UtcNow - lastThumbnailUtc).TotalMilliseconds < 1000) return;
        lastThumbnailUtc = DateTime.UtcNow;
        try
        {
            var (base64, width, height) = ThumbnailRenderer?.Invoke(frame) ?? Thumbnail.Render(frame, -1, null);
            Log.Frame(base64, width, height);
        }
        catch { }
    }

    public void Tap((int X, int Y) point)
    {
        CheckStop();
        Adb.Tap(point.X, point.Y);
    }

    /// <summary>Waits the minimum transition delay, then polls until the predicate holds or the timeout passes.</summary>
    public Frame? WaitFor(Func<Frame, bool> predicate, int timeoutMs, int intervalMs = 60)
    {
        Thread.Sleep(Options.TransitionDelayMs);
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (true)
        {
            var frame = Capture();
            if (predicate(frame)) return frame;
            if (DateTime.UtcNow > deadline) return null;
            Thread.Sleep(intervalMs);
        }
    }

    /// <summary>Sleeps in short slices so a stop or pause request is honoured while idle between tasks.</summary>
    public void Idle(TimeSpan duration)
    {
        var deadline = DateTime.UtcNow + duration;
        while (true)
        {
            PausePoint();
            var left = deadline - DateTime.UtcNow;
            if (left <= TimeSpan.Zero) return;
            Thread.Sleep(left < TimeSpan.FromMilliseconds(200) ? left : TimeSpan.FromMilliseconds(200));
        }
    }
}
