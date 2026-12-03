using SharedPc.Kiosk.Models;
using SharedPc.Kiosk.Services;

namespace SharedPc.Kiosk.UI;

internal sealed class DownloadsForm : Form
{
    private readonly KioskConfig _config;
    private readonly ListView _list;
    private readonly Label _status;

    public string? ChosenLauncher { get; private set; }

    public string? ChosenFile { get; private set; }

    public DownloadsForm(KioskConfig config)
    {
        _config = config;
        Text = "İndirilenler";
        TopMost = true;
        StartPosition = FormStartPosition.CenterScreen;
        MinimizeBox = false;
        MaximizeBox = false;
        ClientSize = new Size(760, 480);
        Font = new Font("Segoe UI", 10F);

        _status = new Label { Dock = DockStyle.Bottom, Height = 32, TextAlign = ContentAlignment.MiddleLeft };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 48, FlowDirection = FlowDirection.RightToLeft };
        var closeButton = new Button { Text = "Kapat", Width = 120, Height = 36 };
        var openButton = new Button { Text = "Aç", Width = 120, Height = 36 };
        var refreshButton = new Button { Text = "Yenile", Width = 120, Height = 36 };
        closeButton.Click += (_, _) => Close();
        openButton.Click += (_, _) => OpenSelected();
        refreshButton.Click += (_, _) => LoadFiles();
        buttons.Controls.Add(closeButton);
        buttons.Controls.Add(openButton);
        buttons.Controls.Add(refreshButton);

        _list = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            MultiSelect = false,
            HeaderStyle = ColumnHeaderStyle.Nonclickable
        };
        _list.Columns.Add("Ad", 320);
        _list.Columns.Add("Durum", 220);
        _list.Columns.Add("Boyut", 120);
        _list.DoubleClick += (_, _) => OpenSelected();

        Controls.Add(_list);
        Controls.Add(buttons);
        Controls.Add(_status);
        Load += (_, _) => LoadFiles();
    }

    private void LoadFiles()
    {
        _list.Items.Clear();
        try
        {
            var folder = BrowserDownloads.ResolveFolder(_config.ResolvedDownloadsPath(), _config.IsCurrentKioskUser());
            foreach (var entry in DownloadCatalog.List(folder))
            {
                var item = new ListViewItem(entry.Name) { Tag = entry };
                item.SubItems.Add(entry.Reason);
                item.SubItems.Add(entry.Length > 0 ? entry.Length.ToString("N0") : "");
                if (!entry.CanOpen)
                {
                    item.ForeColor = Color.DimGray;
                }

                _list.Items.Add(item);
            }

            _status.Text = folder;
        }
        catch (Exception ex)
        {
            _status.Text = ex.Message;
        }
    }

    private void OpenSelected()
    {
        if (_list.SelectedItems.Count != 1 || _list.SelectedItems[0].Tag is not DownloadEntry entry)
        {
            return;
        }

        string folder;
        try
        {
            folder = BrowserDownloads.ResolveFolder(_config.ResolvedDownloadsPath(), _config.IsCurrentKioskUser());
        }
        catch (Exception ex)
        {
            _status.Text = ex.Message;
            return;
        }

        var launcher = DownloadCatalog.ResolveLauncher(
            folder,
            entry.FullPath,
            OfficeApps.Word(_config.WordPath),
            OfficeApps.Excel(_config.ExcelPath),
            string.IsNullOrWhiteSpace(_config.ChromePath) ? _config.BrowserPath : _config.ChromePath);
        if (launcher is null)
        {
            _status.Text = entry.Reason;
            return;
        }

        ChosenLauncher = launcher;
        ChosenFile = entry.FullPath;
        DialogResult = DialogResult.OK;
        Close();
    }
}
