using System.Drawing.Drawing2D;

namespace Kingshot.Ui;

public static class LevelColors
{
    public static readonly Color[] ByLevel =
    {
        Color.FromArgb(107, 115, 144), // Grey
        Color.FromArgb(34, 197, 94),   // Green
        Color.FromArgb(59, 130, 246),  // Blue
        Color.FromArgb(168, 85, 247),  // Purple
        Color.FromArgb(249, 115, 22),  // Orange
        Color.FromArgb(229, 72, 77),   // Red
        Color.FromArgb(245, 197, 66)   // Max
    };
    public static readonly double[] DefaultFill = { 0.10, 0.25, 0.40, 0.55, 0.70, 0.85, 1.0 };
    public static Color For(int level) => level < 0 || level >= ByLevel.Length ? Color.FromArgb(58, 65, 96) : ByLevel[level];
}

/// <summary>A KPI tile: small caption, big monospace value, one-line footnote.</summary>
public sealed class KpiCard : CardPanel
{
    readonly Label caption = new() { AutoSize = true, ForeColor = Theme.Muted, Font = new Font("Segoe UI Semibold", 8F, FontStyle.Bold) };
    readonly Label value = new() { AutoSize = true, ForeColor = Theme.Text, Font = new Font("Consolas", 19F, FontStyle.Bold) };
    readonly Label note = new() { AutoSize = true, ForeColor = Theme.Muted, Font = new Font("Segoe UI", 8.5F) };

    public KpiCard(string title, bool compact = false)
    {
        Padding = compact ? new Padding(12, 7, 10, 6) : new Padding(14, 10, 14, 10);
        if (compact) { value.Font = new Font("Consolas", 13F, FontStyle.Bold); note.Font = new Font("Segoe UI", 8F); }
        caption.Text = title.ToUpperInvariant();
        var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Color.Transparent };
        caption.Margin = new Padding(0, 0, 0, 2);
        value.Margin = new Padding(-2, 0, 0, 0);
        note.Margin = new Padding(0, 0, 0, 0);
        stack.Controls.AddRange(new Control[] { caption, value, note });
        Controls.Add(stack);
    }

    public Color ValueColor { set => this.value.ForeColor = value; }
    public void Set(string valueText, string noteText) { value.Text = valueText; note.Text = noteText; }
}

/// <summary>The six stat rows, drawn like the game's panel: name, bar, reading, level badge.</summary>
public sealed class StatBarsControl : Control
{
    RunState? state;
    public StatBarsControl()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Card;
    }
    public void Bind(RunState runState) { state = runState; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Backdrop(this, BackColor));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        if (state is null) return;
        using var nameFont = new Font("Segoe UI", 9F);
        using var boldFont = new Font("Segoe UI Semibold", 9F, FontStyle.Bold);
        using var monoFont = new Font("Consolas", 9F);
        using var badgeFont = new Font("Segoe UI Semibold", 7.5F, FontStyle.Bold);
        var rowHeight = Math.Max(26, (Height - 6) / 6);
        const int nameWidth = 130;
        const int readingWidth = 96;
        const int badgeWidth = 46;
        var barX = nameWidth + 8;
        var barWidth = Math.Max(40, Width - nameWidth - readingWidth - badgeWidth - 30);
        for (var row = 0; row < 6; row++)
        {
            var y = 3 + row * rowHeight;
            var centerY = y + rowHeight / 2;
            var level = state.Levels[row];
            var isTarget = row == state.TargetRow;
            var inPhase = state.PhaseRows.Contains(row);
            var color = LevelColors.For(level);

            // name
            using (var brush = new SolidBrush(isTarget || inPhase ? Theme.Text : Color.FromArgb(174, 182, 207)))
            {
                var nameX = 0;
                if (isTarget)
                {
                    using var dot = new SolidBrush(Theme.Start);
                    g.FillEllipse(dot, 0, centerY - 3, 6, 6);
                    nameX = 10;
                }
                g.DrawString(L.Stat(row), isTarget || inPhase ? boldFont : nameFont, brush, nameX, centerY - 9);
            }

            // bar
            var trackRect = new Rectangle(barX, centerY - 4, barWidth, 8);
            using (var track = new SolidBrush(Color.FromArgb(35, 42, 64)))
            using (var trackPath = Theme.RoundedPath(trackRect, 4))
                g.FillPath(track, trackPath);
            if (level >= 0)
            {
                var fraction = state.Percents[row] is { } percent && state.Cap is { } cap && cap > 0
                    ? Math.Clamp(percent / cap, 0, 1)
                    : LevelColors.DefaultFill[Math.Clamp(level, 0, 6)];
                var fillWidth = (int)Math.Round(barWidth * fraction);
                if (level == 6)
                {
                    using var glow = new Pen(Color.FromArgb(61, 52, 16), 4);
                    using var glowPath = Theme.RoundedPath(new Rectangle(trackRect.X - 1, trackRect.Y - 1, trackRect.Width + 2, trackRect.Height + 2), 5);
                    g.DrawPath(glow, glowPath);
                }
                if (fillWidth >= 8)
                {
                    using var fill = new SolidBrush(color);
                    using var fillPath = Theme.RoundedPath(new Rectangle(barX, centerY - 4, fillWidth, 8), 4);
                    g.FillPath(fill, fillPath);
                }
            }

            // reading
            var readingX = barX + barWidth + 10;
            var reading = level < 0 ? "—"
                : state.Percents[row] is { } p ? (state.Cap is { } c ? $"{p:0.##} / {c:0.#}" : $"{p:0.##}%")
                : level == 6 && state.Cap is { } cc ? $"{cc:0.#} / {cc:0.#}"
                : L.Level(level);
            using (var brush = new SolidBrush(level == 6 ? color : isTarget ? Theme.Text : Color.FromArgb(174, 182, 207)))
                g.DrawString(reading, monoFont, brush, readingX, centerY - 8);

            // badge
            if (level >= 0)
            {
                var badge = L.Chinese ? L.Level(level) : RunState.LevelNames[level].ToUpperInvariant();
                using var brush = new SolidBrush(color);
                var size = g.MeasureString(badge, badgeFont);
                g.DrawString(badge, badgeFont, brush, Width - size.Width - 2, centerY - size.Height / 2);
            }
        }
    }
}

/// <summary>Pets in the chain as tiles, each with one dot per stat in the current phase.</summary>
public sealed class ChainMapControl : Control
{
    RunState? state;
    public ChainMapControl()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Card;
    }
    public void Bind(RunState runState) { state = runState; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Backdrop(this, BackColor));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        if (state is null) return;
        var pets = Math.Max(1, state.PetsTotal);
        var columns = pets <= 7 ? pets : 7;
        var rows = (int)Math.Ceiling(pets / (double)columns);
        const int gap = 8;
        var tile = Math.Min((Width - gap * (columns - 1)) / columns, (Height - gap * (rows - 1)) / rows);
        tile = Math.Clamp(tile, 28, 64);
        using var numberFont = new Font("Segoe UI Semibold", 9F, FontStyle.Bold);
        var dotsPerPet = state.PhaseRows.Length == 0 ? 3 : state.PhaseRows.Length;
        for (var index = 0; index < pets; index++)
        {
            var pet = index + 1;
            var column = index % columns;
            var row = index / columns;
            var rect = new Rectangle(column * (tile + gap), row * (tile + gap), tile, tile);
            var done = state.DotsFor(pet, state.PhaseIndex);
            var isCurrent = pet == state.PetIndex && state.Running;
            var finished = pet < state.PetIndex || (done >= dotsPerPet && dotsPerPet > 0 && !isCurrent);
            var fill = isCurrent ? Color.FromArgb(21, 48, 58) : finished ? Color.FromArgb(30, 42, 31) : Color.FromArgb(26, 32, 48);
            var border = isCurrent ? Theme.Start : finished ? Color.FromArgb(47, 90, 55) : Color.FromArgb(42, 51, 80);
            var text = isCurrent ? Theme.Start : finished ? Color.FromArgb(74, 222, 128) : Theme.Muted;
            using (var brush = new SolidBrush(fill))
            using (var pen = new Pen(border, isCurrent ? 2 : 1))
            using (var path = Theme.RoundedPath(rect, 9))
            {
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }
            using (var brush = new SolidBrush(text))
            {
                var label = pet.ToString();
                var size = g.MeasureString(label, numberFont);
                g.DrawString(label, numberFont, brush, rect.X + (tile - size.Width) / 2, rect.Y + tile * 0.22f);
            }
            var dotSize = 5;
            var totalWidth = dotsPerPet * dotSize + (dotsPerPet - 1) * 3;
            var startX = rect.X + (tile - totalWidth) / 2;
            var dotY = rect.Y + (int)(tile * 0.66);
            for (var dot = 0; dot < dotsPerPet; dot++)
            {
                var filled = dot < done;
                using var brush = new SolidBrush(filled ? text : Color.FromArgb(74, 82, 114));
                if (filled) g.FillEllipse(brush, startX + dot * (dotSize + 3), dotY, dotSize, dotSize);
                else { using var pen = new Pen(brush, 1); g.DrawEllipse(pen, startX + dot * (dotSize + 3), dotY, dotSize - 1, dotSize - 1); }
            }
        }
    }
}

/// <summary>The last N roll results as small squares: green positive, red negative, grey unknown.</summary>
public sealed class RollStrip : Control
{
    RunState? state;
    public int Capacity { get; set; } = 24;
    public RollStrip()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Card;
        Height = 24;
    }
    public void Bind(RunState runState) { state = runState; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Backdrop(this, BackColor));
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        using var font = new Font("Segoe UI", 8.5F);
        using var muted = new SolidBrush(Theme.Muted);
        var caption = L.T("Last rolls");
        g.DrawString(caption, font, muted, 0, 4);
        var x = (int)g.MeasureString(caption, font).Width + 10;
        if (state is null) return;
        var rolls = state.Rolls.Skip(Math.Max(0, state.Rolls.Count - Capacity)).ToList();
        foreach (var roll in rolls)
        {
            var color = roll == "Positive" ? Color.FromArgb(74, 222, 128) : roll == "Negative" ? Color.FromArgb(229, 72, 77) : Color.FromArgb(58, 65, 96);
            using var brush = new SolidBrush(color);
            g.FillRectangle(brush, x, 7, 9, 9);
            x += 12;
        }
        var positives = state.Rolls.Count(roll => roll == "Positive");
        var summary = state.Rolls.Count == 0 ? "" : string.Format(L.T("{0}% positive of {1}"), positives * 100 / state.Rolls.Count, state.Rolls.Count);
        g.DrawString(summary, font, muted, x + 10, 4);
    }
}

/// <summary>Sidebar navigation entry with an active state.</summary>
public sealed class NavButton : Control
{
    bool hovered;
    public bool Active { get; set; }
    public NavButton(string text)
    {
        Text = text;
        Height = 38;
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true;
        MouseEnter += (_, _) => { hovered = true; Invalidate(); };
        MouseLeave += (_, _) => { hovered = false; Invalidate(); };
        KeyDown += (_, e) => { if (e.KeyCode is Keys.Enter or Keys.Space) OnClick(EventArgs.Empty); };
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Backdrop(this, Theme.Header));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        if (Active || hovered)
        {
            using var brush = new SolidBrush(Active ? Color.FromArgb(26, 34, 56) : Color.FromArgb(24, 30, 50));
            using var path = Theme.RoundedPath(new Rectangle(0, 0, Width - 1, Height - 1), 10);
            g.FillPath(brush, path);
        }
        using var dot = new SolidBrush(Active ? Theme.Start : Color.FromArgb(74, 82, 114));
        g.FillEllipse(dot, 14, Height / 2 - 4, 8, 8);
        using var font = new Font("Segoe UI Semibold", 9.5F, Active ? FontStyle.Bold : FontStyle.Regular);
        using var text = new SolidBrush(Active || (Focused && !Active) ? Theme.Text : Color.FromArgb(174, 182, 207));
        g.DrawString(Text, font, text, 32, Height / 2 - 9);
    }
}
