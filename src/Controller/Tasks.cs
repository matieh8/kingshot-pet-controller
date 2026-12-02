namespace Kingshot.Controller;

/// <summary>
/// One automated activity. A task starts from whatever screen the game is on, does its work through
/// the <see cref="Session"/>, and returns. Add a task by implementing this and registering it in
/// <see cref="TaskRegistry"/>.
/// </summary>
public interface IGameTask
{
    /// <summary>Lower-case name used in --tasks.</summary>
    string Id { get; }
    string Description { get; }
    TaskResult Run(Session session);
}

public static class TaskRegistry
{
    static readonly Dictionary<string, Func<IGameTask>> Factories = new()
    {
        ["pet"] = () => new PetRefineTask(),
        ["watchdog"] = () => new WatchdogTask(),
        ["capture"] = () => new CaptureTask(),
    };

    public static IEnumerable<string> Ids => Factories.Keys;

    public static IGameTask Create(string id)
        => Factories.TryGetValue(id, out var factory)
            ? factory()
            : throw new ArgumentException($"Unknown task '{id}'. Known tasks: {string.Join(", ", Factories.Keys)}.");
}

/// <summary>Pet refinement, in the mode chosen by the options. Expects the pet screen to be open.</summary>
public sealed class PetRefineTask : IGameTask
{
    public string Id => "pet";
    public string Description => "Refine pet stats (expects the pet screen to be open).";
    public bool StoppedForStones { get; private set; }

    public TaskResult Run(Session session)
    {
        var runner = new Runner(session);
        try
        {
            runner.Run();
        }
        finally
        {
            session.ThumbnailRenderer = null;
        }
        StoppedForStones = runner.StoppedForStones;
        // Out of stones: running again would only hit the same wall.
        return StoppedForStones ? TaskResult.Retire : TaskResult.Completed;
    }
}

/// <summary>Brings Kingshot back to the foreground if it crashed or was switched away from.</summary>
public sealed class WatchdogTask : IGameTask
{
    public string Id => "watchdog";
    public string Description => "Relaunch Kingshot if it is no longer in the foreground.";

    public TaskResult Run(Session session)
    {
        session.Adb.RequireDevice();
        if (session.Adb.IsKingshotForeground()) return TaskResult.Completed;
        session.Log.Warn("Kingshot is not in the foreground; launching it.");
        session.Adb.LaunchKingshot();
        return TaskResult.Completed;
    }
}

/// <summary>
/// Saves the current screen as a PNG without tapping anything. Run it on a timer while playing by
/// hand to collect the frames a new task's detector is built and tested against.
/// </summary>
public sealed class CaptureTask : IGameTask
{
    public string Id => "capture";
    public string Description => "Save the current screen to the captures folder (taps nothing).";

    public TaskResult Run(Session session)
    {
        var frame = session.Capture();
        var directory = session.Options.CapturesDirectory;
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, $"{DateTime.Now:yyyyMMdd-HHmmss-fff}.png");
        frame.Save(path);
        session.Log.Info($"Captured {frame.Width}x{frame.Height} to {path}");
        return TaskResult.Completed;
    }
}
