using SharedPc.Kiosk.Models;
using SharedPc.Kiosk.Native;
using SharedPc.Kiosk.Services;

namespace SharedPc.Kiosk.UI;

internal sealed class AppBarForm : Form
{
    private readonly System.Windows.Forms.Timer _idle = new() { Interval = 1000 };
    private readonly System.Windows.Forms.Timer _desktop = new() { Interval = 1000 };
    private readonly System.Windows.Forms.Timer _internet = new() { Interval = 5000 };
    private readonly System.Windows.Forms.Timer _smartCard = new() { Interval = 2000 };
    private readonly Label _smartCardHome = new();
    private int _smartCardGeneration;
    private bool _checkingInternet;
    private bool _hasInternet;
    private SessionBar? _sessionBar;
    private readonly List<string> _launchedExePaths = [];
    private bool _authorizedExit;
    private readonly Label _status = new();
    private readonly Panel _home = new();
    private readonly Label _documentsTitle = GroupTitle("Belgeler");
    private readonly Label _sitesTitle = GroupTitle("Siteler");
    private readonly Label _actionsTitle = GroupTitle("İşlem");
    private bool _layingOut;
    private Control[] _documentTiles = [];
    private Control[] _siteTiles = [];
    private Control[] _actionTiles = [];
    private readonly Button _retry = new();
    private readonly Button _closePreview = new();
    private readonly List<int> _launchedProcessIds = [];
    private readonly List<IntPtr> _appWindows = [];
    private readonly Dictionary<IntPtr, long> _openedAt = new();
    private readonly KioskTile _word;
    private readonly KioskTile _excel;
    private readonly KioskTile _edge;
    private readonly KioskTile _chrome;
    private readonly KioskTile _downloads;
    private readonly KioskTile _finish;
    private readonly KioskTile _palma;
    private readonly KioskTile _arkSigner;
    private readonly PrinterCard _printer;
    private readonly HotspotClient _hotspot = new();
    private KioskConfig? _config;
    private bool _suspendIdle;
    private bool _busy;
    private bool _nightlyRunning;
    private int _modalDepth;
    private bool _sessionArmed;
    private bool _restingAtHome;
    private int _printerTicks;
    private int _reportSlot = -1;
    private bool _diskLow;
    private string _printerFault = "";
    private int _diskTicks;
    private bool _allowRetry;
    private bool _appsOpen;
    private readonly List<Form> _screenCovers = [];
    private string _retryCommand = "PREP";
    private UiPhase _phase = UiPhase.Starting;

    public AppBarForm()
    {
        Text = "Shared PC Kiosk";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.FromArgb(238, 243, 246);
        ForeColor = Color.FromArgb(28, 42, 56);
        TopMost = true;
        Bounds = Screen.PrimaryScreen?.Bounds ?? SystemInformation.VirtualScreen;

        var topGap = new Panel
        {
            Dock = DockStyle.Top,
            Height = 72,
            BackColor = Color.FromArgb(238, 243, 246)
        };
        _smartCardHome.Dock = DockStyle.Top;
        _smartCardHome.Height = 36;
        _smartCardHome.AutoEllipsis = true;
        _smartCardHome.TextAlign = ContentAlignment.MiddleCenter;
        _smartCardHome.Font = new Font("Segoe UI", 12F, FontStyle.Bold);
        _smartCardHome.ForeColor = Color.FromArgb(90, 104, 118);
        _smartCardHome.BackColor = Color.FromArgb(238, 243, 246);
        _smartCardHome.Text = "E-imza takılı değil. USB ile dosya alışverişi kapalı.";

        _status.Font = new Font("Segoe UI", 13F);
        _status.ForeColor = Color.FromArgb(28, 42, 56);
        _status.Dock = DockStyle.Bottom;
        _status.Height = 72;
        _status.TextAlign = ContentAlignment.MiddleCenter;

        _retry.Text = "Yeniden dene";
        _retry.Visible = false;
        _retry.AutoSize = true;
        _retry.Font = new Font("Segoe UI", 12F, FontStyle.Bold);
        _retry.Padding = new Padding(18, 8, 18, 8);
        _retry.Anchor = AnchorStyles.None;
        _retry.Click += async (_, _) =>
        {
            if (_allowRetry)
            {
                await RunBrokerAsync(_retryCommand);
            }
        };
        _closePreview.Text = "Önizlemeyi Kapat";
        _closePreview.Visible = false;
        _closePreview.AutoSize = true;
        _closePreview.Font = new Font("Segoe UI", 12F, FontStyle.Bold);
        _closePreview.BackColor = Color.White;
        _closePreview.ForeColor = Color.FromArgb(8, 28, 58);
        _closePreview.Padding = new Padding(16, 8, 16, 8);
        _closePreview.Click += (_, _) =>
        {
            _authorizedExit = true;
            Close();
        };

        _home.Dock = DockStyle.Fill;
        _home.AutoScroll = false;
        _home.BackColor = Color.FromArgb(238, 243, 246);
        _home.Resize += (_, _) => CenterTiles();

        _word = Tile("Word", "W", () => Launch(OfficeApps.Word(_config?.WordPath), "Word"));
        _excel = Tile("Excel", "X", () => Launch(OfficeApps.Excel(_config?.ExcelPath), "Excel"));
        _edge = Tile("Edge", "E", () => Launch(EdgePath(), "Edge"));
        _chrome = Tile("Chrome", "C", () => Launch(_config?.ChromePath, "Chrome"));
        _palma = Tile("Palma", "P", () => Launch(_config?.PalmaPath, "Palma"));
        _arkSigner = Tile("ArkSigner", "A", OpenArkSigner);
        _downloads = Tile("İndirilenler", "Dosya", ShowDownloadsAsync);
        _printer = new PrinterCard(() => ShowModal(new PrintJobsForm()), () => _ = RestartPrinterAsync());
        _finish = Tile("Çıkış yap", "Çık", async () => { await FinishAsync(confirm: true); });
        _finish.Red = true;
        _documentTiles = [_word, _excel, _palma, _arkSigner, _downloads];
        _siteTiles = [_edge, _chrome];
        _actionTiles = [_printer, _finish];
        _home.Controls.Add(_documentsTitle);
        _home.Controls.AddRange(_documentTiles);
        _home.Controls.Add(_sitesTitle);
        _home.Controls.AddRange(_siteTiles);
        _home.Controls.Add(_actionsTitle);
        _home.Controls.AddRange(_actionTiles);

        var retryHost = new Panel { Dock = DockStyle.Bottom, Height = 64, BackColor = Color.FromArgb(238, 243, 246) };
        retryHost.Resize += (_, _) => _retry.Location = new Point(Math.Max(0, (retryHost.Width - _retry.Width) / 2), 8);
        retryHost.Controls.Add(_retry);
        retryHost.Controls.Add(_closePreview);
        retryHost.Resize += (_, _) => _closePreview.Location = new Point(Math.Max(0, retryHost.Width - _closePreview.Width - 24), 8);

        var footer = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 52,
            BackColor = Color.FromArgb(14, 53, 88)
        };
        var department = new Label
        {
            Text = "Shared PC Kiosk",
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 13F, FontStyle.Bold),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter
        };
        var info = new Button
        {
            Text = "Bilgi",
            Width = 120,
            Dock = DockStyle.Right,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(248, 152, 28),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 11F, FontStyle.Bold)
        };
        info.FlatAppearance.BorderSize = 0;
        info.Click += (_, _) =>
        {
            using var dialog = new InfoForm(requireApproval: false);
            ShowModal(dialog);
        };
        var versionLabel = new Label
        {
            Text = "Sürüm " + KioskVersion.Current,
            Dock = DockStyle.Left,
            Width = 150,
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 11F),
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(16, 0, 0, 0)
        };
        footer.Controls.Add(info);
        footer.Controls.Add(versionLabel);
        footer.Controls.Add(department);

        Controls.Add(_home);
        Controls.Add(retryHost);
        Controls.Add(_status);
        Controls.Add(footer);
        Controls.Add(_smartCardHome);
        Controls.Add(topGap);

        _idle.Tick += async (_, _) => await IdleTickAsync();
        _desktop.Tick += (_, _) => FollowDesktop();
        _internet.Tick += async (_, _) => await RefreshInternetAsync();
        _smartCard.Tick += (_, _) => RefreshSmartCard();
        Shown += async (_, _) => await StartAsync();
        Resize += (_, _) => CenterTiles();
    }

    protected override CreateParams CreateParams
    {
        get
        {
            const int wsExToolWindow = 0x00000080;
            var parameters = base.CreateParams;
            parameters.ExStyle |= wsExToolWindow;
            return parameters;
        }
    }

    protected override void OnShown(EventArgs e)
    {
        _sessionBar ??= new SessionBar(ExitKiosk, ShowWindowSwitcher, () => _ = FinishAsync(confirm: true), () => _ = ShowDownloadsAsync(), () => _ = Connect());
        if (!_sessionBar.Visible)
        {
            _sessionBar.Show(this);
        }

        KioskKeyFilter.BindAltTab(this, ShowWindowSwitcher);
        CoverAllScreens();
        base.OnShown(e);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_authorizedExit && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            return;
        }

        base.OnFormClosing(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _idle.Stop();
        _desktop.Stop();
        _internet.Stop();
        _smartCard.Stop();
        foreach (var cover in _screenCovers)
        {
            cover.Close();
        }

        if (_sessionBar is not null && !_sessionBar.IsDisposed)
        {
            _sessionBar.Shutdown();
        }

        OfficeSaveLocation.Restore();
        BrowserDownloads.Restore();
        KioskWatchdog.MarkCleanExit();
        base.OnFormClosed(e);
    }

    private async Task StartAsync()
    {
        CoverAllScreens();
        SetTilesEnabled(false);
        _status.Text = "Hazırlanıyor";
        try
        {
            _config = ConfigStore.Load();
            LoadIcons();
        }
        catch (Exception ex)
        {
            Block(ex.Message, allowRetry: false);
            return;
        }

        if (!_config.IsCurrentKioskUser())
        {
            _phase = UiPhase.Ready;
            ShowHome("Önizleme. Bu hesapta temizlik ve hotspot çıkışı yapılmaz.");
            SetTilesEnabled(true);
            _closePreview.Visible = true;
            _idle.Start();
            _desktop.Start();
            _internet.Start();
            _smartCard.Start();
            RefreshSmartCard();
            RefreshPrinter();
            ClipboardGuard.Clear();
            KioskLog.Information("Kiosk açıldı. Sürüm " + KioskVersion.Current + ".");
            await RefreshInternetAsync();
            return;
        }

        UsbStoragePolicy.ApplyForCurrentUser();
        ShellBrowsePolicy.ApplyForCurrentUser();
        var secured = await BrokerClient.SendAsync(_config, "SECURE", CancellationToken.None);
        if (!secured.Ready)
        {
            KioskLog.Warning("Ctrl+Alt+Del ekranı kısıtlanamadı. " + secured.Message);
        }

        WatchKnownApps();
        try
        {
            SaveFolderGuard.Apply(_config.ResolvedDownloadsPath());
        }
        catch (Exception ex)
        {
            KioskLog.Warning("Kayıt klasörü kilitlenemedi. " + ex.Message);
        }

        await RunBrokerAsync("PREP");
        _idle.Start();
        _desktop.Start();
        _internet.Start();
        _smartCard.Start();
        RefreshSmartCard();
        RefreshPrinter();
        ClipboardGuard.Clear();
        KioskLog.Information("Kiosk açıldı. Sürüm " + KioskVersion.Current + ".");
        await RefreshInternetAsync();
    }

    private async Task RunBrokerAsync(string command)
    {
        if (_config is null)
        {
            return;
        }

        _busy = true;
        _phase = UiPhase.Busy;
        ShowShell();
        SetTilesEnabled(false);
        _status.Text = "Hazırlanıyor. Temizlik bitmeden yeni oturum açılmaz.";
        _retry.Visible = false;
        var reply = await BrokerClient.SendAsync(_config, command, CancellationToken.None);
        if (!reply.Ready && reply.Message.Contains("Hotspot çıkış", StringComparison.Ordinal))
        {
            UsageReport.NoteFault("İnternet çıkışı başarısız.");
        }

        _busy = false;
        if (!reply.Ready)
        {
            _retryCommand = command;
            Block(reply.Message, allowRetry: true);
            return;
        }

        _phase = UiPhase.Ready;
        _allowRetry = false;
        ShowHome(reply.Message);
        SetTilesEnabled(true);
    }

    private async Task<bool> FinishAsync(bool confirm)
    {
        if (_config is null || _busy || _phase != UiPhase.Ready)
        {
            return false;
        }

        if (confirm)
        {
            _suspendIdle = true;
            DialogResult approval;
            using (var notice = new FinishInfoForm())
            {
                approval = ShowModal(notice);
            }

            _suspendIdle = false;
            if (approval != DialogResult.OK)
            {
                _status.Text = "İşlem bitirme iptal edildi.";
                return false;
            }
        }

        KioskLog.Information(confirm ? "Oturum kapatma başladı." : "Boşta kalma nedeniyle oturum kapatılıyor.");
        if (!_config.IsCurrentKioskUser())
        {
            try
            {
                var folder = BrowserDownloads.ResolveFolder(_config.ResolvedDownloadsPath(), kioskUser: false);
                var removed = BrowserDownloads.Clear(folder, _config.ResolvedDownloadsPath());
                _status.Text = "Kiosk İndirilenler klasörü temizlendi. " + removed + " öğe silindi.";
                KioskLog.Information("Oturum kapatıldı. Kiosk indirilenler temizlendi.");
                CloseUsageSession();
            }
            catch (Exception ex)
            {
                _status.Text = "Kiosk İndirilenler klasörü silinemedi. Açık belgeyi kapatıp yeniden deneyin. " + ex.Message;
                return false;
            }

            return true;
        }

        _suspendIdle = true;
        await RunBrokerAsync("FINISH");
        _suspendIdle = false;
        if (_phase == UiPhase.Ready)
        {
            KioskLog.Information("Oturum kapatıldı.");
            CloseUsageSession();
        }

        return _phase == UiPhase.Ready;
    }

    private async Task ShowDownloadsAsync()
    {
        if (_config is null || _busy || _phase != UiPhase.Ready)
        {
            return;
        }

        _sessionBar?.CloseMenu();
        _suspendIdle = true;
        using var dialog = new DownloadsForm(_config);
        if (ShowModal(dialog) == DialogResult.OK
            && !string.IsNullOrWhiteSpace(dialog.ChosenLauncher)
            && !string.IsNullOrWhiteSpace(dialog.ChosenFile))
        {
            await Launch(dialog.ChosenLauncher, Path.GetFileName(dialog.ChosenFile), dialog.ChosenFile);
        }
        _suspendIdle = false;
    }

    private async Task Connect()
    {
        if (_config is null || _phase != UiPhase.Ready || _hasInternet)
        {
            return;
        }

        var browser = EdgePath();
        if (string.IsNullOrWhiteSpace(browser))
        {
            browser = _config?.ChromePath;
        }

        _suspendIdle = true;
        DialogResult approval;
        using (var notice = new InfoForm(requireApproval: true))
        {
            approval = ShowModal(notice);
        }

        _suspendIdle = false;
        if (approval != DialogResult.OK)
        {
            _status.Text = "İnternet bağlantısı onaylanmadı.";
            return;
        }

        await Launch(browser, "İnternete Bağlan", _config?.InternetConnectUrl);
    }

    private async Task Launch(string? path, string label, string? argument = null)
    {
        if (_config is null || _phase != UiPhase.Ready)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            _status.Text = label + " bulunamadı.";
            return;
        }

        if (await BlockedWithoutInternetAsync(path, argument))
        {
            return;
        }

        if (argument is not null && argument.EndsWith(".jnlp", StringComparison.OrdinalIgnoreCase))
        {
            JavaWebStart.Unblock(argument);
        }

        if (!_sessionArmed)
        {
            ClipboardGuard.Clear();
            var number = UsageReport.Begin();
            _sessionBar?.SetSession(number);
        }

        _sessionArmed = true;
        UsageReport.NoteProgram(label);

        try
        {
            if (!_launchedExePaths.Contains(path, StringComparer.OrdinalIgnoreCase))
            {
                _launchedExePaths.Add(path);
            }

            var office = IsOffice(path);
            var browser = BrowserDownloads.IsBrowser(path);
            string? saveFolder = null;
            IReadOnlyList<string>? browserArguments = null;
            Func<int, bool>? browserProcess = null;
            if (office)
            {
                saveFolder = OfficeSaveLocation.Prepare(_config.ResolvedDownloadsPath(), _config.IsCurrentKioskUser());
            }
            else if (browser)
            {
                saveFolder = BrowserDownloads.Prepare(_config.ResolvedDownloadsPath(), _config.IsCurrentKioskUser());
                BrowserDownloads.EnsureProfile(path, saveFolder);
                browserArguments = BrowserDownloads.LaunchArguments(path);
                var profile = BrowserDownloads.ProfileDirectory(path);
                browserProcess = processId => ProcessCommandLine.Contains(processId, profile);
            }

            if (IsArkSigner(path))
            {
                if (ShowRunningArkSigner())
                {
                    return;
                }
            }

            if (string.IsNullOrWhiteSpace(argument))
            {
                var open = WindowFocus.FindMain(path, browserProcess);
                if (WindowFocus.IsOpen(open))
                {
                    _appWindows.Add(open);
                    _appsOpen = true;
                    PresentApp(open);
                    _status.Text = StatusForLaunch(label, office, browser, saveFolder);
                    return;
                }
            }

            var companions = CompanionExecutables(path);
            foreach (var companion in companions)
            {
                if (!_launchedExePaths.Contains(companion, StringComparer.OrdinalIgnoreCase))
                {
                    _launchedExePaths.Add(companion);
                }
            }

            var existing = new HashSet<IntPtr>();
            foreach (var companion in companions)
            {
                foreach (var openHandle in WindowFocus.Snapshot(companion))
                {
                    existing.Add(openHandle);
                }
            }

            LowerShell();
            var process = AppLauncher.Start(path, argument, saveFolder ?? _config.ResolvedDownloadsPath(), browserArguments);
            if (process is not null)
            {
                _launchedProcessIds.Add(process.Id);
            }

            var signer = Path.GetFileName(path).StartsWith("ArkSigner", StringComparison.OrdinalIgnoreCase);
            var waitMs = browser ? 8000 : signer ? 20000 : 15000;
            var handle = await Task.Run(() => WindowFocus.WaitForAny(companions, existing, waitMs, relaxed: !browser));
            if (!WindowFocus.IsOpen(handle))
            {
                handle = WindowFocus.FindMain(path, browserProcess);
            }

            if (!WindowFocus.IsOpen(handle))
            {
                handle = WindowFocus.FindMain(path, null);
            }

            var stillRunning = false;
            try
            {
                stillRunning = process is not null && !process.HasExited;
            }
            catch (Exception)
            {
                stillRunning = false;
            }

            if (!WindowFocus.IsOpen(handle))
            {
                if (stillRunning)
                {
                    _appsOpen = true;
                    LowerShell();
                    _status.Text = label + " açılıyor.";
                    return;
                }

                _status.Text = label + " açıldı ama penceresi öne alınamadı.";
                ShowShell();
                return;
            }

            _appWindows.Add(handle);
            _appsOpen = true;
            PresentApp(handle);
            _status.Text = StatusForLaunch(label, office, browser, saveFolder);
        }
        catch (Exception ex)
        {
            _status.Text = ex.Message;
            ShowShell();
        }
    }

    private static List<string> CompanionExecutables(string path)
    {
        var companions = new List<string> { path };
        var directory = Path.GetDirectoryName(path);
        var fileName = Path.GetFileName(path);
        if (string.IsNullOrWhiteSpace(directory))
        {
            return companions;
        }

        if (fileName.StartsWith("ArkSigner", StringComparison.OrdinalIgnoreCase))
        {
            AddExisting(companions, directory, "ArkSignerManagement.exe", "ArkSignerBEs.exe", "ArkSignerServiceConn.exe");
        }

        if (fileName.Equals("javaws.exe", StringComparison.OrdinalIgnoreCase)
            || fileName.Equals("java.exe", StringComparison.OrdinalIgnoreCase)
            || fileName.Equals("javaw.exe", StringComparison.OrdinalIgnoreCase)
            || fileName.Equals("jp2launcher.exe", StringComparison.OrdinalIgnoreCase))
        {
            AddExisting(companions, directory, "javaws.exe", "java.exe", "javaw.exe", "jp2launcher.exe", "ssvagent.exe");
            var latest = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Java", "latest", "jre-1.8", "bin");
            AddExisting(companions, latest, "javaws.exe", "java.exe", "javaw.exe", "jp2launcher.exe", "ssvagent.exe");
        }

        return companions;
    }

    private static void AddExisting(List<string> companions, string directory, params string[] names)
    {
        if (!Directory.Exists(directory))
        {
            return;
        }

        foreach (var name in names)
        {
            var candidate = Path.Combine(directory, name);
            if (File.Exists(candidate) && !companions.Contains(candidate, StringComparer.OrdinalIgnoreCase))
            {
                companions.Add(candidate);
            }
        }
    }

    private static string StatusForLaunch(string label, bool office, bool browser, string? folder)
    {
        if (office)
        {
            return label + " açık. Dosya yalnız İndirilenler klasörüne kaydedilir.";
        }

        if (browser)
        {
            return label + " açık. İndirme doğrudan: " + folder;
        }

        return label + " açık";
    }

    private static readonly string[] ArkSignerProcessNames =
    [
        "ArkSignerBEs",
        "ArkSignerManagement",
        "ArkSignerServiceConn"
    ];

    private const string ArkSignerPage = "https://local.pwsigner.ark-teknoloji.com:16357/";

    private async Task OpenArkSigner()
    {
        var path = ArkSignerApps.Resolve(_config?.ArkSignerPath);
        if (!string.IsNullOrWhiteSpace(path) && !WindowFocus.AnyProcess(ArkSignerProcessNames))
        {
            await Launch(path, "ArkSigner");
        }

        var browser = _config?.ChromePath;
        if (string.IsNullOrWhiteSpace(browser) || !File.Exists(browser))
        {
            browser = EdgePath();
        }

        var trusted = await ArkSignerTrust.EnsureAsync();
        if (trusted && !string.IsNullOrWhiteSpace(browser))
        {
            BrowserDownloads.CloseKioskProfile(browser);
        }

        await Launch(browser, "ArkSigner", ArkSignerPage);
        _status.Text = trusted
            ? "ArkSigner sayfası açıldı."
            : "ArkSigner sayfasında Güveniyorum deyin. Ondan sonra çalışır.";
    }

    private static bool IsArkSignerPage(string? argument)
    {
        return !string.IsNullOrWhiteSpace(argument)
            && argument.StartsWith("https://local.pwsigner.ark-teknoloji.com", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsArkSigner(string path)
    {
        return Path.GetFileName(path).StartsWith("ArkSigner", StringComparison.OrdinalIgnoreCase);
    }

    private bool ShowRunningArkSigner()
    {
        if (!WindowFocus.AnyProcess(ArkSignerProcessNames))
        {
            return false;
        }

        var handle = WindowFocus.Reveal(ArkSignerProcessNames, AppArea());
        if (WindowFocus.IsOpen(handle))
        {
            if (!_appWindows.Contains(handle))
            {
                _appWindows.Add(handle);
            }

            _appsOpen = true;
            PresentApp(handle);
            _status.Text = "ArkSigner açık.";
            return true;
        }

        if (WindowFocus.AnyProcess(["ArkSignerManagement"]))
        {
            _status.Text = "ArkSigner çalışıyor, penceresi bulunamadı.";
            return true;
        }

        return false;
    }

    private static bool IsOffice(string path)
    {
        var name = Path.GetFileName(path);
        return name.Equals("WINWORD.EXE", StringComparison.OrdinalIgnoreCase)
            || name.Equals("EXCEL.EXE", StringComparison.OrdinalIgnoreCase);
    }

    private string? EdgePath()
    {
        if (_config is null)
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(_config.BrowserPath)
            && _config.BrowserPath.Contains("msedge", StringComparison.OrdinalIgnoreCase))
        {
            return _config.BrowserPath;
        }

        return _config.BrowserName.Equals("Edge", StringComparison.OrdinalIgnoreCase) ? _config.BrowserPath : null;
    }

    private async Task IdleTickAsync()
    {
        if (_suspendIdle || _busy || _phase != UiPhase.Ready || _config is null)
        {
            return;
        }

        try
        {
            _config = ConfigStore.Load();
        }
        catch (Exception ex)
        {
            Block(ex.Message, allowRetry: false);
            return;
        }

        if (!_sessionArmed)
        {
            return;
        }

        var limit = (uint)_config.IdleTimeoutMinutes * 60_000;
        var idleMs = NativeMethods.GetIdleMilliseconds();
        if (idleMs + 60_000 < limit)
        {
            return;
        }

        _suspendIdle = true;
        ShowShell();
        var remainingSeconds = (int)Math.Ceiling((limit - idleMs) / 1000.0);
        if (remainingSeconds > 20)
        {
            using var warning = new IdleWarningForm(remainingSeconds);
            if (ShowModal(warning) == DialogResult.OK)
            {
                _suspendIdle = false;
                return;
            }
        }

        using (var countdown = new CountdownForm(20, "İşlem olmadığı için internet oturumu {0} saniye içinde kapatılacak."))
        {
            if (ShowModal(countdown) == DialogResult.OK)
            {
                _suspendIdle = false;
                return;
            }
        }

        if (!_config.IsCurrentKioskUser())
        {
            var logout = await _hotspot.LogoutAsync(_config.HotspotLogoutUrl, CancellationToken.None);
            if (!logout.Ok)
            {
                UsageReport.NoteFault("İnternet çıkışı başarısız.");
            }

            ShowHome(logout.Message);
            CloseUsageSession();
            _suspendIdle = false;
            return;
        }

        await FinishAsync(confirm: false);
        _suspendIdle = false;
    }

    private void FollowDesktop()
    {
        UpdateClock();
        UpdateDisk();
        RefreshPrinterSometimes();
        if (_config is not null)
        {
            var now = DateTime.Now;
            var slot = (now.Hour * 60) + now.Minute;
            if (slot != _reportSlot)
            {
                _reportSlot = slot;
                _ = UsageReport.TrySendDueAsync(_config);
                if (UsageReport.RolledToNewDay())
                {
                    _sessionArmed = false;
                    _sessionBar?.SetSession(0);
                }
            }
        }

        if (_modalDepth > 0)
        {
            return;
        }

        if (!_nightlyRunning && _config is not null && _config.IsCurrentKioskUser() && NightlyMaintenance.IsDue(_config))
        {
            _ = NightlyTickAsync();
        }

        TaskbarGuard.Hide();
        if (_phase != UiPhase.Ready || _busy)
        {
            CoverAllScreens();
            return;
        }

        if (_sessionBar?.IsMenuOpen == true)
        {
            _sessionBar.KeepOnTop();
            return;
        }

        if (HasLaunchedApps())
        {
            _appsOpen = true;
            var area = AppArea();
            var focusedHelper = FocusNewHelpers();
            var anyShown = false;
            foreach (var handle in _appWindows.ToArray())
            {
                if (WindowFocus.IsMinimized(handle))
                {
                    continue;
                }

                anyShown = true;
                if (!_openedAt.ContainsKey(handle))
                {
                    _openedAt[handle] = Environment.TickCount64;
                    if (!focusedHelper && !WindowFocus.IsDialog(handle, area))
                    {
                        WindowFocus.Present(handle, area);
                    }
                }
                else if (!focusedHelper
                    && !WindowFocus.IsDialog(handle, area)
                    && Environment.TickCount64 - _openedAt[handle] < 1500
                    && !WindowFocus.Fills(handle, area))
                {
                    WindowFocus.Present(handle, area);
                }
                else
                {
                    WindowFocus.KeepInArea(handle, area);
                }
            }

            MarkOpenApps();
            if (!anyShown)
            {
                if (!_restingAtHome)
                {
                    _restingAtHome = true;
                    ShowShell();
                }
                else
                {
                    _sessionBar?.KeepOnTop();
                }

                return;
            }

            _restingAtHome = false;
            LowerShell();
            _sessionBar?.KeepOnTop();
            return;
        }

        MarkOpenApps();

        if (_appsOpen || !Visible)
        {
            _appsOpen = false;
            ShowShell();
            if (_config is not null && _phase == UiPhase.Ready)
            {
                ShowHome("Bir işlem seçin.");
            }
        }

        CoverAllScreens();
    }

    private void ShowHome(string message)
    {
        _home.Visible = true;
        _retry.Visible = false;
        _status.Text = JoinStatus(message);
        ShowShell();
    }

    private void UpdateClock()
    {
        if (_sessionBar is null)
        {
            return;
        }

        var minutes = _config?.IdleTimeoutMinutes ?? 5;
        var left = _sessionArmed
            ? TimeSpan.FromMinutes(minutes) - TimeSpan.FromMilliseconds(NativeMethods.GetIdleMilliseconds())
            : TimeSpan.FromMinutes(minutes);
        if (left < TimeSpan.Zero)
        {
            left = TimeSpan.Zero;
        }

        var color = left.TotalSeconds <= 30
            ? Color.FromArgb(248, 152, 28)
            : Color.FromArgb(186, 230, 255);
        var remaining = left <= TimeSpan.Zero ? "Süre doldu" : "Kalan " + left.ToString(left.TotalHours >= 1 ? @"h\:mm\:ss" : @"m\:ss");
        _sessionBar.SetClock(DateTime.Now.ToString("HH:mm"), remaining, color);
    }

    private void UpdateDisk()
    {
        _diskTicks++;
        if (_diskTicks % 5 != 0 || _config is null)
        {
            return;
        }

        if (!DiskSpace.TryGetFreeMegabytes(_config.ResolvedDownloadsPath(), out var free))
        {
            return;
        }

        var low = free < _config.LowDiskMegabytes;
        _downloads.Notice = low ? "Az yer: " + free + " MB" : "";
        if (low && !_diskLow)
        {
            UsageReport.NoteFault("Disk azaldı.");
            if (_phase == UiPhase.Ready && !_busy && !_appsOpen)
            {
                _status.Text = JoinStatus("Diskte az yer kaldı. Çıkış yap dosyaları siler.");
            }
        }

        _diskLow = low;
    }

    private readonly Dictionary<string, bool> _appWasOpen = new(StringComparer.Ordinal);
    private static readonly string[] HelperProcessNames =
    [
        "ArkSignerManagement",
        "ArkSignerBEs",
        "ArkSignerServiceConn",
        "javaw",
        "java",
        "javaws",
        "jp2launcher"
    ];

    private void MarkOpenApps()
    {
        var open = new Dictionary<string, bool>(StringComparer.Ordinal)
        {
            ["Word"] = false,
            ["Excel"] = false,
            ["Edge"] = false,
            ["Chrome"] = false
        };
        var minimized = new Dictionary<string, bool>(StringComparer.Ordinal)
        {
            ["Word"] = false,
            ["Excel"] = false,
            ["Edge"] = false,
            ["Chrome"] = false
        };
        foreach (var handle in _appWindows)
        {
            var label = WindowFocus.ProcessName(handle).ToLowerInvariant() switch
            {
                "winword" => "Word",
                "excel" => "Excel",
                "msedge" => "Edge",
                "chrome" => "Chrome",
                _ => ""
            };
            if (label.Length == 0)
            {
                continue;
            }

            open[label] = true;
            if (WindowFocus.IsMinimized(handle))
            {
                minimized[label] = true;
            }
        }

        if (!_busy)
        {
            foreach (var pair in open)
            {
                if (_appWasOpen.TryGetValue(pair.Key, out var wasOpen) && wasOpen && !pair.Value)
                {
                    KioskLog.Information(pair.Key + " kapandı.");
                }
            }
        }

        foreach (var pair in open)
        {
            _appWasOpen[pair.Key] = pair.Value;
        }

        _word.Notice = minimized["Word"] ? "Açık" : "";
        _excel.Notice = minimized["Excel"] ? "Açık" : "";
        _edge.Notice = minimized["Edge"] ? "Açık" : "";
        _chrome.Notice = minimized["Chrome"] ? "Açık" : "";
    }

    private void RefreshPrinterSometimes()
    {
        _printerTicks++;
        if (_printerTicks % 15 == 1)
        {
            RefreshPrinter();
        }

        if (_sessionArmed && _printerTicks % 5 == 0)
        {
            UsageReport.SamplePrints();
        }
    }

    private void CloseUsageSession()
    {
        ClipboardGuard.Clear();
        if (!_sessionArmed)
        {
            return;
        }

        _sessionArmed = false;
        _sessionBar?.SetSession(0);
        try
        {
            UsageReport.End();
        }
        catch (Exception ex)
        {
            KioskLog.Warning("Günlük rapor yazılamadı.");
            _status.Text = ex.Message;
        }
    }

    private void RefreshPrinter()
    {
        var printers = PrinterStatus.ReadAll();
        _printer.SetPrinters(printers);
        var faults = string.Join("; ", printers.Where(printer => printer.Problem).Select(printer => printer.Name + ": " + printer.Text));
        if (faults.Length > 0 && !string.Equals(_printerFault, faults, StringComparison.Ordinal))
        {
            UsageReport.NoteFault("Yazıcı hata verdi. " + faults + ".");
        }

        _printerFault = faults;
    }

    private async Task NightlyTickAsync()
    {
        if (_nightlyRunning || _config is null || !_config.IsCurrentKioskUser() || !NightlyMaintenance.IsDue(_config))
        {
            return;
        }

        _nightlyRunning = true;
        var finished = await FinishAsync(confirm: false);
        if (!finished)
        {
            _nightlyRunning = false;
            return;
        }

        NightlyMaintenance.MarkDone();
        SessionLogoff.LogoffCurrent(_config.KioskUserName);
    }

    private static string JoinStatus(string message)
    {
        var pending = KioskUpdate.PendingMessage();
        return string.IsNullOrWhiteSpace(pending) ? message : message + " " + pending;
    }

    private void LowerShell()
    {
        TopMost = false;
        NativeMethods.SetWindowPos(Handle, new IntPtr(1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
    }

    private void PresentApp(IntPtr handle)
    {
        _sessionBar?.CloseMenu();
        handle = WindowFocus.Restore(handle);
        if (WindowFocus.IsMinimized(handle))
        {
            KioskLog.Information("Küçültülmüş pencere geri açılamadı: " + WindowFocus.ProcessName(handle));
        }

        if (!_appWindows.Contains(handle))
        {
            _appWindows.Add(handle);
        }

        foreach (var other in _appWindows)
        {
            if (other != handle)
            {
                WindowFocus.ReleaseTopMost(other);
            }
        }

        LowerShell();
        var area = AppArea();
        _openedAt[handle] = Environment.TickCount64;
        if (WindowFocus.IsDialog(handle, area))
        {
            WindowFocus.BringToFront(handle);
        }
        else
        {
            WindowFocus.Present(handle, area);
        }

        _sessionBar?.KeepOnTop();
    }

    private void WatchKnownApps()
    {
        if (_config is null)
        {
            return;
        }

        AddWatch(OfficeApps.Word(_config.WordPath));
        AddWatch(OfficeApps.Excel(_config.ExcelPath));
        AddWatch(EdgePath());
        AddWatch(_config.ChromePath);
        AddWatch(_config.PalmaPath);
        AddWatch(ArkSignerApps.Resolve(_config.ArkSignerPath));
    }

    private void AddWatch(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return;
        }

        foreach (var candidate in CompanionExecutables(path))
        {
            if (!_launchedExePaths.Contains(candidate, StringComparer.OrdinalIgnoreCase))
            {
                _launchedExePaths.Add(candidate);
            }
        }
    }

    private bool FocusNewHelpers()
    {
        var focused = false;
        foreach (var handle in WindowFocus.FindProcessWindows(HelperProcessNames, 60, 40))
        {
            if (_openedAt.ContainsKey(handle) || !WindowFocus.IsOpen(handle) || WindowFocus.IsMinimized(handle))
            {
                continue;
            }

            foreach (var other in _appWindows)
            {
                if (other != handle)
                {
                    WindowFocus.ReleaseTopMost(other);
                }
            }

            _openedAt[handle] = Environment.TickCount64;
            WindowFocus.BringToFront(handle);
            focused = true;
        }

        return focused;
    }

    private Rectangle AppArea()
    {
        var screen = Screen.PrimaryScreen?.Bounds ?? Screen.AllScreens[0].Bounds;
        var bar = _sessionBar?.BarHeight ?? 72;
        return new Rectangle(screen.Left, screen.Top + bar, screen.Width, Math.Max(200, screen.Height - bar));
    }

    private void ShowWindowSwitcher()
    {
        if (_sessionBar?.IsMenuOpen == true)
        {
            _sessionBar.CloseMenu();
            return;
        }

        var windows = WindowFocus.OpenWindows(_launchedExePaths).ToList();
        foreach (var helper in WindowFocus.TitledProcessWindows(HelperProcessNames))
        {
            if (!windows.Any(window => window.Handle == helper.Handle))
            {
                windows.Add(helper);
            }
        }

        _sessionBar?.ShowWindows(windows, handle =>
        {
            if (handle == IntPtr.Zero)
            {
                _sessionBar.CloseMenu();
                ShowShell();
                return;
            }

            if (!_appWindows.Contains(handle))
            {
                _appWindows.Add(handle);
            }

            _appsOpen = true;
            PresentApp(handle);
        });
    }

    private void ShowShell()
    {
        if (!Visible)
        {
            Show();
        }

        CoverAllScreens();
        BringToFront();
        Activate();
        CenterTiles();
    }

    private void Block(string message, bool allowRetry)
    {
        _phase = UiPhase.Blocked;
        _allowRetry = allowRetry;
        _busy = false;
        SetTilesEnabled(false);
        _home.Visible = false;
        _status.Text = message;
        _retry.Visible = allowRetry;
        ShowShell();
    }

    private void SetTilesEnabled(bool enabled)
    {
        SetAppTile(_word, enabled, OfficeApps.Word(_config?.WordPath));
        SetAppTile(_excel, enabled, OfficeApps.Excel(_config?.ExcelPath));
        SetAppTile(_edge, enabled, EdgePath());
        SetAppTile(_chrome, enabled, _config?.ChromePath);
        SetAppTile(_palma, enabled, _config?.PalmaPath);
        SetAppTile(_arkSigner, enabled, ArkSignerApps.Resolve(_config?.ArkSignerPath));
        _printer.Enabled = enabled && _config is not null;
        _downloads.Enabled = enabled && _config is not null;
        _finish.Enabled = enabled && _config is not null;
    }

    private static void SetAppTile(KioskTile tile, bool sessionEnabled, string? path)
    {
        var missing = string.IsNullOrWhiteSpace(path) || !File.Exists(path);
        tile.Missing = missing;
        tile.Enabled = sessionEnabled && !missing;
    }

    private void CoverAllScreens()
    {
        var primary = Screen.PrimaryScreen?.Bounds ?? Screen.AllScreens[0].Bounds;
        if (WindowState != FormWindowState.Normal || Bounds != primary)
        {
            WindowState = FormWindowState.Normal;
            NativeMethods.SetWindowPos(Handle, new IntPtr(-1), primary.Left, primary.Top, primary.Width, primary.Height, 0x0010 | 0x0040);
            CenterTiles();
        }

        EnsureScreenCovers();
        _sessionBar?.KeepOnTop();
    }

    private void EnsureScreenCovers()
    {
        if (_screenCovers.Count > 0)
        {
            return;
        }

        foreach (var screen in Screen.AllScreens)
        {
            if (screen.Primary)
            {
                continue;
            }

            var cover = new Form
            {
                FormBorderStyle = FormBorderStyle.None,
                ShowInTaskbar = false,
                StartPosition = FormStartPosition.Manual,
                BackColor = BackColor,
                Bounds = screen.Bounds,
                TopMost = true
            };
            cover.Controls.Add(new Label
            {
                Text = "Bu ekran kullanılmıyor",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Segoe UI", 32F, FontStyle.Bold),
                ForeColor = Color.FromArgb(14, 53, 88),
                BackColor = BackColor
            });
            cover.Show(this);
            _screenCovers.Add(cover);
        }
    }

    private void CenterTiles()
    {
        if (_layingOut || !_home.IsHandleCreated || _documentTiles.Length == 0)
        {
            return;
        }

        _layingOut = true;
        try
        {
            LayoutHome();
        }
        finally
        {
            _layingOut = false;
        }
    }

    private void LayoutHome()
    {
        if (!_home.IsHandleCreated || _documentTiles.Length == 0)
        {
            return;
        }

        var width = _home.ClientSize.Width;
        var height = _home.ClientSize.Height;
        if (width < 200 || height < 200)
        {
            return;
        }

        (Label Title, Control[] Tiles)[] sections =
        [
            (_documentsTitle, _documentTiles),
            (_sitesTitle, _siteTiles),
            (_actionsTitle, _actionTiles)
        ];
        var contentWidth = Math.Max(240, width - 32);
        var measured = new List<(Label Title, Control[] Tiles, int Columns, int Rows, int CellWidth, int CellHeight)>();
        foreach (var section in sections)
        {
            var sample = section.Tiles[0];
            var cellWidth = sample.Width + sample.Margin.Horizontal;
            var cellHeight = sample.Height + sample.Margin.Vertical;
            var columns = Math.Max(1, contentWidth / cellWidth);
            var rows = (int)Math.Ceiling(section.Tiles.Length / (double)columns);
            measured.Add((section.Title, section.Tiles, columns, rows, cellWidth, cellHeight));
        }

        const int titleHeight = 26;
        const int gap = 8;
        var total = measured.Sum(block => titleHeight + (block.Rows * block.CellHeight)) + (gap * (measured.Count - 1));
        var scroll = total + 12 > height;
        _home.AutoScroll = scroll;
        var y = scroll ? 8 : Math.Max(8, (height - total) / 2);
        _home.SuspendLayout();
        foreach (var block in measured)
        {
            var across = Math.Min(block.Tiles.Length, block.Columns);
            var rowWidth = across * block.CellWidth;
            var left = Math.Max(8, (width - rowWidth) / 2);
            block.Title.SetBounds(left + block.Tiles[0].Margin.Left, y, Math.Max(160, rowWidth - 16), titleHeight);
            y += titleHeight;
            for (var index = 0; index < block.Tiles.Length; index++)
            {
                var tile = block.Tiles[index];
                var column = index % block.Columns;
                var row = index / block.Columns;
                tile.Location = new Point(
                    left + (column * block.CellWidth) + tile.Margin.Left,
                    y + (row * block.CellHeight) + tile.Margin.Top);
            }

            y += (block.Rows * block.CellHeight) + gap;
        }

        _home.AutoScrollMinSize = scroll ? new Size(0, y) : Size.Empty;
        _home.ResumeLayout();
    }

    private static Label GroupTitle(string text)
    {
        return new Label
        {
            Text = text,
            AutoSize = false,
            Font = new Font("Segoe UI", 13F, FontStyle.Bold),
            ForeColor = Color.FromArgb(14, 53, 88),
            BackColor = Color.FromArgb(238, 243, 246),
            TextAlign = ContentAlignment.BottomLeft
        };
    }

    private bool HasLaunchedApps()
    {
        var open = WindowFocus.OpenWindows(_launchedExePaths);
        _appWindows.Clear();
        foreach (var window in open)
        {
            _appWindows.Add(window.Handle);
        }

        foreach (var handle in WindowFocus.FindProcessWindows(HelperProcessNames, 60, 40))
        {
            if (!_appWindows.Contains(handle))
            {
                _appWindows.Add(handle);
            }
        }

        foreach (var handle in _openedAt.Keys.Where(handle => !_appWindows.Contains(handle)).ToArray())
        {
            _openedAt.Remove(handle);
        }

        return _appWindows.Count > 0;
    }

    private void FitOpenApps()
    {
        var screen = Screen.PrimaryScreen?.Bounds ?? Screen.AllScreens[0].Bounds;
        foreach (var processId in _launchedProcessIds.ToArray())
        {
            System.Diagnostics.Process? process = null;
            try
            {
                process = System.Diagnostics.Process.GetProcessById(processId);
            }
            catch (ArgumentException)
            {
                continue;
            }

            var handle = process.MainWindowHandle;
            if (handle == IntPtr.Zero)
            {
                continue;
            }

            NativeMethods.ShowWindow(handle, NativeMethods.SwMaximize);
            NativeMethods.SetWindowPos(handle, NativeMethods.HwndTop, screen.Left, screen.Top, screen.Width, screen.Height, 0x0040);
        }
    }

    private void LoadIcons()
    {
        if (_config is null)
        {
            return;
        }

        _word.Icon = AppIcons.Load(OfficeApps.Word(_config.WordPath));
        _excel.Icon = AppIcons.Load(OfficeApps.Excel(_config.ExcelPath));
        _edge.Icon = AppIcons.Load(EdgePath());
        _chrome.Icon = AppIcons.Load(_config.ChromePath);
        _palma.Icon = AppIcons.Load(_config.PalmaPath);
        var arkSigner = ArkSignerApps.Resolve(_config.ArkSignerPath);
        _arkSigner.Icon = AppIcons.Load(arkSigner);
        var arkVersion = ArkSignerApps.VersionLabel(arkSigner);
        var arkCount = ArkSignerApps.Count(_config.ArkSignerPath);
        _arkSigner.Notice = arkCount > 1 ? arkVersion + " · tek kurulum" : arkVersion;
        if (arkCount > 1)
        {
            _status.Text = "Birden fazla ArkSigner kurulu. Yalnız " + arkVersion + " açılır.";
        }
        _downloads.Icon = AppIcons.Stock(3);
        _printer.SetIcon(AppIcons.Stock(16));
    }

    private void RefreshSmartCard()
    {
        var generation = ++_smartCardGeneration;
        Task.Run(() =>
        {
            IReadOnlyList<string> readers;
            try
            {
                readers = SmartCardWatch.PresentReaders();
            }
            catch (Exception)
            {
                readers = [];
            }

            if (IsDisposed || generation != _smartCardGeneration)
            {
                return;
            }

            BeginInvoke(() =>
            {
                if (readers.Count == 0)
                {
                    _smartCardHome.Text = "E-imza takılı değil. USB ile dosya alışverişi kapalı.";
                    _smartCardHome.ForeColor = Color.FromArgb(90, 104, 118);
                }
                else
                {
                    _smartCardHome.Text = "E-imza izinli: " + string.Join(", ", readers) + ". USB ile dosya alışverişi kapalı.";
                    _smartCardHome.ForeColor = Color.FromArgb(24, 130, 72);
                }

                _sessionBar?.SetSmartCard(readers);
            });
        });
    }

    private async Task RefreshInternetAsync()
    {
        if (_checkingInternet)
        {
            return;
        }

        _checkingInternet = true;
        try
        {
            _hasInternet = await InternetStatus.IsAvailableAsync();
            _sessionBar?.SetInternet(_hasInternet);
            if (_phase == UiPhase.Ready)
            {
                SetTilesEnabled(true);
            }
        }
        finally
        {
            _checkingInternet = false;
        }
    }

    private async Task<bool> BlockedWithoutInternetAsync(string path, string? argument)
    {
        if (!BrowserDownloads.IsBrowser(path))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(argument) && File.Exists(argument))
        {
            return false;
        }

        if (_config is not null
            && !string.IsNullOrWhiteSpace(argument)
            && string.Equals(argument, _config.InternetConnectUrl, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (IsArkSignerPage(argument))
        {
            return false;
        }

        if (!_hasInternet)
        {
            _hasInternet = await InternetStatus.IsAvailableAsync();
            _sessionBar?.SetInternet(_hasInternet);
            if (_phase == UiPhase.Ready)
            {
                SetTilesEnabled(true);
            }
        }

        if (_hasInternet)
        {
            return false;
        }

        _suspendIdle = true;
        using (var notice = new InternetRequiredForm())
        {
            ShowModal(notice);
        }

        _suspendIdle = false;
        _status.Text = "İnternet yok. Önce İnternet Giriş düğmesini kullanın.";
        return true;
    }

    private async Task RestartPrinterAsync()
    {
        if (_config is null || _busy || _phase != UiPhase.Ready)
        {
            return;
        }

        if (!_config.IsCurrentKioskUser())
        {
            _status.Text = "Yazıcı servisi bu önizlemede yenilenemez. Kiosk hesabında düğme, Yazdırma Biriktiricisini yeniden başlatır.";
            return;
        }

        _busy = true;
        SetTilesEnabled(false);
        var reply = await BrokerClient.SendAsync(_config, "RESTARTSPOOLER", CancellationToken.None);
        _busy = false;
        _status.Text = reply.Message;
        SetTilesEnabled(true);
    }

    private void ExitKiosk()
    {
        if (_config is null || _busy)
        {
            return;
        }

        try
        {
            ExitKioskCore();
        }
        catch (Exception ex)
        {
            _status.Text = ex.Message;
        }
    }

    private void ExitKioskCore()
    {
        if (_config is null)
        {
            return;
        }

        using var dialog = new ExitPasswordForm();
        if (ShowModal(dialog) != DialogResult.OK)
        {
            return;
        }

        if (!ExitPassword.Matches(dialog.Password, _config.ExitPasswordHash))
        {
            _status.Text = "Parola hatalı. Kiosk modu açık kaldı.";
            return;
        }

        var released = BrokerClient.SendAsync(_config, "RELEASE\t" + dialog.Password, CancellationToken.None).GetAwaiter().GetResult();
        if (!released.Ready)
        {
            KioskLog.Warning("Ctrl+Alt+Del ekranı serbest bırakılamadı. " + released.Message);
        }

        _authorizedExit = true;
        KioskWatchdog.RequestDesktop();
        TaskbarGuard.Restore();
        Close();
    }

    private DialogResult ShowModal(Form dialog)
    {
        _modalDepth++;
        try
        {
            dialog.TopMost = true;
            return dialog.ShowDialog(this);
        }
        finally
        {
            _modalDepth--;
        }
    }

    private KioskTile Tile(string caption, string fallback, Func<Task> handler)
    {
        var tile = new KioskTile(caption, fallback);
        tile.Click += async (_, _) =>
        {
            try
            {
                await handler();
            }
            catch (Exception ex)
            {
                _status.Text = ex.Message;
            }
        };
        return tile;
    }

    private KioskTile Tile(string caption, string fallback, Action handler)
    {
        return Tile(caption, fallback, () =>
        {
            handler();
            return Task.CompletedTask;
        });
    }

    private bool Confirm(string message)
    {
        return MessageBox.Show(this, message, "Shared PC Kiosk", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.OK;
    }

    private enum UiPhase
    {
        Starting,
        Ready,
        Busy,
        Blocked
    }
}
