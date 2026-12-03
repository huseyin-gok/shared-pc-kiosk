using System.Runtime.InteropServices;

namespace SharedPc.Kiosk.UI;

internal sealed class SessionBar : Form
{
    private readonly Label _machine = new();
    private readonly Label _internet = new();
    private readonly Label _smartCard = new();
    private readonly Label _clock = new();
    private readonly Label _session = new();
    private readonly Label _remaining = new();
    private readonly Panel _accent = new();
    private readonly Panel _menu = new();
    private readonly FlowLayoutPanel _windows = new();
    private bool _menuOpen;
    private bool _allowClose;

    private readonly IconButton _connectButton;
    private readonly System.Windows.Forms.Timer _blink = new() { Interval = 450 };
    private bool _pulse;

    public SessionBar(Action exit, Action showWindows, Action sessionExit, Action showDownloads, Action connect)
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        BackColor = Color.FromArgb(14, 53, 88);
        Height = BarHeight;
        var screen = Screen.PrimaryScreen?.Bounds ?? Screen.AllScreens[0].Bounds;
        Bounds = new Rectangle(screen.Left, screen.Top, screen.Width, BarHeight);

        var logo = new PictureBox
        {
            SizeMode = PictureBoxSizeMode.Zoom,
            Size = new Size(210, 48),
            Location = new Point(18, 12),
            BackColor = Color.FromArgb(14, 53, 88)
        };
        var logoPath = Path.Combine(AppContext.BaseDirectory, "Assets", "");
        if (File.Exists(logoPath))
        {
            logo.Image = Image.FromFile(logoPath);
        }

        _machine.AutoSize = false;
        _machine.AutoEllipsis = true;
        _machine.Height = 22;
        _machine.TextAlign = ContentAlignment.MiddleLeft;
        _machine.Font = new Font("Segoe UI", 12F, FontStyle.Bold);
        _machine.ForeColor = Color.White;
        _machine.BackColor = Color.FromArgb(14, 53, 88);
        _machine.Text = Environment.MachineName;
        Controls.Add(_machine);
        _internet.AutoSize = false;
        _internet.TextAlign = ContentAlignment.MiddleCenter;
        _internet.Font = new Font("Segoe UI", 12F, FontStyle.Bold);
        _internet.ForeColor = Color.White;
        _internet.BackColor = Color.FromArgb(90, 104, 118);
        _internet.Text = "Kontrol";
        _internet.SetBounds(240, 18, 168, 36);
        Controls.Add(_internet);

        _smartCard.AutoSize = false;
        _smartCard.AutoEllipsis = true;
        _smartCard.Height = 32;
        _smartCard.TextAlign = ContentAlignment.MiddleLeft;
        _smartCard.Font = new Font("Segoe UI", 11F, FontStyle.Bold);
        _smartCard.BackColor = Color.FromArgb(14, 53, 88);
        _smartCard.ForeColor = Color.FromArgb(186, 204, 216);
        _smartCard.Text = "USB kapalı · E-imza yok";
        Controls.Add(_smartCard);

        _clock.AutoSize = false;
        _clock.Size = new Size(132, 28);
        _clock.TextAlign = ContentAlignment.MiddleRight;
        _clock.Font = new Font("Segoe UI", 16F, FontStyle.Bold);
        _clock.ForeColor = Color.White;
        _clock.BackColor = Color.FromArgb(14, 53, 88);
        _clock.Text = DateTime.Now.ToString("HH:mm");
        _remaining.AutoSize = false;
        _remaining.Size = new Size(132, 24);
        _remaining.TextAlign = ContentAlignment.MiddleRight;
        _remaining.Font = new Font("Segoe UI", 10F, FontStyle.Bold);
        _remaining.ForeColor = Color.FromArgb(186, 230, 255);
        _remaining.BackColor = Color.FromArgb(14, 53, 88);
        _remaining.Text = "Kalan süre";
        Controls.Add(_clock);
        Controls.Add(_remaining);
        _session.AutoSize = false;
        _session.Size = new Size(120, 36);
        _session.TextAlign = ContentAlignment.MiddleRight;
        _session.Font = new Font("Segoe UI", 11F, FontStyle.Bold);
        _session.ForeColor = Color.White;
        _session.BackColor = Color.FromArgb(14, 53, 88);
        _session.Text = "Oturum yok";
        Controls.Add(_session);

        _connectButton = new IconButton("İnternet Giriş", "www", Color.FromArgb(248, 152, 28), connect);
        _connectButton.Size = new Size(176, 48);
        var downloadsButton = new IconButton("İndirilenler", "▤", Color.FromArgb(82, 189, 236), showDownloads);
        var switchButton = new IconButton("Pencereler", "▦", Color.FromArgb(82, 189, 236), showWindows);
        var sessionButton = new IconButton("Çıkış yap", "↪", Color.FromArgb(196, 43, 43), sessionExit);
        var exitButton = new IconButton("", "⏻", Color.FromArgb(248, 152, 28), exit, iconOnly: true);
        downloadsButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        switchButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        sessionButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        exitButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        Resize += (_, _) =>
        {
            exitButton.Location = new Point(Width - exitButton.Width - 16, 12);
            sessionButton.Location = new Point(exitButton.Left - sessionButton.Width - 12, 12);
            switchButton.Location = new Point(sessionButton.Left - switchButton.Width - 12, 12);
            downloadsButton.Location = new Point(switchButton.Left - downloadsButton.Width - 12, 12);
            _clock.Location = new Point(downloadsButton.Left - _clock.Width - 16, 8);
            _remaining.Location = new Point(_clock.Left, 38);
            _session.Location = new Point(_clock.Left - _session.Width - 8, 18);
            _internet.SetBounds(240, 18, 150, 36);
            _connectButton.Location = new Point(398, 12);
            var labelLeft = _connectButton.Right + 12;
            var labelWidth = Math.Max(80, _session.Left - labelLeft - 8);
            _machine.Location = new Point(labelLeft, 8);
            _machine.Width = labelWidth;
            _smartCard.Location = new Point(labelLeft, 32);
            _smartCard.Width = labelWidth;
            _internet.BringToFront();
            _connectButton.BringToFront();
            _accent.SetBounds(0, BarHeight - 4, Width, 4);
            _accent.BringToFront();
        };

        _windows.FlowDirection = FlowDirection.LeftToRight;
        _windows.WrapContents = false;
        _windows.AutoScroll = true;
        _windows.Dock = DockStyle.Fill;
        _windows.BackColor = Color.FromArgb(20, 24, 32);
        _windows.Padding = new Padding(16, 12, 16, 12);
        _accent.BackColor = Color.FromArgb(248, 152, 28);
        _accent.SetBounds(0, BarHeight - 4, Math.Max(Width, 800), 4);
        _menu.Visible = false;
        _menu.BackColor = Color.FromArgb(20, 24, 32);
        _menu.Controls.Add(_windows);
        Controls.Add(_accent);
        _accent.BringToFront();
        _blink.Tick += (_, _) =>
        {
            _pulse = !_pulse;
            _connectButton.SetPulse(_pulse);
        };
        Controls.Add(logo);
        Controls.Add(_connectButton);
        Controls.Add(downloadsButton);
        Controls.Add(switchButton);
        Controls.Add(sessionButton);
        Controls.Add(exitButton);
        Controls.Add(_menu);
    }

    public int BarHeight => 72;

    public bool IsMenuOpen => _menuOpen;

    public void SetSession(int number)
    {
        _session.Text = number <= 0 ? "Oturum yok" : "Oturum " + number;
    }

    public void SetClock(string time, string remaining, Color remainingColor)
    {
        _clock.Text = time;
        _remaining.Text = remaining;
        _remaining.ForeColor = remainingColor;
    }

    public void SetInternet(bool available)
    {
        _internet.Text = available ? "İnternet var" : "İnternet yok";
        _internet.BackColor = available
            ? Color.FromArgb(24, 130, 72)
            : Color.FromArgb(176, 58, 46);
        if (available)
        {
            _blink.Stop();
            _pulse = false;
            _connectButton.SetPulse(false);
            return;
        }

        if (!_blink.Enabled)
        {
            _blink.Start();
        }
    }

    public void SetSmartCard(IReadOnlyList<string> readers)
    {
        if (readers.Count == 0)
        {
            _smartCard.Text = "USB kapalı · E-imza yok";
            _smartCard.ForeColor = Color.FromArgb(186, 204, 216);
            return;
        }

        _smartCard.Text = "E-imza izinli";
        _smartCard.ForeColor = Color.FromArgb(126, 224, 154);
    }

    public void KeepOnTop()
    {
        var screen = Screen.PrimaryScreen?.Bounds ?? Screen.AllScreens[0].Bounds;
        var height = _menuOpen ? BarHeight + 230 : BarHeight;
        var bounds = new Rectangle(screen.Left, screen.Top, screen.Width, height);
        if (Bounds == bounds)
        {
            return;
        }

        SetWindowPos(Handle, new IntPtr(-1), bounds.Left, bounds.Top, bounds.Width, bounds.Height, 0x0010 | 0x0040);
    }

    public void ShowWindows(IReadOnlyList<(IntPtr Handle, string Title)> windows, Action<IntPtr> activate)
    {
        ReleaseThumbnails();
        _windows.Controls.Clear();
        AddPreviewCard(IntPtr.Zero, "Ana ekran", () => activate(IntPtr.Zero));
        foreach (var window in windows)
        {
            var handle = window.Handle;
            AddPreviewCard(handle, window.Title, () => activate(handle));
        }

        if (windows.Count == 0)
        {
            var empty = new Label
            {
                Text = "Kioskta açık pencere yok.",
                AutoSize = false,
                Width = 220,
                Height = 150,
                ForeColor = Color.White,
                TextAlign = ContentAlignment.MiddleCenter
            };
            _windows.Controls.Add(empty);
        }

        _menuOpen = true;
        _menu.Visible = true;
        _menu.SetBounds(0, BarHeight, Width, 230);
        KeepOnTop();
        BeginInvoke(AttachThumbnails);
    }

    public void Shutdown()
    {
        ReleaseThumbnails();
        _allowClose = true;
        Close();
    }

    public void CloseMenu()
    {
        ReleaseThumbnails();
        _menuOpen = false;
        _menu.Visible = false;
        KeepOnTop();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_allowClose && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            return;
        }

        base.OnFormClosing(e);
    }

    private readonly List<IntPtr> _thumbnails = [];

    private void AddPreviewCard(IntPtr source, string title, Action click)
    {
        var card = new Panel
        {
            Width = 220,
            Height = 176,
            Margin = new Padding(10, 4, 10, 4),
            BackColor = Color.FromArgb(36, 42, 54),
            Cursor = Cursors.Hand,
            Tag = source
        };
        var preview = new Panel
        {
            Name = "preview",
            Location = new Point(10, 10),
            Size = new Size(200, 118),
            BackColor = Color.FromArgb(18, 22, 30)
        };
        var caption = new Label
        {
            Text = title,
            Location = new Point(10, 134),
            Size = new Size(200, 32),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 10F, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft
        };
        card.Controls.Add(preview);
        card.Controls.Add(caption);
        card.Click += (_, _) => click();
        preview.Click += (_, _) => click();
        caption.Click += (_, _) => click();
        _windows.Controls.Add(card);
    }

    private void AttachThumbnails()
    {
        ReleaseThumbnails();
        foreach (Control card in _windows.Controls)
        {
            if (card.Tag is not IntPtr source || source == IntPtr.Zero)
            {
                continue;
            }

            var preview = card.Controls["preview"];
            if (preview is null)
            {
                continue;
            }

            if (DwmRegisterThumbnail(Handle, source, out var thumb) != 0 || thumb == IntPtr.Zero)
            {
                continue;
            }

            var origin = PointToClient(preview.PointToScreen(Point.Empty));
            var destination = new NativeRect
            {
                Left = origin.X,
                Top = origin.Y,
                Right = origin.X + preview.Width,
                Bottom = origin.Y + preview.Height
            };
            var properties = new ThumbnailProperties
            {
                Flags = 0x1 | 0x4 | 0x8,
                Destination = destination,
                Opacity = 255,
                Visible = 1
            };
            DwmUpdateThumbnailProperties(thumb, ref properties);
            _thumbnails.Add(thumb);
        }
    }

    private void ReleaseThumbnails()
    {
        foreach (var thumb in _thumbnails)
        {
            DwmUnregisterThumbnail(thumb);
        }

        _thumbnails.Clear();
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr handle, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

    [DllImport("dwmapi.dll")]
    private static extern int DwmRegisterThumbnail(IntPtr destination, IntPtr source, out IntPtr thumbnail);

    [DllImport("dwmapi.dll")]
    private static extern int DwmUpdateThumbnailProperties(IntPtr thumbnail, ref ThumbnailProperties properties);

    [DllImport("dwmapi.dll")]
    private static extern int DwmUnregisterThumbnail(IntPtr thumbnail);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ThumbnailProperties
    {
        public int Flags;
        public NativeRect Destination;
        public NativeRect Source;
        public byte Opacity;
        public int Visible;
        public int ClientAreaOnly;
    }
}

internal sealed class IconButton : Control
{
    private readonly string _glyph;
    private readonly Color _fill;
    private readonly Action _click;
    private bool _pressed;

    private readonly bool _iconOnly;
    private bool _pulse;

    public IconButton(string caption, string glyph, Color fill, Action click, bool iconOnly = false)
    {
        _glyph = glyph;
        _fill = fill;
        _click = click;
        _iconOnly = iconOnly;
        Text = caption;
        Size = iconOnly ? new Size(48, 48) : new Size(148, 48);
        Cursor = Cursors.Hand;
        Font = new Font("Segoe UI", 11F, FontStyle.Bold);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    public void SetPulse(bool on)
    {
        if (_pulse == on)
        {
            return;
        }

        _pulse = on;
        Invalidate();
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

    protected override void OnClick(EventArgs e)
    {
        _click();
        base.OnClick(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var graphics = e.Graphics;
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        graphics.Clear(Parent?.BackColor ?? Color.FromArgb(14, 53, 88));
        var bounds = new Rectangle(0, _pressed ? 2 : 0, Width - 1, Height - 3);
        using var path = Round(bounds, 16);
        using var brush = new SolidBrush(_pulse ? Color.FromArgb(255, 236, 180) : _fill);
        graphics.FillPath(brush, path);
        if (_iconOnly)
        {
            TextRenderer.DrawText(graphics, _glyph, new Font("Segoe UI Symbol", 18F), bounds, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }

        var icon = new Rectangle(10, 8, 32, 32);
        var textColor = _pulse ? Color.FromArgb(120, 72, 0) : Color.White;
        TextRenderer.DrawText(graphics, _glyph, new Font("Segoe UI Symbol", 16F), icon, textColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        TextRenderer.DrawText(graphics, Text, Font, new Rectangle(46, 0, Width - 52, Height), textColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
    }

    private static System.Drawing.Drawing2D.GraphicsPath Round(Rectangle bounds, int radius)
    {
        var path = new System.Drawing.Drawing2D.GraphicsPath();
        var diameter = radius * 2;
        path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }
}
