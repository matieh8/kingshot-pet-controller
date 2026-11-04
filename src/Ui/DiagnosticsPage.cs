using System.Diagnostics;
using static Kingshot.Ui.L;

namespace Kingshot.Ui;

/// <summary>Probe the screen, and browse the frames the detector could not read.</summary>
public sealed class DiagnosticsPage : UserControl
{
    readonly string directory;
    readonly ListView frames = new() { View = View.Details, FullRowSelect = true, HeaderStyle = ColumnHeaderStyle.Nonclickable, Dock = DockStyle.Fill, MultiSelect = false };
    readonly PictureBox preview = new() { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.FromArgb(10, 13, 23) };
    readonly Label previewNote = new() { Dock = DockStyle.Bottom, Height = 24, ForeColor = Theme.Muted, Font = new Font("Segoe UI", 8.5F), TextAlign = ContentAlignment.MiddleLeft };
    public event Action? ProbeRequested;

    public DiagnosticsPage(string diagnosticsDirectory)
    {
        directory = diagnosticsDirectory;
        Dock = DockStyle.Fill;
        BackColor = Theme.Background;
        Padding = new Padding(22, 18, 24, 18);
        var header = PageHeader.Build(T("Diagnostics"), T("Check what the detector sees before a run, and review frames it could not read."));

        var actions = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 56, Padding = new Padding(0, 14, 0, 0), BackColor = Color.Transparent };
        var probe = new RoundedButton { Text = T("Probe screen"), Width = 120, Height = 34, BackColor = Theme.Start, ForeColor = Color.FromArgb(8, 20, 31), Margin = new Padding(0, 0, 8, 0) };
        probe.Click += (_, _) => ProbeRequested?.Invoke();
        var open = new RoundedButton { Text = T("Open folder"), Width = 110, Height = 34, Margin = new Padding(0, 0, 8, 0) };
        open.Click += (_, _) => { Directory.CreateDirectory(directory); Process.Start(new ProcessStartInfo("explorer.exe", $"\"{directory}\"") { UseShellExecute = true }); };
        var refresh = new RoundedButton { Text = T("Refresh"), Width = 90, Height = 34, Margin = new Padding(0, 0, 8, 0) };
        refresh.Click += (_, _) => Reload();
        var hint = new Label { Text = T("Probe captures one frame, reports every row plus the stone count, and taps nothing."), AutoSize = true, ForeColor = Theme.Muted, Font = new Font("Segoe UI", 8.5F), Padding = new Padding(4, 9, 0, 0) };
        actions.Controls.AddRange(new Control[] { probe, open, refresh, hint });

        frames.Columns.Add(T("Saved"), 150);
        frames.Columns.Add(T("Reason"), 220);
        frames.Columns.Add(T("Size"), 70);
        frames.SelectedIndexChanged += (_, _) => ShowSelected();
        Forms.DarkListView(frames);
        var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Color.Transparent, Padding = new Padding(0, 14, 0, 0) };
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
        var listCard = Forms.PaddedCard(T("SAVED FRAMES"), frames);
        listCard.Dock = DockStyle.Fill; listCard.Margin = new Padding(0, 0, 8, 0);
        var previewHost = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Padding = new Padding(16, 4, 16, 8) };
        previewHost.Controls.Add(preview);
        previewHost.Controls.Add(previewNote);
        var previewCard = Forms.Card(T("PREVIEW"), previewHost);
        previewCard.Dock = DockStyle.Fill; previewCard.Margin = new Padding(8, 0, 0, 0);
        body.Controls.Add(listCard, 0, 0);
        body.Controls.Add(previewCard, 1, 0);

        Controls.Add(body);
        Controls.Add(actions);
        Controls.Add(header);
    }

    public void Reload()
    {
        frames.Items.Clear();
        if (!Directory.Exists(directory)) return;
        foreach (var file in new DirectoryInfo(directory).GetFiles("*.png").OrderByDescending(f => f.Name).Take(200))
        {
            var parts = file.Name[..^4].Split('-', 4);
            var reason = parts.Length == 4 ? parts[3].Replace('-', ' ') : file.Name;
            var item = new ListViewItem(new[] { file.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss"), reason, $"{file.Length / 1024} KB" }) { Tag = file.FullName };
            frames.Items.Add(item);
        }
        if (frames.Items.Count > 0) frames.Items[0].Selected = true;
    }

    void ShowSelected()
    {
        if (frames.SelectedItems.Count == 0) return;
        var path = (string)frames.SelectedItems[0].Tag!;
        try
        {
            using var stream = File.OpenRead(path);
            var image = Image.FromStream(stream);
            preview.Image?.Dispose();
            preview.Image = image;
            previewNote.Text = Path.GetFileName(path);
        }
        catch (Exception error)
        {
            previewNote.Text = T("Could not open: ") + error.Message;
        }
    }
}
