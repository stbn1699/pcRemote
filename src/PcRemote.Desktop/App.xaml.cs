using System.IO;
using System.Windows;
using PcRemote.Desktop.Remote;
using PcRemote.Desktop.Settings;
using PcRemote.Desktop.Updates;
using WinForms = System.Windows.Forms;

namespace PcRemote.Desktop;

public partial class App : Application
{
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
        // La version de dev a son propre verrou : elle tourne à côté de la version officielle.
        _singleInstance = new Mutex(true, Edition.InstanceName, out var isFirst);
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, Edition.InstanceName + ".Show", out _);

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
        // Sur le téléphone : les applications installées sur le PC, sauf celles qu'on a masquées.
        Screens.IsVisible = app => !Settings.IsAppHidden(app.Id) && Apps.AppCatalog.Find(app.Id)?.Installed != false;
        _ = Hub.ShowScreenAsync(Screens.Home()); // accueil du téléphone avec les applications choisies

        // Seule la version officielle se lance avec Windows : la version de dev ne touche jamais à ce réglage.
        if (!Edition.IsDev)
            try { StartupRegistration.Apply(Settings.StartWithWindows); } catch { /* registre inaccessible : tant pis */ }

        try
        {
            _server = new RemoteServer(Settings, Hub);
            await _server.StartAsync();
        }
        catch (IOException ex)
        {
            MessageBox.Show($"Impossible de démarrer {Edition.Name} sur le port {Settings.Port}.\n\n{ex.Message}",
                Edition.Name, MessageBoxButton.OK, MessageBoxImage.Error);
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
        foreach (var info in Apps.AppCatalog.All)
            if (info.Key is { } key)
            {
                var id = info.App.Id;
                key.Credentials.Read = () => Settings.GetKey(id) is { } k ? (k.ClientId, k.ClientSecret) : (null, null);
            }
        foreach (var music in new Apps.MusicRemote[] { new Apps.TidalRemote(Hub), new Apps.SpotifyRemote(Hub), new Apps.DeezerRemote(Hub) })
            music.ActionDone += action => Dispatcher.BeginInvoke(() => (_osd ??= new VolumeOsd()).ShowAction(action));
        _ = new Apps.Vlc.VlcRemote(Hub, Settings);

        // Jauge à l'écran quand le volume change depuis le téléphone.
        Hub.VolumeChangedByRemote += volume => Dispatcher.BeginInvoke(() => (_osd ??= new VolumeOsd()).ShowVolume(volume));

        // Lancé avec Windows : on reste discret, près de l'horloge.
        if (!e.Args.Contains(StartupRegistration.StartupArgument))
        {
            _window = new MainWindow();
            _window.Show();
        }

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

    /// <summary>Active ou coupe le lancement avec Windows (version officielle).</summary>
    public void SetStartWithWindows(bool enabled)
    {
        StartupRegistration.Apply(enabled);
        Settings.StartWithWindows = enabled;
        Settings.Save();
    }

    public async Task<ReleaseInfo?> CheckForUpdatesAsync(bool notify)
    {
        var release = await Updater.CheckAsync();
        var isNew = release is not null && release.Version != AvailableUpdate?.Version;
        AvailableUpdate = release;
        UpdateChecked?.Invoke(release);

        // Fenêtre cachée : on prévient par une bulle près de l'horloge (une fois par version).
        if (notify && isNew && _window is not { IsVisible: true } && _tray is not null)
            _tray.ShowBalloonTip(5000, $"{Edition.Name} {release!.Version} est disponible",
                "Ouvre PC Remote pour faire la mise à jour.", WinForms.ToolTipIcon.Info);
        return release;
    }

    private void CreateTray()
    {
        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add($"Ouvrir {Edition.Name}", null, (_, _) => ShowWindow());
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add("Quitter", null, (_, _) => Quit());

        _tray = new WinForms.NotifyIcon
        {
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!),
            Text = Edition.Name,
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
    /// <summary>Affiche ou masque une application sur le téléphone, qui se met à jour aussitôt.</summary>
    public void SetAppVisible(string id, bool visible)
    {
        Settings.HiddenApps.Remove(id);
        if (!visible) Settings.HiddenApps.Add(id);
        Settings.Save();
        // L'accueil change ; un téléphone qui affiche l'application masquée revient à l'accueil.
        if (Hub.CurrentScreenId == "home" || (!visible && Hub.CurrentScreenId == id)) _ = Hub.ShowScreenAsync(Screens.Home());
    }

    public void HideToTray()
    {
        _window?.Hide();
        if (!_trayHintShown && _tray is not null)
        {
            _trayHintShown = true;
            _tray.ShowBalloonTip(3000, $"{Edition.Name} continue en arrière-plan",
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
