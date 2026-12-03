using SharedPc.Kiosk.Models;

namespace SharedPc.Kiosk.UI;

internal sealed class StartScreenForm : Form
{
    private readonly Label _title = new()
    {
        Text = "Shared PC Kiosk",
        Font = new Font("Segoe UI", 28F, FontStyle.Bold),
        ForeColor = Color.FromArgb(11, 58, 106),
        AutoSize = false,
        Height = 70,
        Dock = DockStyle.Top,
        TextAlign = ContentAlignment.BottomCenter
    };

    private readonly Label _subtitle = new()
    {
        Text = "Ortak kullanım bilgisayarı",
        Font = new Font("Segoe UI", 16F),
        Height = 40,
        Dock = DockStyle.Top,
        TextAlign = ContentAlignment.MiddleCenter
    };

    private readonly Label _status = new()
    {
        Font = new Font("Segoe UI", 13F),
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleCenter
    };

    private readonly Button _retry = new()
    {
        Text = "Yeniden dene",
        Visible = false,
        Width = 180,
        Height = 44,
        Anchor = AnchorStyles.None
    };

    public event EventHandler? RetryRequested;

    public StartScreenForm()
    {
        Text = "Shared PC Kiosk";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.FromArgb(245, 247, 250);
        Padding = new Padding(40);
        Controls.Add(_status);
        Controls.Add(_subtitle);
        Controls.Add(_title);
        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 80 };
        _retry.Location = new Point(20, 16);
        bottom.Resize += (_, _) => _retry.Left = Math.Max(0, (bottom.Width - _retry.Width) / 2);
        bottom.Controls.Add(_retry);
        Controls.Add(bottom);
        _retry.Click += (_, _) => RetryRequested?.Invoke(this, EventArgs.Empty);
    }

    public void ShowReady(KioskConfig config, string message)
    {
        TopMost = false;
        _retry.Visible = false;
        _subtitle.Text = "İşiniz bitince İşlemi Bitir düğmesine basın.";
        _status.Text = message + Environment.NewLine + Environment.NewLine
            + "Yazdırma yalnızca tanımlı yazıcıya gider: " + config.PrinterName;
    }

    public void ShowPreview()
    {
        TopMost = false;
        _retry.Visible = false;
        _subtitle.Text = "Bu oturum kiosk hesabı değil.";
        _status.Text = "Önizleme açık. Oturum temizliği, hotspot çıkışı ve dosya silme bu hesapta çalışmaz.";
    }

    public void ShowBlocked(string message, bool allowRetry)
    {
        TopMost = true;
        _retry.Visible = allowRetry;
        _subtitle.Text = "Kiosk kullanıma açılmadı.";
        _status.Text = message;
        BringToFront();
    }
}
