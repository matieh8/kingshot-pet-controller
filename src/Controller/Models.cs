namespace Kingshot.Controller;

public enum Level { Grey, Green, Blue, Purple, Orange, Red, Max }

public enum Sign { Positive, Negative, Unknown }

public sealed record Stat(string Name, int Row);

public static class Stats
{
    public static readonly Stat[] All =
    {
        new("Infantry Lethality", 0),
        new("Infantry Health", 1),
        new("Cavalry Lethality", 2),
        new("Cavalry Health", 3),
        new("Archer Lethality", 4),
        new("Archer Health", 5)
    };

    /// <summary>Parses "1,4,2" style row lists; unspecified rows are appended in screen order.</summary>
    public static Stat[] ParsePriority(string value)
    {
        var selected = value.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(item => int.TryParse(item.Trim(), out var row) ? row : -1)
            .Where(row => row >= 0 && row < All.Length)
            .Distinct()
            .Select(row => All[row])
            .ToList();
        selected.AddRange(All.Where(stat => selected.All(item => item.Row != stat.Row)));
        return selected.ToArray();
    }

    public static Level ParseLevel(string value, Level fallback = Level.Red) => value.Trim().ToLowerInvariant() switch
    {
        "grey" or "gray" => Level.Grey,
        "green" => Level.Green,
        "blue" => Level.Blue,
        "purple" => Level.Purple,
        "orange" => Level.Orange,
        "red" => Level.Red,
        "max" => Level.Max,
        _ => fallback
    };
}

public sealed class StopRequestedException : Exception
{
    public StopRequestedException() : base("Stop requested.") { }
}
