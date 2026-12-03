using SharedPc.Kiosk.Services;

namespace SharedPc.Kiosk.UI;

internal sealed class PrintJobsForm : Form
{
    private readonly ListView _list = new();

    public PrintJobsForm()
    {
        Text = "Yazıcı iş listesi";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        TopMost = true;
        ClientSize = new Size(760, 460);
        Font = new Font("Segoe UI", 11F);

        _list.Dock = DockStyle.Fill;
        _list.View = View.Details;
        _list.FullRowSelect = true;
        _list.GridLines = true;
        _list.Columns.Add("Yazıcı", 180);
        _list.Columns.Add("Belge", 280);
        _list.Columns.Add("Durum", 140);
        _list.Columns.Add("Sayfa", 80);

        var cancel = new Button
        {
            Text = "Seçileni iptal et",
            Dock = DockStyle.Bottom,
            Height = 44
        };
        cancel.Click += (_, _) => CancelSelected();
        var close = new Button
        {
            Text = "Kapat",
            Dock = DockStyle.Bottom,
            Height = 44,
            DialogResult = DialogResult.Cancel
        };
        close.Click += (_, _) => Close();
        Controls.Add(_list);
        Controls.Add(cancel);
        Controls.Add(close);
        Load += (_, _) => Fill();
    }

    private void Fill()
    {
        _list.Items.Clear();
        var jobs = PrintQueue.List();
        if (jobs.Count == 0)
        {
            _list.Items.Add(new ListViewItem(["—", "Kuyrukta iş yok", "—", "—"]));
            return;
        }

        foreach (var job in jobs)
        {
            var item = new ListViewItem([job.Printer, job.Document, job.Status, job.Pages])
            {
                Tag = job
            };
            _list.Items.Add(item);
        }
    }

    private void CancelSelected()
    {
        if (_list.SelectedItems.Count != 1 || _list.SelectedItems[0].Tag is not PrintJobRow job)
        {
            return;
        }

        if (!PrintQueue.Cancel(job.Printer, job.JobId))
        {
            _list.Items.Insert(0, new ListViewItem([job.Printer, "İptal edilemedi", job.Status, job.Pages]));
            return;
        }

        KioskLog.Information("Yazıcı işi iptal edildi.");
        Fill();
    }
}
