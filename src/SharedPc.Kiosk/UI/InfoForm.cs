namespace SharedPc.Kiosk.UI;

internal sealed class InfoForm : Form
{
    public InfoForm(bool requireApproval)
    {
        Text = "Bilgi";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(640, 500);
        BackColor = Color.White;
        Font = new Font("Segoe UI", 12F);

        var title = new Label
        {
            Text = "Ortak bilgisayar kullanımı",
            Font = new Font("Segoe UI", 18F, FontStyle.Bold),
            ForeColor = Color.FromArgb(14, 53, 88),
            Dock = DockStyle.Top,
            Height = 56,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(24, 0, 0, 0)
        };
        var body = new Label
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(24, 8, 24, 8),
            ForeColor = Color.FromArgb(36, 48, 60),
            Text = "Bu bilgisayar ortak kullanıma açıktır."
                + Environment.NewLine + Environment.NewLine
                + "Yasal zorunluluk gereği internet erişimine ilişkin işlem kayıtları tutulabilir."
                + Environment.NewLine + Environment.NewLine
                + "Bilgi güvenliği gereği USB bellek, taşınabilir disk ve telefon belleği kullanıma kapalıdır. Dosya kopyalanamaz. E-imza takılabilir."
                + Environment.NewLine + Environment.NewLine
                + "İşiniz bittiğinde kırmızı Çıkış yap düğmesine basınız. İnternet oturumu kapanır ve sizden sonraki kişi sizin bağlantınızı kullanamaz. İndirilen dosyalar da silinir."
                + Environment.NewLine + Environment.NewLine
                + "Belirlenen süre boyunca hiçbir işlem yapılmazsa internet oturumu kendiliğinden kapatılır."
        };
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 64,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(16, 8, 16, 8)
        };
        if (requireApproval)
        {
            var approve = new Button
            {
                Text = "Onaylıyorum",
                Width = 160,
                Height = 40,
                BackColor = Color.FromArgb(248, 152, 28),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                DialogResult = DialogResult.OK
            };
            var decline = new Button
            {
                Text = "Vazgeç",
                Width = 120,
                Height = 40,
                DialogResult = DialogResult.Cancel
            };
            approve.FlatAppearance.BorderSize = 0;
            buttons.Controls.Add(approve);
            buttons.Controls.Add(decline);
            AcceptButton = approve;
            CancelButton = decline;
        }
        else
        {
            var close = new Button
            {
                Text = "Kapat",
                Width = 120,
                Height = 40,
                BackColor = Color.FromArgb(248, 152, 28),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                DialogResult = DialogResult.OK
            };
            close.FlatAppearance.BorderSize = 0;
            buttons.Controls.Add(close);
            AcceptButton = close;
            CancelButton = close;
        }

        Controls.Add(body);
        Controls.Add(buttons);
        Controls.Add(title);
    }
}
