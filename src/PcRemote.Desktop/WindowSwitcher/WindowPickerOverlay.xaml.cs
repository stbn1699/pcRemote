using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace PcRemote.Desktop.WindowSwitcher;

/// <summary>
/// Grille plein écran des fenêtres ouvertes, avec un aperçu en direct de chacune.
/// La sélection se déplace avec la croix du téléphone (ou les flèches du clavier).
/// </summary>
public partial class WindowPickerOverlay : Window
{
    private const double CardGap = 28, TitleHeight = 40, CardPadding = 10;

    private readonly List<OpenWindow> _windows;
    private readonly List<Card> _cards = [];
    private int _selected;
    private int _columns = 1;

    /// <summary>Validation (OK / Entrée) ou fermeture (Annuler / Échap) depuis le clavier du PC.</summary>
    public event Action? Confirmed;
    public event Action? Cancelled;

    public OpenWindow? Selected => _windows.Count == 0 ? null : _windows[_selected];

    public WindowPickerOverlay(List<OpenWindow> windows)
    {
        InitializeComponent();
        FlowDirection = L.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        _windows = windows;

        // Sur tout l'écran principal
        Left = 0;
        Top = 0;
        Width = SystemParameters.PrimaryScreenWidth;
        Height = SystemParameters.PrimaryScreenHeight;
        Backdrop.Source = CaptureScreen();

        Loaded += (_, _) => { BuildCards(); FadeIn(); };
        LayoutUpdated += (_, _) => UpdateThumbnails();
        Closed += (_, _) => { foreach (var card in _cards) card.Dispose(); };
        KeyDown += OnKeyDown;
    }

    /// <summary>Déplace la sélection : dx = gauche/droite, dy = haut/bas.</summary>
    public void Move(int dx, int dy)
    {
        if (_windows.Count == 0) return;
        var target = _selected + dx + dy * _columns;
        if (dx != 0 && (target < 0 || target >= _windows.Count)) return;
        if (dy != 0)
        {
            if (target < 0) return;
            if (target >= _windows.Count)
            {
                // Dernière ligne incomplète : on va sur la dernière carte si on descend d'une ligne.
                if (_selected / _columns == (_windows.Count - 1) / _columns) return;
                target = _windows.Count - 1;
            }
        }
        Select(target);
    }

    private void BuildCards()
    {
        if (_windows.Count == 0) { EmptyText.Visibility = Visibility.Visible; return; }

        // Disposition : assez de colonnes pour que tout tienne sans défiler, cartes au format 16/10.
        var area = new Size(Math.Max(200, ActualWidth - 128), Math.Max(200, ActualHeight - 96 - 120));
        var best = (columns: 1, width: 0.0);
        for (var columns = 1; columns <= _windows.Count; columns++)
        {
            var rows = (int)Math.Ceiling(_windows.Count / (double)columns);
            var width = Math.Min((area.Width - CardGap * columns) / columns,
                                 ((area.Height - CardGap * rows) / rows - TitleHeight - CardPadding * 2) * 1.6 + CardPadding * 2);
            if (width > best.width) best = (columns, width);
        }
        _columns = best.columns;
        var cardWidth = Math.Min(best.width, 420);
        var cardHeight = (cardWidth - CardPadding * 2) / 1.6 + TitleHeight + CardPadding * 2;

        Cards.Columns = _columns;
        var dest = new WindowInteropHelper(this).Handle;
        foreach (var window in _windows)
        {
            var card = new Card(window, cardWidth, cardHeight, dest);
            _cards.Add(card);
            Cards.Children.Add(card.Root);
        }
        Select(0);
    }

    private void Select(int index)
    {
        _selected = index;
        for (var i = 0; i < _cards.Count; i++) _cards[i].SetSelected(i == index);
    }

    private void UpdateThumbnails()
    {
        if (_cards.Count == 0 || PresentationSource.FromVisual(this) is not { CompositionTarget: { } target }) return;
        var toDevice = target.TransformToDevice;
        foreach (var card in _cards) card.UpdateThumbnail(this, toDevice);
    }

    private void FadeIn() =>
        Root.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Left: Move(-1, 0); break;
            case Key.Right: Move(1, 0); break;
            case Key.Up: Move(0, -1); break;
            case Key.Down: Move(0, 1); break;
            case Key.Enter: Confirmed?.Invoke(); break;
            case Key.Escape: Cancelled?.Invoke(); break;
            default: return;
        }
        e.Handled = true;
    }

    private static BitmapSource CaptureScreen()
    {
        var bounds = System.Windows.Forms.Screen.PrimaryScreen!.Bounds;
        using var bitmap = new System.Drawing.Bitmap(bounds.Width, bounds.Height);
        using (var g = System.Drawing.Graphics.FromImage(bitmap))
            g.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, bitmap.Size);
        var hBitmap = bitmap.GetHbitmap();
        try
        {
            var source = Imaging.CreateBitmapSourceFromHBitmap(hBitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        finally { DeleteObject(hBitmap); }
    }

    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr handle);

    /// <summary>Une carte : aperçu en direct de la fenêtre (ou son icône si elle est réduite) et son titre.</summary>
    private sealed class Card : IDisposable
    {
        private static readonly Brush Normal = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF));
        private static readonly Brush CardBackground = new SolidColorBrush(Color.FromArgb(0xCC, 0x17, 0x1A, 0x21));

        public Border Root { get; }
        private readonly Border _thumbHost;
        private readonly IntPtr _thumbnail;

        public Card(OpenWindow window, double width, double height, IntPtr destination)
        {
            _thumbHost = new Border { CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(Color.FromArgb(0x40, 0, 0, 0)) };

            // Les fenêtres réduites n'ont pas d'aperçu : on montre leur icône en grand.
            if (window.IsMinimized || DwmRegisterThumbnail(destination, window.Handle, out _thumbnail) != 0)
            {
                _thumbnail = IntPtr.Zero;
                _thumbHost.Child = new Image { Source = window.Icon, Width = 64, Height = 64, Opacity = 0.9 };
            }

            var title = new DockPanel { Height = TitleHeight, LastChildFill = true };
            var icon = new Image { Source = window.Icon, Width = 20, Height = 20, Margin = new Thickness(2, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(icon, Dock.Left);
            title.Children.Add(icon);
            title.Children.Add(new TextBlock
            {
                Text = window.Title, FontSize = 15, VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                FontFamily = (FontFamily)Application.Current.FindResource("Josefin"), FontWeight = FontWeights.Bold,
            });

            var layout = new Grid();
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(title, 1);
            layout.Children.Add(_thumbHost);
            layout.Children.Add(title);

            Root = new Border
            {
                Width = width, Height = height, Margin = new Thickness(CardGap / 2),
                Padding = new Thickness(CardPadding, CardPadding, CardPadding, 0),
                CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(2),
                Background = CardBackground, BorderBrush = Normal, Child = layout,
            };
        }

        public void SetSelected(bool selected)
        {
            Root.BorderBrush = selected ? (Brush)Application.Current.FindResource("AccentGradient") : Normal;
            Root.Effect = selected
                ? new DropShadowEffect { BlurRadius = 34, ShadowDepth = 0, Opacity = 0.75, Color = Color.FromRgb(0x4F, 0x8C, 0xFF) }
                : new DropShadowEffect { BlurRadius = 18, ShadowDepth = 3, Direction = 270, Opacity = 0.45, Color = Colors.Black };
        }

        /// <summary>Place l'aperçu DWM dans la zone prévue, en gardant les proportions de la fenêtre.</summary>
        public void UpdateThumbnail(Visual window, Matrix toDevice)
        {
            if (_thumbnail == IntPtr.Zero || !_thumbHost.IsLoaded) return;

            var topLeft = _thumbHost.TransformToAncestor(window).Transform(new Point(0, 0));
            var host = new Rect(toDevice.Transform(topLeft), toDevice.Transform(new Point(topLeft.X + _thumbHost.ActualWidth, topLeft.Y + _thumbHost.ActualHeight)));

            DwmQueryThumbnailSourceSize(_thumbnail, out var source);
            var scale = source.cx > 0 && source.cy > 0 ? Math.Min(host.Width / source.cx, host.Height / source.cy) : 1;
            var w = source.cx > 0 ? source.cx * scale : host.Width;
            var h = source.cy > 0 ? source.cy * scale : host.Height;
            var x = host.X + (host.Width - w) / 2;
            var y = host.Y + (host.Height - h) / 2;

            var props = new DWM_THUMBNAIL_PROPERTIES
            {
                dwFlags = DWM_TNP_RECTDESTINATION | DWM_TNP_VISIBLE | DWM_TNP_OPACITY,
                rcDestination = new RECT { left = (int)x, top = (int)y, right = (int)(x + w), bottom = (int)(y + h) },
                opacity = 255,
                fVisible = 1,
            };
            DwmUpdateThumbnailProperties(_thumbnail, ref props);
        }

        public void Dispose()
        {
            if (_thumbnail != IntPtr.Zero) DwmUnregisterThumbnail(_thumbnail);
        }

        private const uint DWM_TNP_RECTDESTINATION = 0x1, DWM_TNP_OPACITY = 0x4, DWM_TNP_VISIBLE = 0x8;

        [StructLayout(LayoutKind.Sequential)] private struct RECT { public int left, top, right, bottom; }
        [StructLayout(LayoutKind.Sequential)] private struct SIZE { public int cx, cy; }

        [StructLayout(LayoutKind.Sequential)]
        private struct DWM_THUMBNAIL_PROPERTIES
        {
            public uint dwFlags;
            public RECT rcDestination;
            public RECT rcSource;
            public byte opacity;
            public int fVisible;
            public int fSourceClientAreaOnly;
        }

        [DllImport("dwmapi.dll")] private static extern int DwmRegisterThumbnail(IntPtr destination, IntPtr source, out IntPtr thumbnail);
        [DllImport("dwmapi.dll")] private static extern int DwmUnregisterThumbnail(IntPtr thumbnail);
        [DllImport("dwmapi.dll")] private static extern int DwmQueryThumbnailSourceSize(IntPtr thumbnail, out SIZE size);
        [DllImport("dwmapi.dll")] private static extern int DwmUpdateThumbnailProperties(IntPtr thumbnail, ref DWM_THUMBNAIL_PROPERTIES properties);
    }
}
