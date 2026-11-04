using System.Diagnostics;
using System.Globalization;
using static Kingshot.Ui.L;

namespace Kingshot.Ui;

/// <summary>Past runs, read from the controller's log files.</summary>
public sealed class HistoryPage : UserControl
{
    readonly string directory;
    readonly ListView runs = new() { View = View.Details, FullRowSelect = true, HeaderStyle = ColumnHeaderStyle.Nonclickable, Dock = DockStyle.Fill, MultiSelect = false };

    public HistoryPage(string logDirectory)
    {
        directory = logDirectory;
        Dock = DockStyle.Fill;
        BackColor = Theme.Background;
        Padding = new Padding(22, 18, 24, 18);
        var header = PageHeader.Build(T("History"), T("Every run writes a log file; the last 30 are kept."));

        var actions = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 56, Padding = new Padding(0, 14, 0, 0), BackColor = Color.Transparent };
        var open = new RoundedButton { Text = T("Open selected"), Width = 120, Height = 34, Margin = new Padding(0, 0, 8, 0) };
        open.Click += (_, _) => OpenSelected();
        var folder = new RoundedButton { Text = T("Open folder"), Width = 110, Height = 34, Margin = new Padding(0, 0, 8, 0) };
        folder.Click += (_, _) => { Directory.CreateDirectory(directory); Process.Start(new ProcessStartInfo("explorer.exe", $"\"{directory}\"") { UseShellExecute = true }); };
        var refresh = new RoundedButton { Text = T("Refresh"), Width = 90, Height = 34 };
        refresh.Click += (_, _) => Reload();
        actions.Controls.AddRange(new Control[] { open, folder, refresh });

        runs.Columns.Add(T("Started"), 150);
        runs.Columns.Add(T("Duration"), 90);
        runs.Columns.Add(T("Stones"), 80);
        runs.Columns.Add(T("Rate / h"), 80);
        runs.Columns.Add(T("Warnings"), 80);
        runs.Columns.Add(T("Ended with"), 420);
        runs.DoubleClick += (_, _) => OpenSelected();
        Forms.DarkListView(runs);
        var card = Forms.PaddedCard(T("RUNS"), runs);
        var host = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Padding = new Padding(0, 14, 0, 0) };
        card.Dock = DockStyle.Fill;
        host.Controls.Add(card);

        Controls.Add(host);
        Controls.Add(actions);
        Controls.Add(header);
    }

    public void Reload()
    {
        runs.Items.Clear();
        if (!Directory.Exists(directory)) return;
        foreach (var file in new DirectoryInfo(directory).GetFiles("run-*.log").OrderByDescending(f => f.Name).Take(30))
        {
            try
            {
                var lines = File.ReadAllLines(file.FullName);
                if (lines.Length == 0) continue;
                var started = file.Name.Length >= 19 && DateTime.TryParseExact(file.Name.Substring(4, 15), "yyyyMMdd-HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var startedAt) ? startedAt : file.CreationTime;
                var first = ParseTime(lines[0]);
                var last = ParseTime(lines[^1]);
                var duration = first is not null && last is not null
                    ? (last >= first ? last.Value - first.Value : last.Value.AddDays(1) - first.Value) // crossed midnight
                    : TimeSpan.Zero;
                var stones = lines.Count(line => line.Contains("STONE_CONSUMED", StringComparison.Ordinal));
                var warnings = lines.Count(line => line.Contains(" WARN:", StringComparison.Ordinal));
                var rate = duration.TotalHours > 0 ? stones / duration.TotalHours : 0;
                static string Body(string line) => line.Length > 13 ? line[13..] : line;
                var ending = lines.Select(Body).LastOrDefault(text =>
                    text.StartsWith("Controller ", StringComparison.Ordinal) || text.StartsWith("ERROR", StringComparison.Ordinal) || text.Contains("complete", StringComparison.OrdinalIgnoreCase))
                    ?? T("Stopped without a closing message (window closed or process killed).");
                var item = new ListViewItem(new[] { started.ToString("yyyy-MM-dd HH:mm"), duration.ToString(@"h\:mm\:ss"), stones.ToString("N0"), rate.ToString("N0"), warnings.ToString(), ending }) { Tag = file.FullName };
                runs.Items.Add(item);
            }
            catch { }
        }
    }

    static DateTime? ParseTime(string line) =>
        line.Length >= 12 && TimeSpan.TryParseExact(line[..12], @"hh\:mm\:ss\.fff", CultureInfo.InvariantCulture, out var time) ? DateTime.Today + time : null;

    void OpenSelected()
    {
        if (runs.SelectedItems.Count == 0) return;
        Process.Start(new ProcessStartInfo((string)runs.SelectedItems[0].Tag!) { UseShellExecute = true });
    }
}
