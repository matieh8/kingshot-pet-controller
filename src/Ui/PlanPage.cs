using static Kingshot.Ui.L;

namespace Kingshot.Ui;

/// <summary>What to run: mode, pets, targets, priority order, stone floor, OCR.</summary>
public sealed class PlanPage : UserControl
{
    public static readonly string[] ModeNames = { "Priority mode", "Auto chain", "Auto chain + promote priority", "Auto chain + promote 3 stats" };
    static readonly string[] ModeHints =
    {
        "Refines the six stats in priority order on the current pet until each reaches the priority color.",
        "Overall refinement to the overall color, then priority refinement to the priority color, on every pet in the chain.",
        "Phase 1: the first three priority stats to the priority color on every pet. Phase 2: back to pet 1 for the remaining three.",
        "Chain over every pet refining only Infantry Health, Archer Lethality and Cavalry Lethality to the priority color."
    };
    public static readonly string[] ColorNames = { "Grey", "Green", "Blue", "Purple", "Orange", "Red", "MAX" };

    public readonly ComboBox Mode = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    public readonly ComboBox TargetColor = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    public readonly ComboBox OverallTargetColor = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    public readonly NumericUpDown Pets = new() { Minimum = 1, Maximum = 50, Value = 15 };
    public readonly NumericUpDown MinStones = new() { Minimum = 0, Maximum = 10_000_000, Increment = 100, ThousandsSeparator = true };
    public readonly CheckBox Ocr = new() { Text = T("Confirm MAX and read the stone counter with OCR"), Checked = true, AutoSize = true };
    public readonly CheckBox Thumbnails = new() { Text = T("Show the live emulator frame with detection boxes"), Checked = true, AutoSize = true };
    public readonly ListBox Priority = new() { IntegralHeight = false };
    readonly Label modeHint = new() { AutoSize = false, ForeColor = Theme.Muted, Font = new Font("Segoe UI", 8.5F), Padding = new Padding(24, 0, 24, 6) };
    public event Action? SaveRequested;

    /// <summary>English colour name for the controller's command line, whatever the display language.</summary>
    public string TargetColorName => ColorNames[Math.Clamp(TargetColor.SelectedIndex, 0, ColorNames.Length - 1)];
    public string OverallTargetColorName => ColorNames[Math.Clamp(OverallTargetColor.SelectedIndex, 0, ColorNames.Length - 1)];

    public PlanPage()
    {
        Dock = DockStyle.Fill;
        BackColor = Theme.Background;
        Padding = new Padding(22, 18, 24, 18);
        Mode.Items.AddRange(ModeNames.Select(name => (object)T(name)).ToArray());
        TargetColor.Items.AddRange(ColorNames.Select(name => (object)T(name)).ToArray());
        OverallTargetColor.Items.AddRange(ColorNames.Select(name => (object)T(name)).ToArray());
        Mode.SelectedIndexChanged += (_, _) => UpdateHint();

        var header = PageHeader.Build(T("Plan"), T("What the next run will do. Settings are saved when you press Start."));

        var workflow = Forms.SettingsTable(5);
        Forms.AddSetting(workflow, T("Mode"), Mode, 0, 0, 3);
        Forms.AddSetting(workflow, T("Pets in chain"), Pets, 0, 1, 1);
        Forms.AddSetting(workflow, T("Priority stops at"), TargetColor, 2, 1, 1);
        Forms.AddSetting(workflow, T("Overall stops at"), OverallTargetColor, 0, 2, 1);
        Forms.AddSetting(workflow, T("Stone floor (0 = off)"), MinStones, 2, 2, 1);
        Ocr.Margin = new Padding(0, 6, 0, 0);
        workflow.Controls.Add(Ocr, 1, 3);
        workflow.SetColumnSpan(Ocr, 3);
        Thumbnails.Margin = new Padding(0, 6, 0, 0);
        workflow.Controls.Add(Thumbnails, 1, 4);
        workflow.SetColumnSpan(Thumbnails, 3);
        var workflowCard = Forms.Card(T("WORKFLOW"), workflow, modeHint);

        var orderPanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 3, Padding = new Padding(24, 8, 24, 4), BackColor = Color.Transparent };
        orderPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        orderPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 104));
        orderPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        orderPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        orderPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Priority.Dock = DockStyle.Fill;
        Priority.Margin = new Padding(0, 0, 10, 0);
        Priority.DrawMode = DrawMode.OwnerDrawFixed;
        Priority.ItemHeight = 26;
        Priority.DrawItem += DrawPriorityItem;
        orderPanel.Controls.Add(Priority, 0, 0);
        orderPanel.SetRowSpan(Priority, 3);
        var up = new RoundedButton { Text = T("Move up"), Width = 92, Height = 32, Margin = new Padding(0, 0, 0, 6) };
        var down = new RoundedButton { Text = T("Move down"), Width = 92, Height = 32 };
        up.Click += (_, _) => MoveSelected(-1);
        down.Click += (_, _) => MoveSelected(1);
        orderPanel.Controls.Add(up, 1, 0);
        orderPanel.Controls.Add(down, 1, 1);
        var orderHint = new Label { Text = T("Promote mode: items 1–3 are phase 1, items 4–6 are phase 2."), AutoSize = false, ForeColor = Theme.Muted, Font = new Font("Segoe UI", 8.5F), Padding = new Padding(24, 0, 24, 6) };
        var orderCard = Forms.Card(T("PRIORITY ORDER"), orderPanel, orderHint);

        var row = new TableLayoutPanel { Dock = DockStyle.Top, Height = 300, ColumnCount = 2, RowCount = 1, BackColor = Color.Transparent, Padding = new Padding(0, 14, 0, 0) };
        row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
        workflowCard.Dock = DockStyle.Fill; workflowCard.Margin = new Padding(0, 0, 8, 0);
        orderCard.Dock = DockStyle.Fill; orderCard.Margin = new Padding(8, 0, 0, 0);
        row.Controls.Add(workflowCard, 0, 0);
        row.Controls.Add(orderCard, 1, 0);

        var actions = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 56, Padding = new Padding(0, 14, 0, 0), BackColor = Color.Transparent };
        var save = new RoundedButton { Text = T("Save plan"), Width = 110, Height = 34 };
        save.Click += (_, _) => SaveRequested?.Invoke();
        actions.Controls.Add(save);

        Controls.Add(actions);
        Controls.Add(row);
        Controls.Add(header);
        UpdateHint();
    }

    void DrawPriorityItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        var selected = (e.State & DrawItemState.Selected) != 0;
        using var background = new SolidBrush(selected ? Color.FromArgb(26, 34, 56) : Theme.Field);
        e.Graphics.FillRectangle(background, e.Bounds);
        var phaseOne = e.Index < 3;
        using var number = new SolidBrush(phaseOne ? Color.FromArgb(245, 197, 66) : Theme.Muted);
        using var text = new SolidBrush(Theme.Text);
        using var mono = new Font("Consolas", 8.5F);
        e.Graphics.DrawString((e.Index + 1).ToString(), mono, number, e.Bounds.X + 8, e.Bounds.Y + 6);
        e.Graphics.DrawString(Stat(Priority.Items[e.Index].ToString() ?? ""), e.Font ?? Font, text, e.Bounds.X + 28, e.Bounds.Y + 4);
        if (e.Index == 2)
        {
            using var pen = new Pen(Color.FromArgb(60, 68, 100), 1) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash };
            e.Graphics.DrawLine(pen, e.Bounds.X + 6, e.Bounds.Bottom - 1, e.Bounds.Right - 6, e.Bounds.Bottom - 1);
        }
    }

    void MoveSelected(int direction)
    {
        var index = Priority.SelectedIndex;
        var next = index + direction;
        if (index < 0 || next < 0 || next >= Priority.Items.Count) return;
        var item = Priority.Items[index];
        Priority.Items.RemoveAt(index);
        Priority.Items.Insert(next, item);
        Priority.SelectedIndex = next;
    }

    void UpdateHint()
    {
        modeHint.Text = T(ModeHints[Math.Clamp(Mode.SelectedIndex, 0, ModeHints.Length - 1)]);
        var chain = Mode.SelectedIndex >= 1;
        Pets.Enabled = chain;
        OverallTargetColor.Enabled = chain;
    }

    public void Apply(Settings settings)
    {
        Mode.SelectedIndex = Math.Clamp(settings.Mode, 0, Mode.Items.Count - 1);
        Pets.Value = Math.Clamp(settings.Pets, (int)Pets.Minimum, (int)Pets.Maximum);
        MinStones.Value = Math.Clamp(settings.MinStones, (int)MinStones.Minimum, (int)MinStones.Maximum);
        Ocr.Checked = settings.Ocr;
        Thumbnails.Checked = settings.Thumbnails;
        TargetColor.SelectedIndex = Math.Clamp(settings.TargetColor, 0, TargetColor.Items.Count - 1);
        OverallTargetColor.SelectedIndex = Math.Clamp(settings.OverallTargetColor, 0, OverallTargetColor.Items.Count - 1);
        Priority.Items.Clear();
        Priority.Items.AddRange(settings.Priority.Cast<object>().ToArray()); // English names; drawn translated
        UpdateHint();
    }

    public void Collect(Settings settings)
    {
        settings.Mode = Mode.SelectedIndex;
        settings.Pets = (int)Pets.Value;
        settings.MinStones = (int)MinStones.Value;
        settings.Ocr = Ocr.Checked;
        settings.Thumbnails = Thumbnails.Checked;
        settings.TargetColor = TargetColor.SelectedIndex;
        settings.OverallTargetColor = OverallTargetColor.SelectedIndex;
        settings.Priority = Priority.Items.Cast<string>().ToArray();
    }
}

/// <summary>Shared layout helpers for the settings-style pages.</summary>
public static class Forms
{
    public static TableLayoutPanel SettingsTable(int rows)
    {
        var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = rows, Padding = new Padding(24, 6, 24, 0), BackColor = Color.Transparent };
        for (var row = 0; row < rows; row++) table.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 160));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 160));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        return table;
    }

    public static void AddSetting(TableLayoutPanel panel, string label, Control control, int column, int row, int span)
    {
        panel.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Padding = new Padding(0, 8, 0, 0), ForeColor = Ui.Theme.LabelText, Font = new Font("Segoe UI", 9F) }, column, row);
        control.Margin = new Padding(0, 3, 10, 3);
        control.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        panel.Controls.Add(control, column + 1, row);
        if (span > 1) panel.SetColumnSpan(control, span);
    }

    public static CardPanel Card(string title, Control body, Control? footer = null)
    {
        var card = new CardPanel { Padding = new Padding(2) };
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Color.Transparent, Margin = Padding.Empty };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, footer is null ? 8 : 40));
        layout.Controls.Add(new Label { Text = title, AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.BottomLeft, Padding = new Padding(22, 0, 0, 0), ForeColor = Ui.Theme.Accent, Font = new Font("Segoe UI Semibold", 8F, FontStyle.Bold), BackColor = Color.Transparent, Margin = Padding.Empty }, 0, 0);
        body.Dock = DockStyle.Fill;
        body.Margin = Padding.Empty;
        layout.Controls.Add(body, 0, 1);
        if (footer is not null)
        {
            footer.Dock = DockStyle.Fill;
            footer.Margin = Padding.Empty;
            layout.Controls.Add(footer, 0, 2);
        }
        card.Controls.Add(layout);
        return card;
    }

    /// <summary>Owner-draws a ListView in the dark theme: header, rows and selection.</summary>
    public static void DarkListView(ListView list)
    {
        list.OwnerDraw = true;
        list.BorderStyle = BorderStyle.None;
        list.FullRowSelect = true;
        list.HideSelection = false;
        void Fit()
        {
            if (list.Columns.Count == 0) return;
            var others = 0;
            for (var i = 0; i < list.Columns.Count - 1; i++) others += list.Columns[i].Width;
            list.Columns[^1].Width = Math.Max(60, list.ClientSize.Width - others);
        }
        list.Resize += (_, _) => Fit();
        list.HandleCreated += (_, _) => Fit();
        list.DrawColumnHeader += (_, e) =>
        {
            using var background = new SolidBrush(Color.FromArgb(20, 25, 42));
            e.Graphics.FillRectangle(background, e.Bounds);
            using var line = new Pen(Color.FromArgb(38, 44, 70));
            e.Graphics.DrawLine(line, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            using var font = new Font("Segoe UI Semibold", 8F, FontStyle.Bold);
            TextRenderer.DrawText(e.Graphics, e.Header?.Text ?? "", font, new Rectangle(e.Bounds.X + 8, e.Bounds.Y, e.Bounds.Width - 8, e.Bounds.Height), Ui.Theme.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        };
        list.DrawItem += (_, e) =>
        {
            var selected = (e.State & ListViewItemStates.Selected) != 0;
            using var background = new SolidBrush(selected ? Color.FromArgb(26, 34, 56) : list.BackColor);
            e.Graphics.FillRectangle(background, e.Bounds);
        };
        list.DrawSubItem += (_, e) =>
        {
            var selected = (e.ItemState & ListViewItemStates.Selected) != 0;
            var bounds = new Rectangle(e.Bounds.X + 6, e.Bounds.Y, e.Bounds.Width - 8, e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, e.SubItem?.Text ?? "", list.Font, bounds, selected ? Ui.Theme.Text : Color.FromArgb(200, 208, 230), TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };
    }

    /// <summary>A card whose body sits inside a padded panel, so lists and pictures do not touch the card edge.</summary>
    public static CardPanel PaddedCard(string title, Control body, int padding = 16)
    {
        var host = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Padding = new Padding(padding, 4, padding, padding) };
        body.Dock = DockStyle.Fill;
        host.Controls.Add(body);
        return Card(title, host);
    }

    public static void Theme(Control parent)
    {
        foreach (Control control in parent.Controls)
        {
            switch (control)
            {
                case TextBox textBox: textBox.BackColor = Ui.Theme.Field; textBox.ForeColor = Ui.Theme.Text; textBox.BorderStyle = BorderStyle.FixedSingle; break;
                case ListBox listBox: listBox.BackColor = Ui.Theme.Field; listBox.ForeColor = Ui.Theme.Text; listBox.BorderStyle = BorderStyle.FixedSingle; break;
                case ListView listView: listView.BackColor = Ui.Theme.Field; listView.ForeColor = Ui.Theme.Text; break;
                case ComboBox comboBox: comboBox.BackColor = Ui.Theme.Field; comboBox.ForeColor = Ui.Theme.Text; comboBox.FlatStyle = FlatStyle.Flat; break;
                case NumericUpDown numeric: numeric.BackColor = Ui.Theme.Field; numeric.ForeColor = Ui.Theme.Text; numeric.BorderStyle = BorderStyle.FixedSingle; break;
                case CheckBox checkBox: checkBox.ForeColor = Ui.Theme.LabelText; checkBox.BackColor = Color.Transparent; break;
                case Label label when label.ForeColor == SystemColors.ControlText: label.ForeColor = Color.FromArgb(210, 216, 232); break;
            }
            if (control.HasChildren) Theme(control);
        }
    }
}

public static class PageHeader
{
    public static Control Build(string title, string subtitle)
    {
        var panel = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 54, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Color.Transparent };
        panel.Controls.Add(new Label { Text = title, AutoSize = true, ForeColor = Ui.Theme.Text, Font = new Font("Segoe UI Semibold", 15F, FontStyle.Bold), Margin = Padding.Empty });
        panel.Controls.Add(new Label { Text = subtitle, AutoSize = true, ForeColor = Ui.Theme.Muted, Font = new Font("Segoe UI", 9F), Margin = new Padding(1, 0, 0, 0) });
        return panel;
    }
}
