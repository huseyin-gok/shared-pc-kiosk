using System.Drawing.Drawing2D;
using SharedPc.Kiosk.Services;

namespace SharedPc.Kiosk.UI;

internal sealed class PrinterCard : Panel
{
    private const int MaxRows = 3;
    private readonly Panel _list = new();
    private readonly PictureBox _icon = new();
    private readonly Font _rowFont = new("Segoe UI", 7.5F, FontStyle.Bold);
    private IReadOnlyList<PrinterSnapshot> _printers = [];

    public PrinterCard(Action showJobs, Action fix)
    {
        Size = new Size(172, 148);
        Margin = new Padding(8, 4, 8, 4);
        BackColor = Color.FromArgb(238, 243, 246);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);

        _icon.Size = new Size(26, 26);
        _icon.SizeMode = PictureBoxSizeMode.Zoom;
        _icon.Location = new Point(73, 13);
        _icon.BackColor = Color.FromArgb(232, 239, 245);

        _list.Location = new Point(14, 44);
        _list.Size = new Size(144, 60);
        _list.BackColor = Color.White;
        _list.Paint += PaintList;

        var jobs = MakeButton("İş listesi", new Point(8, 106), showJobs);
        var repair = MakeButton("Düzelt", new Point(88, 106), fix);
        Controls.Add(_icon);
        Controls.Add(_list);
        Controls.Add(jobs);
        Controls.Add(repair);
    }

    public void SetPrinters(IReadOnlyList<PrinterSnapshot> printers)
    {
        _printers = printers;
        _list.Invalidate();
    }

    private void PaintList(object? sender, PaintEventArgs e)
    {
        var graphics = e.Graphics;
        graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        var dark = Color.FromArgb(28, 42, 56);
        if (_printers.Count == 0)
        {
            TextRenderer.DrawText(graphics, "Yazıcı yok", _rowFont, _list.ClientRectangle, dark,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }

        var shown = _printers.Count > MaxRows ? MaxRows - 1 : _printers.Count;
        var rowHeight = _list.Height / MaxRows;
        for (var index = 0; index < shown; index++)
        {
            var printer = _printers[index];
            var row = new Rectangle(0, index * rowHeight, _list.Width, rowHeight);
            var statusWidth = Math.Min(70, TextRenderer.MeasureText(graphics, printer.Text, _rowFont).Width);
            var nameBounds = new Rectangle(row.X, row.Y, row.Width - statusWidth - 2, row.Height);
            var statusBounds = new Rectangle(row.Right - statusWidth, row.Y, statusWidth, row.Height);
            var name = (printer.IsDefault ? "★ " : "") + printer.Name;
            TextRenderer.DrawText(graphics, name, _rowFont, nameBounds, dark,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
            TextRenderer.DrawText(graphics, printer.Text, _rowFont, statusBounds, StatusColor(printer),
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
        }

        if (_printers.Count > MaxRows)
        {
            var rest = _printers.Count - shown;
            var problems = _printers.Skip(shown).Count(printer => printer.Problem);
            var text = "+" + rest + " yazıcı daha" + (problems > 0 ? " (" + problems + " sorunlu)" : "");
            var row = new Rectangle(0, shown * rowHeight, _list.Width, rowHeight);
            TextRenderer.DrawText(graphics, text, _rowFont, row,
                problems > 0 ? Color.FromArgb(176, 32, 32) : Color.FromArgb(90, 104, 118),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
        }
    }

    private static Color StatusColor(PrinterSnapshot printer)
    {
        if (printer.Problem)
        {
            return Color.FromArgb(176, 32, 32);
        }

        return printer.Text is "Hazır" or "Yazdırıyor"
            ? Color.FromArgb(24, 130, 72)
            : Color.FromArgb(90, 104, 118);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.Clear(Parent?.BackColor ?? Color.FromArgb(238, 243, 246));
        var card = new Rectangle(10, 8, Width - 20, Height - 24);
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

        using var fill = new SolidBrush(Enabled ? Color.White : Color.FromArgb(226, 230, 234));
        using var cardPath = Round(card, 26);
        graphics.FillPath(fill, cardPath);
        var disc = new Rectangle((Width - 34) / 2, 9, 34, 34);
        using var discBrush = new SolidBrush(Color.FromArgb(232, 239, 245));
        graphics.FillEllipse(discBrush, disc);
    }

    public void SetIcon(Image? image)
    {
        _icon.Image = image;
    }

    private static Button MakeButton(string text, Point location, Action click)
    {
        var button = new Button
        {
            Text = text,
            Location = location,
            Size = new Size(76, 28),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(14, 53, 88),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 9F, FontStyle.Bold)
        };
        button.FlatAppearance.BorderSize = 0;
        button.Click += (_, _) => click();
        return button;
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
