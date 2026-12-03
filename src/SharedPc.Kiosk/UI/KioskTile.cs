using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace SharedPc.Kiosk.UI;

internal sealed class KioskTile : Control
{
    private bool _pressed;

    public KioskTile(string caption, string fallback)
    {
        _caption = caption;
        Fallback = fallback;
        Size = new Size(172, 148);
        Margin = new Padding(8, 4, 8, 4);
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    private string _caption;

    public string Caption
    {
        get => _caption;
        set
        {
            _caption = value;
            Invalidate();
        }
    }

    public string Fallback { get; }

    public Image? Icon { get; set; }

    public bool WideIcon { get; set; }

    private bool _connected;
    private bool _red;
    private bool _missing;
    private string _notice = "";

    public bool Missing
    {
        get => _missing;
        set
        {
            _missing = value;
            Cursor = value || _connected ? Cursors.Default : Cursors.Hand;
            Invalidate();
        }
    }

    public string Notice
    {
        get => _notice;
        set
        {
            _notice = value;
            Invalidate();
        }
    }

    public bool Red
    {
        get => _red;
        set
        {
            _red = value;
            Invalidate();
        }
    }

    public bool Connected
    {
        get => _connected;
        set
        {
            _connected = value;
            Cursor = value || _missing ? Cursors.Default : Cursors.Hand;
            Invalidate();
        }
    }

    protected override void OnClick(EventArgs e)
    {
        if (Connected || Missing)
        {
            return;
        }

        base.OnClick(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        _pressed = true;
        Invalidate();
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        _pressed = false;
        Invalidate();
        base.OnMouseUp(e);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        Invalidate();
        base.OnEnabledChanged(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.Clear(Parent?.BackColor ?? Color.FromArgb(238, 243, 246));
        var card = new Rectangle(10, _pressed ? 14 : 8, Width - 20, Height - 24);
        using (var far = new SolidBrush(Color.FromArgb(16, 14, 53, 88)))
        using (var farPath = Round(new Rectangle(card.X + 2, 16, card.Width, card.Height), 26))
        {
            graphics.FillPath(far, farPath);
        }

        using (var shadow = new SolidBrush(Color.FromArgb(24, 14, 53, 88)))
        using (var shadowPath = Round(new Rectangle(card.X, 12, card.Width, card.Height), 26))
        {
            graphics.FillPath(shadow, shadowPath);
        }

        var cardColor = !Enabled
            ? Color.FromArgb(226, 230, 234)
            : Red ? Color.FromArgb(196, 43, 43) : Color.White;
        using var fill = new SolidBrush(cardColor);
        using var cardPath = Round(card, 26);
        graphics.FillPath(fill, cardPath);
        if (Connected)
        {
            using var online = new Pen(Color.FromArgb(34, 160, 80), 4);
            graphics.DrawPath(online, cardPath);
        }

        var discSize = Math.Min(58, Math.Min(card.Width - 36, card.Height - 48));
        var disc = new Rectangle(card.X + ((card.Width - discSize) / 2), card.Y + 6, discSize, discSize);
        var wide = Icon is not null && WideIcon && Enabled && !Missing;
        if (wide)
        {
            DrawWideIcon(graphics, Icon!, new Rectangle(card.X + 10, card.Y + 10, card.Width - 20, Math.Max(36, discSize)));
        }
        else
        {
            var discColor = Red
                ? Color.FromArgb(48, 255, 255, 255)
                : !Enabled || Missing ? Color.FromArgb(236, 239, 242) : Color.FromArgb(232, 239, 245);
            using (var discBrush = new SolidBrush(discColor))
            {
                graphics.FillEllipse(discBrush, disc);
            }

            var iconRect = new Rectangle(disc.X + 6, disc.Y + 6, Math.Max(16, discSize - 12), Math.Max(16, discSize - 12));
            if (Icon is not null)
            {
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                if (Missing)
                {
                    using var wash = new ImageAttributes();
                    wash.SetColorMatrix(new ColorMatrix { Matrix33 = 0.35f });
                    graphics.DrawImage(Icon, iconRect, 0, 0, Icon.Width, Icon.Height, GraphicsUnit.Pixel, wash);
                }
                else
                {
                    graphics.DrawImage(Icon, iconRect);
                }
            }
            else
            {
                using var badge = new SolidBrush(Red ? Color.White : Enabled ? Color.FromArgb(14, 53, 88) : Color.FromArgb(150, 158, 166));
                graphics.FillEllipse(badge, iconRect);
                using var fallbackFont = new Font("Segoe UI", 12F, FontStyle.Bold);
                TextRenderer.DrawText(graphics, Fallback, fallbackFont, iconRect, Red ? Color.FromArgb(196, 43, 43) : Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }

        var text = new Rectangle(card.X + 8, disc.Bottom + 1, card.Width - 16, 32);
        using var captionFont = new Font("Segoe UI", 10F, FontStyle.Bold);
        TextRenderer.DrawText(
            graphics,
            Caption,
            captionFont,
            text,
            Red ? Color.White : Missing ? Color.FromArgb(120, 128, 136) : Color.FromArgb(28, 42, 56),
            TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak | TextFormatFlags.VerticalCenter);
        var note = Missing ? "Bu bilgisayarda yok" : Notice;
        if (!string.IsNullOrWhiteSpace(note))
        {
            var noteRect = new Rectangle(card.X + 10, text.Bottom - 4, card.Width - 20, 24);
            using var noteFont = new Font("Segoe UI", 9F, FontStyle.Bold);
            TextRenderer.DrawText(
                graphics,
                note,
                noteFont,
                noteRect,
                Missing ? Color.FromArgb(160, 64, 64) : Color.FromArgb(180, 90, 20),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak | TextFormatFlags.VerticalCenter);
        }
    }

    private static void DrawWideIcon(Graphics graphics, Image icon, Rectangle bounds)
    {
        var scale = Math.Min(bounds.Width / (float)icon.Width, bounds.Height / (float)icon.Height);
        var width = Math.Max(1, (int)(icon.Width * scale));
        var height = Math.Max(1, (int)(icon.Height * scale));
        var dest = new Rectangle(
            bounds.X + ((bounds.Width - width) / 2),
            bounds.Y + ((bounds.Height - height) / 2),
            width,
            height);
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        graphics.DrawImage(icon, dest);
    }

    private static GraphicsPath Round(Rectangle bounds, int radius)
    {
        var path = new GraphicsPath();
        var diameter = radius * 2;
        path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }
}
