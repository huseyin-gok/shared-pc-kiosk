namespace SharedPc.Kiosk.UI;

internal sealed class ExitPasswordForm : Form
{
    private readonly TextBox _password = new();

    public ExitPasswordForm()
    {
        Text = "Kiosk modundan çık";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(420, 210);
        BackColor = Color.White;
        Font = new Font("Segoe UI", 11F);

        var title = new Label
        {
            Text = "SharedPc BT ekibi",
            Font = new Font("Segoe UI", 16F, FontStyle.Bold),
            ForeColor = Color.FromArgb(14, 53, 88),
            Dock = DockStyle.Top,
            Height = 48,
            TextAlign = ContentAlignment.BottomLeft,
            Padding = new Padding(20, 0, 0, 0)
        };
        var hint = new Label
        {
            Text = "Kiosk modundan çıkmak için parolayı girin.",
            Dock = DockStyle.Top,
            Height = 36,
            ForeColor = Color.FromArgb(70, 80, 90),
            Padding = new Padding(20, 8, 0, 0)
        };
        _password.UseSystemPasswordChar = true;
        _password.Dock = DockStyle.Top;
        _password.Margin = new Padding(20);
        var passwordHost = new Panel { Dock = DockStyle.Top, Height = 48, Padding = new Padding(20, 8, 20, 0) };
        _password.Dock = DockStyle.Fill;
        passwordHost.Controls.Add(_password);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 64,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(12)
        };
        var ok = new Button
        {
            Text = "Çık",
            Width = 110,
            Height = 36,
            BackColor = Color.FromArgb(248, 152, 28),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            DialogResult = DialogResult.OK
        };
        var cancel = new Button
        {
            Text = "Vazgeç",
            Width = 110,
            Height = 36,
            DialogResult = DialogResult.Cancel
        };
        ok.FlatAppearance.BorderSize = 0;
        buttons.Controls.Add(ok);
        buttons.Controls.Add(cancel);
        AcceptButton = ok;
        CancelButton = cancel;
        TopMost = true;
        Controls.Add(buttons);
        Controls.Add(passwordHost);
        Controls.Add(hint);
        Controls.Add(title);
    }

    public string Password => _password.Text;

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _password.Enabled = true;
        _password.Visible = true;
        _password.Focus();
    }
}
