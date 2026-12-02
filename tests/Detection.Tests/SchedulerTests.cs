using Kingshot.Controller;
using Xunit;

namespace Detection.Tests;

/// <summary>Scheduler behaviour on a fake clock: no device, no sleeping.</summary>
public class SchedulerTests
{
    sealed class Harness
    {
        public DateTime Now = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        public readonly DateTime Start;
        public readonly List<string> Ran = new();
        public readonly List<string> Errors = new();
        public TimeSpan StopAfter = TimeSpan.FromHours(1);

        public Harness() => Start = Now;

        public double Elapsed => (Now - Start).TotalSeconds;

        public ScheduledTask Task(string id, int? everySeconds, Func<TaskResult>? body = null, int takesSeconds = 0)
            => new(id, everySeconds is null ? null : TimeSpan.FromSeconds(everySeconds.Value), () =>
            {
                Ran.Add($"{id}@{Elapsed}");
                Now += TimeSpan.FromSeconds(takesSeconds);
                return body?.Invoke() ?? TaskResult.Completed;
            });

        public void Run(params ScheduledTask[] tasks)
        {
            using var log = new Log(json: false, logDirectory: null);
            var scheduler = new Scheduler(tasks, () => Now, wait =>
            {
                Now += wait;
                if (Now - Start >= StopAfter) throw new StopRequestedException();
            }, log) { OnTaskError = (id, error) => Errors.Add($"{id}:{error.Message}") };
            scheduler.Run();
        }
    }

    [Fact]
    public void A_single_run_once_task_runs_once_and_the_run_ends()
    {
        var h = new Harness();
        h.Run(h.Task("pet", null));
        Assert.Equal(new[] { "pet@0" }, h.Ran);
    }

    [Fact]
    public void Tasks_due_together_run_in_list_order()
    {
        var h = new Harness();
        h.Run(h.Task("a", null), h.Task("b", null), h.Task("c", null));
        Assert.Equal(new[] { "a@0", "b@0", "c@0" }, h.Ran);
    }

    [Fact]
    public void A_repeating_task_is_due_one_interval_after_it_finishes()
    {
        var h = new Harness { StopAfter = TimeSpan.FromSeconds(250) };
        Assert.Throws<StopRequestedException>(() => h.Run(h.Task("help", 100, takesSeconds: 10)));
        Assert.Equal(new[] { "help@0", "help@110", "help@220" }, h.Ran);
    }

    [Fact]
    public void An_earlier_task_wins_when_both_are_due()
    {
        var h = new Harness { StopAfter = TimeSpan.FromSeconds(100) };
        Assert.Throws<StopRequestedException>(() => h.Run(h.Task("first", 60), h.Task("second", 30)));
        Assert.Equal(new[] { "first@0", "second@0", "second@30", "first@60", "second@60", "second@90" }, h.Ran);
    }

    [Fact]
    public void A_retired_repeating_task_does_not_run_again_and_the_run_ends_when_none_are_left()
    {
        var h = new Harness();
        var runs = 0;
        h.Run(h.Task("pet", 10, () => ++runs == 3 ? TaskResult.Retire : TaskResult.Completed));
        Assert.Equal(new[] { "pet@0", "pet@10", "pet@20" }, h.Ran);
    }

    [Fact]
    public void With_one_task_an_error_ends_the_run()
    {
        var h = new Harness();
        Assert.Throws<InvalidOperationException>(() => h.Run(h.Task("pet", null, () => throw new InvalidOperationException("boom"))));
        Assert.Empty(h.Errors);
    }

    [Fact]
    public void With_several_tasks_a_failing_one_is_retried_then_dropped_and_the_others_carry_on()
    {
        var h = new Harness { StopAfter = TimeSpan.FromSeconds(400) };
        Assert.Throws<StopRequestedException>(() => h.Run(
            h.Task("bad", 300, () => throw new InvalidOperationException("boom")),
            h.Task("good", 100)));
        Assert.Equal(new[] { "bad@0", "bad@60", "bad@120" }, h.Ran.Where(item => item.StartsWith("bad")));
        Assert.Equal(3, h.Errors.Count);
        Assert.Equal(new[] { "good@0", "good@100", "good@200", "good@300" }, h.Ran.Where(item => item.StartsWith("good")));
    }

    [Fact]
    public void A_success_resets_the_failure_count()
    {
        var h = new Harness { StopAfter = TimeSpan.FromSeconds(500) };
        var calls = 0;
        Assert.Throws<StopRequestedException>(() => h.Run(
            h.Task("flaky", 50, () => ++calls % 2 == 1 ? throw new InvalidOperationException("boom") : TaskResult.Completed),
            h.Task("other", 1000)));
        Assert.True(h.Ran.Count(item => item.StartsWith("flaky")) > 6);
    }

    [Fact]
    public void A_stop_request_inside_a_task_ends_the_run_even_with_several_tasks()
    {
        var h = new Harness();
        Assert.Throws<StopRequestedException>(() => h.Run(h.Task("a", 10, () => throw new StopRequestedException()), h.Task("b", 10)));
        Assert.Equal(new[] { "a@0" }, h.Ran);
    }

    [Fact]
    public void ParseSpec_reads_ids_and_intervals()
    {
        var spec = Scheduler.ParseSpec(" Pet , watchdog:600,capture:5 ");
        Assert.Equal(new (string, TimeSpan?)[] { ("pet", null), ("watchdog", TimeSpan.FromSeconds(600)), ("capture", TimeSpan.FromSeconds(5)) }, spec);
    }

    [Theory]
    [InlineData("pet:0")]
    [InlineData("pet:abc")]
    [InlineData("pet,pet:5")]
    public void ParseSpec_rejects_bad_input(string value)
    {
        Assert.Throws<ArgumentException>(() => Scheduler.ParseSpec(value));
    }

    [Fact]
    public void Every_registered_task_can_be_created_and_unknown_ids_are_rejected()
    {
        foreach (var id in TaskRegistry.Ids) Assert.Equal(id, TaskRegistry.Create(id).Id);
        Assert.Throws<ArgumentException>(() => TaskRegistry.Create("nope"));
    }
}
