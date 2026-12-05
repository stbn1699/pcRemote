using System.ComponentModel;
using System.IO;
using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PcRemote.Desktop.Network;
using PcRemote.Desktop.Remote;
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
        var url = $"http://{_current.Ip}:{App.Settings.Port}/#t={App.Settings.PairingToken}&n={Uri.EscapeDataString(Environment.MachineName)}";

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

    private void UpdateStatus(int count)
    {
        StatusText.Text = count switch
        {
            0 => "En attente d'un téléphone",
            1 => "1 téléphone connecté",
            _ => $"{count} téléphones connectés",
        };
        StatusDot.Fill = (Brush)FindResource(count > 0 ? "Online" : "Muted");
    }

    // ---- Menu et barre de titre ----

    private void Menu_Click(object sender, RoutedEventArgs e)
    {
        var menu = MenuButton.ContextMenu!;
        menu.PlacementTarget = MenuButton;
        menu.IsOpen = true;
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
