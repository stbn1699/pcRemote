using System.ComponentModel;
using System.IO;
using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PcRemote.Desktop.Apps;
using PcRemote.Desktop.Network;
using PcRemote.Desktop.Remote;
using PcRemote.Desktop.Updates;
using QRCoder;

namespace PcRemote.Desktop;

public partial class MainWindow : Window
{
    private static App App => (App)Application.Current;

    private IReadOnlyList<LocalAddress> _addresses = [];
    private LocalAddress? _current;

    public MainWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => StyleNativeWindow();
        LoadAddresses();
        UpdateStatus(App.Hub.ClientCount);
        App.Hub.ClientsChanged += count => Dispatcher.BeginInvoke(() => UpdateStatus(count));

        VersionItem.Header = $"Version {Updater.DisplayVersion}";
        Title = Edition.Name;
        if (Edition.IsDev)
        {
            DevBadge.Visibility = Visibility.Visible;
            StartupItem.Visibility = Visibility.Collapsed; // seule la version officielle se lance avec Windows
        }
        StartupItem.IsChecked = App.Settings.StartWithWindows;
        ShowUpdate(App.AvailableUpdate);
        App.UpdateChecked += release => Dispatcher.BeginInvoke(() => ShowUpdate(release));
    }

    // ---- Mises à jour ----

    private bool _installing;

    private void ShowUpdate(ReleaseInfo? release)
    {
        if (_installing) return;
        UpdateBanner.Visibility = release is null ? Visibility.Collapsed : Visibility.Visible;
        if (release is null) return;
        UpdateTitle.Text = $"Version {release.Version} disponible";
        UpdateDetail.Text = $"Tu as la version {Updater.CurrentVersion}";
        UpdateButton.IsEnabled = true;
    }

    private async void Update_Click(object sender, RoutedEventArgs e)
    {
        if (App.AvailableUpdate is not { } release) return;
        _installing = true;
        UpdateButton.IsEnabled = false;
        UpdateDetail.Text = "Téléchargement…";
        try
        {
            var progress = new Progress<double>(p => UpdateDetail.Text = $"Téléchargement… {p:P0}");
            await Updater.InstallAsync(release, progress);
            UpdateDetail.Text = "Redémarrage…";
            App.Quit(); // la nouvelle version vient d'être lancée
        }
        catch (Exception ex)
        {
            _installing = false;
            ShowUpdate(release);
            var answer = MessageBox.Show(this,
                $"La mise à jour automatique n'a pas fonctionné :\n{ex.Message}\n\nOuvrir la page de téléchargement pour la faire à la main ?",
                "Mise à jour", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (answer == MessageBoxResult.Yes) Updater.OpenReleasePage(release);
        }
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        if (Updater.IsDevBuild)
        {
            MessageBox.Show(this, "Build de développement : les mises à jour automatiques sont désactivées.", "Mise à jour",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var release = await App.CheckForUpdatesAsync(notify: false);
        if (release is null)
            MessageBox.Show(this, $"PC Remote est à jour (version {Updater.CurrentVersion}).", "Mise à jour",
                MessageBoxButton.OK, MessageBoxImage.Information);
    }

    // ---- Adresse du PC et QR code ----

    private void LoadAddresses()
    {
        _addresses = LocalAddresses.Get();
        _current = _addresses.FirstOrDefault(a => a.Ip == App.Settings.PreferredAddress) ?? _addresses.FirstOrDefault();
        RefreshAddress();
    }

    private void RefreshAddress()
    {
        AddressText.Text = _current is null ? "Aucune connexion réseau" : $"{_current.Ip}  ·  {_current.AdapterName}";
        RefreshQr();
    }

    /// <summary>
    /// Le QR code est une adresse web : l'app Android en lit l'adresse et la clé,
    /// et un téléphone sans l'app peut quand même l'ouvrir dans son navigateur.
    /// </summary>
    private void RefreshQr()
    {
        if (_current is null) { QrImage.Source = null; return; }
        var url = $"http://{_current.Ip}:{App.Settings.Port}/#t={App.Settings.PairingToken}&n={Uri.EscapeDataString(Edition.IsDev ? $"{Environment.MachineName} (dev)" : Environment.MachineName)}";

        using var data = new QRCodeGenerator().CreateQrCode(url, QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(data).GetGraphic(20, [0x0F, 0x11, 0x15], [0xFF, 0xFF, 0xFF], drawQuietZones: false);

        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = new MemoryStream(png);
        image.EndInit();
        image.Freeze();
        QrImage.Source = image;
    }

    private void Address_Click(object sender, RoutedEventArgs e)
    {
        AddressMenu.Items.Clear();
        foreach (var address in _addresses)
        {
            var item = new MenuItem { Header = $"{address.Ip}   {address.AdapterName}", IsChecked = address == _current };
            item.Click += (_, _) =>
            {
                _current = address;
                App.Settings.PreferredAddress = address.Ip;
                App.Settings.Save();
                RefreshAddress();
            };
            AddressMenu.Items.Add(item);
        }
        AddressMenu.PlacementTarget = AddressButton;
        AddressMenu.IsOpen = _addresses.Count > 0;
    }

    // ---- État ----

    private int _clientCount;
    private bool _showQr; // QR code réaffiché pour associer un autre téléphone

    private void UpdateStatus(int count)
    {
        _clientCount = count;
        if (count == 0) _showQr = false;
        UpdateHome();
        StatusText.Text = count switch
        {
            0 => "En attente d'un téléphone",
            1 => "1 téléphone connecté",
            _ => $"{count} téléphones connectés",
        };
        StatusDot.Fill = (Brush)FindResource(count > 0 ? "Online" : "Muted");
    }

    /// <summary>Accueil : le QR code tant qu'aucun téléphone n'est connecté, sinon l'état et les applications du téléphone.</summary>
    private void UpdateHome()
    {
        var connected = _clientCount > 0;
        ConnectedPanel.Visibility = connected ? Visibility.Visible : Visibility.Collapsed;
        PairPanel.Visibility = !connected || _showQr ? Visibility.Visible : Visibility.Collapsed;
        ShowQrButton.Visibility = connected && !_showQr ? Visibility.Visible : Visibility.Collapsed;
        HideQrButton.Visibility = connected && _showQr ? Visibility.Visible : Visibility.Collapsed;
        StatusCard.Visibility = connected ? Visibility.Collapsed : Visibility.Visible;
        ConnectedTitle.Text = _clientCount > 1 ? $"{_clientCount} téléphones connectés" : "Téléphone connecté";

        if (connected) PairPanel.Margin = new Thickness(0, 0, 0, 24);
        else PairPanel.Margin = new Thickness(0);
        VisibleAppsIcons.Children.Clear();
        foreach (var info in AppCatalog.All.Where(a => !App.Settings.IsAppHidden(a.App.Id) && a.Installed))
        {
            var icon = AppIcon(info, 30);
            icon.Margin = new Thickness(0, 0, 8, 0);
            icon.ToolTip = info.App.Name;
            VisibleAppsIcons.Children.Add(icon);
        }
        NoVisibleApps.Visibility = VisibleAppsIcons.Children.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowQr_Click(object sender, RoutedEventArgs e) { _showQr = true; UpdateHome(); }
    private void HideQr_Click(object sender, RoutedEventArgs e) { _showQr = false; UpdateHome(); }
    private void ManageApps_Click(object sender, RoutedEventArgs e) => AppsTab.IsChecked = true;

    // ---- Onglets ----

    private void Tab_Checked(object sender, RoutedEventArgs e)
    {
        if (HomePage is null) return; // pendant InitializeComponent
        HomePage.Visibility = HomeTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        AppsPage.Visibility = AppsTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        AppPage.Visibility = Visibility.Collapsed;
        if (AppsTab.IsChecked == true) BuildAppsList();
        else UpdateHome();
    }

    // ---- Applications ----

    private AppInfo? _openApp;
    private bool _loadingApp;

    /// <summary>Une ligne par application : icône, nom, description, interrupteur « sur le téléphone » ; cliquer ouvre ses réglages.</summary>
    private void BuildAppsList()
    {
        AppsList.Children.Clear();
        foreach (var info in AppCatalog.All)
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var icon = AppIcon(info, 40);
            icon.VerticalAlignment = VerticalAlignment.Center;
            grid.Children.Add(icon);

            var installed = info.Installed;
            var text = new StackPanel { Margin = new Thickness(12, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            var name = new StackPanel { Orientation = Orientation.Horizontal };
            name.Children.Add(new TextBlock { Text = info.App.Name, FontSize = 14, FontWeight = FontWeights.SemiBold });
            if (!installed)
                name.Children.Add(new Border
                {
                    Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(7, 1, 7, 2), CornerRadius = new CornerRadius(8),
                    VerticalAlignment = VerticalAlignment.Center, BorderBrush = (Brush)FindResource("Line"), BorderThickness = new Thickness(1),
                    Child = new TextBlock { Text = "Pas installé sur ce PC", FontSize = 11, Foreground = (Brush)FindResource("Muted") },
                });
            text.Children.Add(name);
            text.Children.Add(new TextBlock
            {
                Text = info.Description, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0),
                Foreground = (Brush)FindResource("Muted"),
            });
            Grid.SetColumn(text, 1);
            grid.Children.Add(text);

            if (installed)
            {
                var toggle = new CheckBox
                {
                    Style = (Style)FindResource("Switch"), IsChecked = !App.Settings.IsAppHidden(info.App.Id),
                    VerticalAlignment = VerticalAlignment.Center, ToolTip = "Afficher sur le téléphone",
                };
                RoutedEventHandler changed = (_, _) => { App.SetAppVisible(info.App.Id, toggle.IsChecked == true); UpdateHome(); };
                toggle.Checked += changed;
                toggle.Unchecked += changed;
                Grid.SetColumn(toggle, 2);
                grid.Children.Add(toggle);
            }
            else
            {
                // Pas d'interrupteur : l'appli ne peut pas apparaître sur le téléphone tant qu'elle n'est pas installée.
                var install = new Button
                {
                    Style = (Style)FindResource("AccentButton"), Content = "Installer", VerticalAlignment = VerticalAlignment.Center,
                    ToolTip = info.InstallUrl,
                };
                install.Click += (_, e) => { OpenInstallPage(info); e.Handled = true; };
                Grid.SetColumn(install, 2);
                grid.Children.Add(install);
            }

            var chevron = new TextBlock
            {
                FontFamily = (FontFamily)FindResource("Icons"), FontSize = 11, Text = "\uE76C", Margin = new Thickness(12, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center, Foreground = (Brush)FindResource("Muted"),
            };
            Grid.SetColumn(chevron, 3);
            grid.Children.Add(chevron);

            var row = new Button { Style = (Style)FindResource("RowButton"), Content = grid, Margin = new Thickness(0, 0, 0, 10) };
            row.Click += (_, _) => OpenApp(info);
            AppsList.Children.Add(row);
        }
    }

    private void OpenApp(AppInfo info)
    {
        _openApp = info;
        AppsPage.Visibility = Visibility.Collapsed;
        AppPage.Visibility = Visibility.Visible;
        AppPageIcon.Content = AppIcon(info, 56);
        AppPageName.Text = info.App.Name;
        AppPageDescription.Text = info.Description;
        ShowAppInstallState();

        YouTubeSettings.Visibility = info.App == YouTubeRemote.App ? Visibility.Visible : Visibility.Collapsed;
        KeySettings.Visibility = info.Key is null ? Visibility.Collapsed : Visibility.Visible;
        if (info.Key is not null) LoadKey(info);
    }

    /// <summary>Carte « Afficher sur le téléphone » : l'interrupteur si l'appli est installée, sinon le bouton « Installer ».</summary>
    private void ShowAppInstallState()
    {
        if (_openApp is not { } info) return;
        var installed = info.Installed;
        _loadingApp = true;
        AppPageVisible.IsChecked = installed && !App.Settings.IsAppHidden(info.App.Id);
        _loadingApp = false;
        AppPageVisible.Visibility = installed ? Visibility.Visible : Visibility.Collapsed;
        AppPageInstall.Visibility = installed ? Visibility.Collapsed : Visibility.Visible;
        AppPageVisibleTitle.Text = installed ? "Afficher sur le téléphone" : $"{info.App.Name} n'est pas installé sur ce PC";
        AppPageVisibleDetail.Text = installed
            ? "Tuile dans la zone « Applications » de l'accueil"
            : "Installe-le pour pouvoir l'afficher sur le téléphone.";
    }

    private void AppPageInstall_Click(object sender, RoutedEventArgs e)
    {
        if (_openApp is not null) OpenInstallPage(_openApp);
    }

    private static void OpenInstallPage(AppInfo info)
    {
        if (info.InstallUrl is null) return;
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(info.InstallUrl) { UseShellExecute = true });
    }

    private void BackToApps_Click(object sender, RoutedEventArgs e)
    {
        AppPage.Visibility = Visibility.Collapsed;
        AppsPage.Visibility = Visibility.Visible;
        BuildAppsList();
    }

    private void AppPageVisible_Click(object sender, RoutedEventArgs e)
    {
        if (_openApp is null || _loadingApp) return;
        App.SetAppVisible(_openApp.App.Id, AppPageVisible.IsChecked == true);
        UpdateHome();
    }

    /// <summary>Icône carrée arrondie d'une application (même dessin que sa tuile sur le téléphone).</summary>
    private static Border AppIcon(AppInfo info, double size)
    {
        var path = new System.Windows.Shapes.Path { Data = Geometry.Parse(info.IconPath), Fill = Brushes.White };
        var canvas = new Canvas { Width = 100, Height = 100, Children = { path } };
        return new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size * 0.24),
            Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(info.IconBackground)),
            BorderBrush = (Brush)Application.Current.FindResource("Line"), BorderThickness = new Thickness(1),
            Child = new Viewbox { Child = canvas },
        };
    }

    // ---- Clé d'API pour la recherche (TIDAL, Spotify...) ----

    private bool _loadingKey;

    private void LoadKey(AppInfo info)
    {
        var key = info.Key!;
        KeyHelpBefore.Text = key.Help;
        KeyLink.NavigateUri = new Uri(key.DeveloperUrl);
        KeyLinkText.Text = new Uri(key.DeveloperUrl).Host;
        KeyHelpAfter.Text = key.HelpAfter;

        var saved = App.Settings.GetKey(info.App.Id);
        _loadingKey = true;
        KeyClientId.Text = saved?.ClientId ?? "";
        KeyClientSecret.Password = saved?.ClientSecret ?? "";
        _loadingKey = false;
        KeySaveButton.IsEnabled = false;
        if (string.IsNullOrEmpty(saved?.ClientId) || string.IsNullOrEmpty(saved?.ClientSecret))
            SetKeyStatus(null, "Aucune clé : la recherche est désactivée");
        else
            SetKeyStatus(null, "Clé enregistrée");
    }

    private void Key_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingKey) return;
        KeySaveButton.IsEnabled = true;
        SetKeyStatus(null, "Modifications non enregistrées");
    }

    private async void KeySave_Click(object sender, RoutedEventArgs e)
    {
        if (_openApp is not { Key: { } key } info) return;
        var id = KeyClientId.Text.Trim();
        var secret = KeyClientSecret.Password.Trim();
        App.Settings.SetKey(info.App.Id, id, secret);
        App.Settings.Save();
        key.Credentials.Forget();
        KeySaveButton.IsEnabled = false;

        if (id.Length == 0 || secret.Length == 0)
        {
            SetKeyStatus(null, id.Length == 0 && secret.Length == 0 ? "Clé retirée : la recherche est désactivée" : "Il manque le Client ID ou le Client Secret");
            return;
        }

        // On vérifie la clé tout de suite auprès du service.
        SetKeyStatus(null, "Vérification de la clé…");
        var service = info.App.Name;
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await key.Credentials.TestAsync(id, secret, cts.Token);
            if (_openApp == info) SetKeyStatus(true, "Clé valide : la recherche est prête");
        }
        catch (SearchUnavailableException)
        {
            if (_openApp == info) SetKeyStatus(false, $"Clé refusée par {service} : vérifie le Client ID et le Client Secret");
        }
        catch (Exception)
        {
            if (_openApp == info) SetKeyStatus(false, $"Impossible de joindre {service} pour vérifier la clé (connexion Internet ?)");
        }
    }

    /// <param name="ok">true : coche verte ; false : erreur ; null : simple information.</param>
    private void SetKeyStatus(bool? ok, string text)
    {
        KeyStatus.Text = text;
        KeyIcon.Text = ok switch { true => "\uE73E", false => "\uE783", null => "" };
        KeyIcon.Visibility = ok is null ? Visibility.Collapsed : Visibility.Visible;
        var brush = ok switch { true => (Brush)FindResource("Online"), false => new SolidColorBrush(Color.FromRgb(0xE5, 0x48, 0x4D)), null => (Brush)FindResource("Muted") };
        KeyIcon.Foreground = brush;
        KeyStatus.Foreground = brush;
    }

    private void Link_RequestNavigate(object sender, System.Windows.Navigation.RequestNavigateEventArgs e)
    {
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        e.Handled = true;
    }

    // ---- Menu et barre de titre ----

    private void Menu_Click(object sender, RoutedEventArgs e)
    {
        var menu = MenuButton.ContextMenu!;
        menu.PlacementTarget = MenuButton;
        menu.IsOpen = true;
    }

    private void Startup_Click(object sender, RoutedEventArgs e)
    {
        try { App.SetStartWithWindows(StartupItem.IsChecked); }
        catch (Exception ex)
        {
            StartupItem.IsChecked = App.Settings.StartWithWindows;
            MessageBox.Show(this, $"Impossible de modifier le lancement au démarrage.\n\n{ex.Message}", Edition.Name,
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async void ResetPairing_Click(object sender, RoutedEventArgs e)
    {
        var answer = MessageBox.Show(this,
            "Un nouveau code va être créé. Les téléphones déjà associés seront déconnectés et devront scanner le nouveau QR code.\n\nContinuer ?",
            "Nouveau code d'association", MessageBoxButton.OKCancel, MessageBoxImage.Question);
        if (answer != MessageBoxResult.OK) return;

        App.Settings.ResetToken();
        RefreshQr();
        await App.Hub.DisconnectAllAsync((WebSocketCloseStatus)RemoteServer.UnpairedCloseCode, "unpaired");
    }

    private void Quit_Click(object sender, RoutedEventArgs e) => App.Quit();
    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        // Les adresses du PC peuvent changer (câble débranché, VPN...) : on les relit à chaque affichage.
        if (!_addresses.Select(a => a.Ip).SequenceEqual(LocalAddresses.Get().Select(a => a.Ip))) LoadAddresses();
        // Une appli a pu être installée entre-temps (bouton « Installer ») : on relit son état.
        if (AppsPage.Visibility == Visibility.Visible) BuildAppsList();
        if (AppPage.Visibility == Visibility.Visible) ShowAppInstallState();
        if (HomePage.Visibility == Visibility.Visible) UpdateHome();
    }

    /// <summary>Fermer la fenêtre ne coupe pas la télécommande : l'app reste près de l'horloge.</summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        e.Cancel = true;
        App.HideToTray();
    }

    // Bordure sombre et coins arrondis de Windows 11
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private void StyleNativeWindow()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        int dark = 1, round = 2;
        DwmSetWindowAttribute(hwnd, 20, ref dark, sizeof(int));  // DWMWA_USE_IMMERSIVE_DARK_MODE
        DwmSetWindowAttribute(hwnd, 33, ref round, sizeof(int)); // DWMWA_WINDOW_CORNER_PREFERENCE = arrondi
    }
}
