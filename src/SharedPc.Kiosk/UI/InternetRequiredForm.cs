namespace SharedPc.Kiosk.UI;

internal sealed class InternetRequiredForm : Form
{
    public InternetRequiredForm()
    {
        Text = "İnternet yok";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        TopMost = true;
        ClientSize = new Size(640, 280);
        BackColor = Color.White;
        Font = new Font("Segoe UI", 12F);

        var title = new Label
        {
            Text = "İnternet yok",
            Font = new Font("Segoe UI", 20F, FontStyle.Bold),
            ForeColor = Color.FromArgb(176, 58, 46),
            Dock = DockStyle.Top,
            Height = 64,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(24, 0, 0, 0)
        };
        var body = new Label
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(24, 8, 24, 8),
            ForeColor = Color.FromArgb(36, 48, 60),
            Text = "Üstteki yanıp sönen İnternet Giriş düğmesine tıklayarak SMS doğrulaması ile internete çıkış yapmanız gerekmektedir."
        };
        var close = new Button
        {
            Text = "Tamam",
            Width = 140,
            Height = 40,
            BackColor = Color.FromArgb(248, 152, 28),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            DialogResult = DialogResult.OK
        };
        close.FlatAppearance.BorderSize = 0;
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 64,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(16, 8, 16, 8)
        };
        buttons.Controls.Add(close);
        AcceptButton = close;
        Controls.Add(body);
        Controls.Add(buttons);
        Controls.Add(title);
    }
}
