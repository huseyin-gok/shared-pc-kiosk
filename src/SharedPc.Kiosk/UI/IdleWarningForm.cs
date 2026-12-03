namespace SharedPc.Kiosk.UI;

internal sealed class IdleWarningForm : Form
{
    private readonly Label _label;
    private readonly System.Windows.Forms.Timer _timer;
    private readonly uint _inputAtStart;
    private readonly System.Diagnostics.Stopwatch _watch = System.Diagnostics.Stopwatch.StartNew();
    private readonly int _seconds;

    public IdleWarningForm(int seconds)
    {
        _seconds = Math.Max(21, seconds);
        _inputAtStart = ReadInputTick();
        Text = "Shared PC Kiosk";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        ControlBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        TopMost = true;
        ClientSize = new Size(760, 280);
        Font = new Font("Segoe UI", 18F, FontStyle.Bold);
        BackColor = Color.FromArgb(255, 244, 230);

        _label = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
            ForeColor = Color.FromArgb(120, 48, 12),
            Text = Message(_seconds)
        };
        var continueButton = new Button
        {
            Text = "Devam et",
            Dock = DockStyle.Bottom,
            Height = 64,
            BackColor = Color.FromArgb(248, 152, 28),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat
        };
        continueButton.FlatAppearance.BorderSize = 0;
        continueButton.Click += (_, _) =>
        {
            DialogResult = DialogResult.OK;
            Close();
        };

        Controls.Add(_label);
        Controls.Add(continueButton);
        _timer = new System.Windows.Forms.Timer { Interval = 200 };
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (DialogResult != DialogResult.OK && DialogResult != DialogResult.Cancel)
        {
            DialogResult = DialogResult.OK;
        }

        base.OnFormClosing(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _timer.Stop();
        _timer.Dispose();
        base.OnFormClosed(e);
    }

    private void Tick()
    {
        if (ReadInputTick() != _inputAtStart)
        {
            DialogResult = DialogResult.OK;
            Close();
            return;
        }

        var left = _seconds - (int)_watch.Elapsed.TotalSeconds;
        if (left <= 20)
        {
            DialogResult = DialogResult.Cancel;
            Close();
            return;
        }

        _label.Text = Message(left);
    }

    private static string Message(int seconds)
    {
        return "İşlem yok. Oturum " + seconds + " saniye içinde kapanacak."
            + Environment.NewLine + Environment.NewLine
            + "Açık belgeniz varsa kaydedin.";
    }

    private static uint ReadInputTick()
    {
        var info = new Native.NativeMethods.LastInputInfo
        {
            cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<Native.NativeMethods.LastInputInfo>()
        };
        return Native.NativeMethods.GetLastInputInfo(ref info) ? info.dwTime : 0;
    }
}
