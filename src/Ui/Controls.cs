using System.Drawing.Drawing2D;

namespace Kingshot.Ui;

public static class Theme
{
    public static readonly Color Background = Color.FromArgb(14, 17, 29);
    public static readonly Color Header = Color.FromArgb(20, 24, 42);
    public static readonly Color Card = Color.FromArgb(23, 27, 45);
    public static readonly Color CardBorder = Color.FromArgb(38, 44, 70);
    public static readonly Color Field = Color.FromArgb(10, 13, 24);
    public static readonly Color Accent = Color.FromArgb(117, 224, 255);
    public static readonly Color Muted = Color.FromArgb(145, 153, 180);
    public static readonly Color Text = Color.FromArgb(230, 234, 245);
    public static readonly Color LabelText = Color.FromArgb(178, 188, 214);
    public static readonly Color Start = Color.FromArgb(54, 200, 215);
    public static readonly Color Stop = Color.FromArgb(214, 72, 92);
    public static readonly Color Button = Color.FromArgb(48, 55, 78);
    public static readonly Color Pill = Color.FromArgb(28, 33, 55);
    public static readonly Color Idle = Color.FromArgb(70, 78, 105);

    /// <summary>The first opaque background colour up the parent chain; "Transparent" panels paint black otherwise.</summary>
    public static Color Backdrop(Control? control, Color fallback)
    {
        for (var parent = control?.Parent; parent is not null; parent = parent.Parent)
            if (parent.BackColor.A == 255) return parent.BackColor;
        return fallback;
    }

    public static GraphicsPath RoundedPath(Rectangle rectangle, int radius)
    {
        var path = new GraphicsPath();
        var diameter = radius * 2;
        path.AddArc(rectangle.Left, rectangle.Top, diameter, diameter, 180, 90);
        path.AddArc(rectangle.Right - diameter, rectangle.Top, diameter, diameter, 270, 90);
        path.AddArc(rectangle.Right - diameter, rectangle.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(rectangle.Left, rectangle.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }
}

public class CardPanel : Panel
{
    public bool Border { get; set; }
    public int Radius { get; set; } = 14;

    public CardPanel()
    {
        BackColor = Theme.Card;
        Padding = new Padding(2);
        DoubleBuffered = true;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(Theme.Backdrop(this, Theme.Background));
        using var brush = new SolidBrush(BackColor);
        using var path = Theme.RoundedPath(new Rectangle(0, 0, Width - 1, Height - 1), Radius);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.FillPath(brush, path);
        if (Border)
        {
            using var pen = new Pen(Theme.CardBorder);
            e.Graphics.DrawPath(pen, path);
        }
    }
}

public sealed class RoundedButton : Button
{
    bool hovered;

    public RoundedButton()
    {
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseVisualStyleBackColor = false;
        Cursor = Cursors.Hand;
        Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold);
        BackColor = Theme.Button;
        ForeColor = Color.FromArgb(225, 230, 242);
        MouseEnter += (_, _) => { hovered = true; Invalidate(); };
        MouseLeave += (_, _) => { hovered = false; Invalidate(); };
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Theme.Backdrop(this, Theme.Background));
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var fill = !Enabled ? Color.FromArgb(45, 49, 65) : hovered ? ControlPaint.Light(BackColor, 0.15f) : BackColor;
        using var brush = new SolidBrush(fill);
        using var path = Theme.RoundedPath(new Rectangle(0, 0, Width - 1, Height - 1), 10);
        e.Graphics.FillPath(brush, path);
        TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, Enabled ? ForeColor : Color.FromArgb(120, 125, 140), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}

public sealed class PillLabel : Label
{
    public Color Accent { get; set; } = Theme.Pill;

    public PillLabel()
    {
        AutoSize = true;
        Padding = new Padding(12, 6, 12, 6);
        Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold);
        ForeColor = Color.FromArgb(225, 230, 242);
        BackColor = Color.Transparent;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Theme.Backdrop(this, Theme.Background));
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var brush = new SolidBrush(Accent);
        using var path = Theme.RoundedPath(new Rectangle(0, 0, Width - 1, Height - 1), Height / 2);
        e.Graphics.FillPath(brush, path);
        TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ForeColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}

/// <summary>A slim progress bar drawn in the theme colors.</summary>
public sealed class ProgressStrip : Control
{
    double fraction;
    public double Fraction { get => fraction; set { fraction = Math.Clamp(value, 0, 1); Invalidate(); } }

    public ProgressStrip()
    {
        Height = 6;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Theme.Backdrop(this, Theme.Background));
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var track = new SolidBrush(Theme.Pill);
        using var fill = new SolidBrush(Theme.Start);
        using var trackPath = Theme.RoundedPath(new Rectangle(0, 0, Width - 1, Height - 1), Height / 2);
        e.Graphics.FillPath(track, trackPath);
        var filled = (int)Math.Round((Width - 1) * fraction);
        if (filled > Height)
        {
            using var fillPath = Theme.RoundedPath(new Rectangle(0, 0, filled, Height - 1), Height / 2);
            e.Graphics.FillPath(fill, fillPath);
        }
    }
}
