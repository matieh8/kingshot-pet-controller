namespace Kingshot.Controller;

public enum TaskResult
{
    /// <summary>The task did its work; a repeating task runs again after its interval.</summary>
    Completed,
    /// <summary>The task has nothing left to do (for example, out of stones) and must not run again.</summary>
    Retire
}

/// <summary>One entry in the task list: what to run and how often. A null interval means run once.</summary>
public sealed record ScheduledTask(string Id, TimeSpan? Interval, Func<TaskResult> Run);

/// <summary>
/// Runs the task list. Tasks are tried in list order, so an earlier task wins when two are due at
/// once. A repeating task is due again one interval after it finishes. The run ends when no task is
/// left: every run-once task has run and every repeating task has retired.
///
/// With a single task an error ends the run, as it always has. With several, an error is reported,
/// the task is retried on its next turn, and it is dropped after three failures in a row so one
/// broken task cannot stall the rest.
/// </summary>
public sealed class Scheduler
{
    public const int MaxConsecutiveFailures = 3;
    static readonly TimeSpan FailureRetryDelay = TimeSpan.FromSeconds(60);

    sealed class Entry
    {
        public required ScheduledTask Task;
        public DateTime Due;
        public int Failures;
        public int Runs;
    }

    readonly List<Entry> entries;
    readonly Func<DateTime> now;
    readonly Action<TimeSpan> idle;
    readonly Log log;
    readonly bool failFast;

    /// <summary>Called when a task throws in a multi-task run (save a frame, send a notification).</summary>
    public Action<string, Exception>? OnTaskError { get; set; }

    /// <param name="now">The clock.</param>
    /// <param name="idle">Waits for the given time; throws <see cref="StopRequestedException"/> to end the run.</param>
    public Scheduler(IEnumerable<ScheduledTask> tasks, Func<DateTime> now, Action<TimeSpan> idle, Log log)
    {
        this.now = now;
        this.idle = idle;
        this.log = log;
        var start = now();
        entries = tasks.Select(task => new Entry { Task = task, Due = start }).ToList();
        failFast = entries.Count == 1;
    }

    public void Run()
    {
        while (entries.Count > 0)
        {
            var current = now();
            var entry = entries.FirstOrDefault(item => item.Due <= current);
            if (entry is null)
            {
                var next = entries.MinBy(item => item.Due)!;
                log.TaskState(next.Task.Id, "waiting", (int)Math.Ceiling((next.Due - current).TotalSeconds));
                idle(next.Due - current);
                continue;
            }
            RunOne(entry);
        }
    }

    void RunOne(Entry entry)
    {
        var task = entry.Task;
        entry.Runs++;
        log.TaskState(task.Id, "started", run: entry.Runs);
        TaskResult result;
        try
        {
            result = task.Run();
            entry.Failures = 0;
        }
        catch (StopRequestedException)
        {
            throw;
        }
        catch (Exception error) when (!failFast)
        {
            entry.Failures++;
            log.Error($"Task {task.Id} failed ({entry.Failures}/{MaxConsecutiveFailures}): {error.GetType().Name}: {error.Message}");
            OnTaskError?.Invoke(task.Id, error);
            if (entry.Failures >= MaxConsecutiveFailures)
            {
                log.Error($"Task {task.Id} failed {MaxConsecutiveFailures} times in a row; dropping it for this run.");
                log.TaskState(task.Id, "dropped", run: entry.Runs);
                entries.Remove(entry);
                return;
            }
            var retry = task.Interval is { } interval && interval < FailureRetryDelay ? interval : FailureRetryDelay;
            entry.Due = now() + retry;
            log.TaskState(task.Id, "failed", (int)retry.TotalSeconds, entry.Runs);
            return;
        }

        if (result == TaskResult.Retire || task.Interval is null)
        {
            log.TaskState(task.Id, "finished", run: entry.Runs);
            entries.Remove(entry);
            return;
        }
        entry.Due = now() + task.Interval.Value;
        log.TaskState(task.Id, "done", (int)task.Interval.Value.TotalSeconds, entry.Runs);
    }

    /// <summary>
    /// Parses "pet,watchdog:600,capture:5": task ids in priority order, each with an optional repeat
    /// interval in seconds. No interval means run once.
    /// </summary>
    public static List<(string Id, TimeSpan? Interval)> ParseSpec(string spec)
    {
        var result = new List<(string, TimeSpan?)>();
        foreach (var item in spec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = item.Split(':', 2);
            var id = parts[0].Trim().ToLowerInvariant();
            if (id.Length == 0) continue;
            TimeSpan? interval = null;
            if (parts.Length == 2)
            {
                if (!int.TryParse(parts[1], out var seconds) || seconds < 1)
                    throw new ArgumentException($"Task '{item}': the interval must be a whole number of seconds, 1 or more.");
                interval = TimeSpan.FromSeconds(seconds);
            }
            if (result.Any(existing => existing.Item1 == id))
                throw new ArgumentException($"Task '{id}' is listed twice.");
            result.Add((id, interval));
        }
        return result;
    }
}
