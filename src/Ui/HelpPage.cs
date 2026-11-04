using System.Diagnostics;
using static Kingshot.Ui.L;

namespace Kingshot.Ui;

/// <summary>In-app help: modes, phases, colours, pacing, OCR, running, troubleshooting.</summary>
public sealed class HelpPage : UserControl
{
    readonly RichTextBox text = new() { ReadOnly = true, Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, BackColor = Theme.Card, ForeColor = Theme.Text, DetectUrls = false, Font = new Font("Segoe UI", 9.75F) };

    public HelpPage()
    {
        Dock = DockStyle.Fill;
        BackColor = Theme.Background;
        Padding = new Padding(22, 18, 24, 18);
        var header = PageHeader.Build(T("Help"), T("How the modes work and what each setting means."));

        var actions = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 56, Padding = new Padding(0, 14, 0, 0), BackColor = Color.Transparent };
        var guide = new RoundedButton { Text = T("Open setup guide"), Width = Chinese ? 130 : 140, Height = 34, BackColor = Theme.Start, ForeColor = Color.FromArgb(8, 20, 31), Margin = new Padding(0, 0, 8, 0) };
        guide.Click += (_, _) => OpenGuide();
        var hint = new Label { Text = T("The setup guide is a step-by-step page for a new PC: emulator, resolution, install, first run."), AutoSize = true, ForeColor = Theme.Muted, Font = new Font("Segoe UI", 8.5F), Padding = new Padding(4, 9, 0, 0) };
        actions.Controls.AddRange(new Control[] { guide, hint });

        var card = Forms.PaddedCard(T("GUIDE"), text, 20);
        var host = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Padding = new Padding(0, 14, 0, 0) };
        card.Dock = DockStyle.Fill;
        host.Controls.Add(card);

        Controls.Add(host);
        Controls.Add(actions);
        Controls.Add(header);
        Render();
    }

    void Render()
    {
        text.Clear();
        using var heading = new Font("Segoe UI Semibold", 11F, FontStyle.Bold);
        using var body = new Font("Segoe UI", 9.75F);
        foreach (var section in HelpContent.Get())
        {
            text.SelectionFont = heading;
            text.SelectionColor = Theme.Accent;
            text.AppendText(section.Heading + Environment.NewLine);
            text.SelectionFont = body;
            text.SelectionColor = Theme.Text;
            foreach (var paragraph in section.Paragraphs)
                text.AppendText(paragraph + Environment.NewLine + Environment.NewLine);
        }
        text.SelectionStart = 0;
        text.ScrollToCaret();
    }

    public static string? GuidePath()
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "Setup Guide.html"),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "docs", "Setup Guide.html")),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "docs", "Setup Guide.html")),
        };
        return candidates.FirstOrDefault(File.Exists);
    }

    void OpenGuide()
    {
        var path = GuidePath();
        if (path is null)
        {
            MessageBox.Show(T("Setup Guide.html was not found next to the app."), T("Help"));
            return;
        }
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }
}
