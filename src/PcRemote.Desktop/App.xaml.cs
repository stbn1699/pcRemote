using System.IO;
using System.Windows;
using PcRemote.Desktop.Remote;
using PcRemote.Desktop.Settings;
using PcRemote.Desktop.Updates;
using WinForms = System.Windows.Forms;

namespace PcRemote.Desktop;

public partial class App : Application
{
    private const string InstanceName = "PcRemote.Desktop.SingleInstance";

    private Mutex? _singleInstance;
    private EventWaitHandle? _showSignal;
    private WinForms.NotifyIcon? _tray;
    private RemoteServer? _server;
    private MainWindow? _window;
    private VolumeOsd? _osd;
    private WindowSwitcher.WindowPicker? _windowPicker;
    private bool _trayHintShown;

    public AppSettings Settings { get; private set; } = null!;
    public RemoteHub Hub { get; } = new();

    /// <summary>Nouvelle version disponible sur GitHub (null si à jour).</summary>
    public ReleaseInfo? AvailableUpdate { get; private set; }
    public event Action<ReleaseInfo?>? UpdateChecked;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Une seule instance : si l'app tourne déjà, on lui demande juste d'afficher sa fenêtre.
        _singleInstance = new Mutex(true, InstanceName, out var isFirst);
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceName + ".Show", out _);

        // Juste après une mise à jour : l'ancienne version est en train de se fermer, on attend qu'elle libère la place.
        if (!isFirst && e.Args.Contains(Updater.AfterUpdateArgument))
        {
            try { isFirst = _singleInstance.WaitOne(TimeSpan.FromSeconds(15)); }
            catch (AbandonedMutexException) { isFirst = true; }
        }
        if (!isFirst)
        {
            _showSignal.Set();
            Shutdown();
            return;
        }
        ThreadPool.RegisterWaitForSingleObject(_showSignal, (_, _) => Dispatcher.Invoke(ShowWindow), null, -1, false);

        Updater.CleanUp();
        Settings = AppSettings.Load();

        try
        {
            _server = new RemoteServer(Settings, Hub);
            await _server.StartAsync();
        }
        catch (IOException ex)
        {
            MessageBox.Show($"Impossible de démarrer PC Remote sur le port {Settings.Port}.\n\n{ex.Message}",
                "PC Remote", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown();
            return;
        }

        CreateTray();

        // Sélecteur de fenêtre piloté par la croix du téléphone.
        _windowPicker = new WindowSwitcher.WindowPicker(Hub, Dispatcher);

        // Trackpad : le téléphone pilote la souris.
        _ = new Input.Trackpad(Hub);

        // Télécommandes des applications (zone « Applications » de l'accueil).
        var youtube = new Apps.YouTubeRemote(Hub);
        youtube.ActionDone += action => Dispatcher.BeginInvoke(() => (_osd ??= new VolumeOsd()).ShowAction(action));

        // Jauge à l'écran quand le volume change depuis le téléphone.
        Hub.VolumeChangedByRemote += volume => Dispatcher.BeginInvoke(() => (_osd ??= new VolumeOsd()).ShowVolume(volume));

        _window = new MainWindow();
        _window.Show();

        _ = WatchUpdatesAsync();
    }

    /// <summary>Cherche une nouvelle version au lancement, puis toutes les 6 heures.</summary>
    private async Task WatchUpdatesAsync()
    {
        while (true)
        {
            await CheckForUpdatesAsync(notify: true);
            await Task.Delay(TimeSpan.FromHours(6));
        }
    }

    public async Task<ReleaseInfo?> CheckForUpdatesAsync(bool notify)
    {
        var release = await Updater.CheckAsync();
        var isNew = release is not null && release.Version != AvailableUpdate?.Version;
        AvailableUpdate = release;
        UpdateChecked?.Invoke(release);

        // Fenêtre cachée : on prévient par une bulle près de l'horloge (une fois par version).
        if (notify && isNew && _window is { IsVisible: false } && _tray is not null)
            _tray.ShowBalloonTip(5000, $"PC Remote {release!.Version} est disponible",
                "Ouvre PC Remote pour faire la mise à jour.", WinForms.ToolTipIcon.Info);
        return release;
    }

    private void CreateTray()
    {
        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add("Ouvrir PC Remote", null, (_, _) => ShowWindow());
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add("Quitter", null, (_, _) => Quit());

        _tray = new WinForms.NotifyIcon
        {
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!),
            Text = "PC Remote",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _tray.MouseClick += (_, e) => { if (e.Button == WinForms.MouseButtons.Left) ShowWindow(); };
        _tray.BalloonTipClicked += (_, _) => ShowWindow();
    }

    public void ShowWindow()
    {
        _window ??= new MainWindow();
        _window.Show();
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
    }

    /// <summary>Appelé quand on ferme la fenêtre : la télécommande continue de fonctionner en arrière-plan.</summary>
    public void HideToTray()
    {
        _window?.Hide();
        if (!_trayHintShown && _tray is not null)
        {
            _trayHintShown = true;
            _tray.ShowBalloonTip(3000, "PC Remote continue en arrière-plan",
                "La télécommande reste active. Clic droit sur l'icône près de l'horloge pour quitter.", WinForms.ToolTipIcon.Info);
        }
    }

    public async void Quit()
    {
        if (_tray is not null) { _tray.Visible = false; _tray.Dispose(); }
        if (_server is not null) await _server.DisposeAsync();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        _singleInstance?.Dispose();
        base.OnExit(e);
    }
}
