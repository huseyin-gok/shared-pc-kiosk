namespace SharedPc.Kiosk.UI;

internal sealed class CountdownForm : Form
{
    private readonly Label _label;
    private readonly System.Windows.Forms.Timer _timer;
    private readonly uint _inputAtStart;
    private readonly System.Diagnostics.Stopwatch _watch = System.Diagnostics.Stopwatch.StartNew();
    private readonly int _seconds;
    private readonly string _message;

    public CountdownForm(int seconds, string message)
    {
        _seconds = seconds;
        _message = message;
        _inputAtStart = ReadInputTick();
        Text = "Shared PC Kiosk";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        ControlBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        TopMost = true;
        ClientSize = new Size(520, 180);
        Font = new Font("Segoe UI", 12F);
        BackColor = Color.White;

        _label = new Label
        {
            Dock = DockStyle.Top,
            Height = 90,
            TextAlign = ContentAlignment.MiddleCenter,
            Text = string.Format(_message, _seconds)
        };
        var continueButton = new Button
        {
            Text = "Devam et",
            Dock = DockStyle.Bottom,
            Height = 48
        };
        continueButton.Click += (_, _) =>
        {
            DialogResult = DialogResult.OK;
            Close();
        };

        Controls.Add(continueButton);
        Controls.Add(_label);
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
        if (left <= 0)
        {
            DialogResult = DialogResult.Cancel;
            Close();
            return;
        }

        _label.Text = string.Format(_message, left);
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
