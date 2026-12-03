namespace SharedPc.Kiosk.UI;

internal sealed class FinishInfoForm : Form
{
    public FinishInfoForm()
    {
        Text = "Çıkış yap";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        TopMost = true;
        ClientSize = new Size(640, 520);
        BackColor = Color.White;
        Font = new Font("Segoe UI", 12F);

        var title = new Label
        {
            Text = "İşlemi bitirmeden önce",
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
            Text = "Onaylarsanız sırasıyla şunlar yapılır:"
                + Environment.NewLine + Environment.NewLine
                + "1. Chrome, Edge, Word, Excel, ArkSigner ve Java kapanır. Tarayıcı geçmişi ve çerezler silinir. Kaydedilmemiş çalışmalar silinir."
                + Environment.NewLine + Environment.NewLine
                + "2. İnternet oturumu kapatılır. Sizden sonraki kişi sizin bağlantınızı kullanamaz."
                + Environment.NewLine + Environment.NewLine
                + "3. Kiosk İndirilenler klasöründeki dosyalar silinir. Bilgisayarın kendi İndirilenler klasörüne dokunulmaz."
                + Environment.NewLine + Environment.NewLine
                + "4. Ekran yeni kullanıcı için başlangıca döner."
                + Environment.NewLine + Environment.NewLine
                + "Devam etmek istiyor musunuz?"
        };
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 64,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(16, 8, 16, 8)
        };
        var approve = new Button
        {
            Text = "Onaylıyorum",
            Width = 160,
            Height = 40,
            BackColor = Color.FromArgb(196, 43, 43),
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
        Controls.Add(body);
        Controls.Add(buttons);
        Controls.Add(title);
    }
}
