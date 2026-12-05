using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using PcRemote.Desktop.Apps;

namespace PcRemote.Desktop;

/// <summary>
/// Jauge ronde, en bas à droite de l'écran principal : le volume quand on le change depuis le téléphone
/// (niveau au centre, l'anneau tourne autour), ou l'action envoyée à une application (icône, légende,
/// anneau et lueur à la couleur de l'appli). Elle ne prend jamais le focus et laisse passer les clics.
/// </summary>
public partial class VolumeOsd : Window
{
    private const double RingSize = 156, RingThickness = 4.5, HiddenOffset = 200;
    private static readonly TimeSpan VisibleFor = TimeSpan.FromSeconds(1.6);
    private static readonly IEasingFunction Ease = new CubicEase { EasingMode = EasingMode.EaseOut };

    /// <summary>Niveau affiché (0-100), animé : l'anneau et le chiffre le suivent en douceur.</summary>
    public static readonly DependencyProperty LevelProperty = DependencyProperty.Register(
        nameof(Level), typeof(double), typeof(VolumeOsd), new PropertyMetadata(0.0, (d, _) => ((VolumeOsd)d).Render()));

    public double Level
    {
        get => (double)GetValue(LevelProperty);
        set => SetValue(LevelProperty, value);
    }

    private static readonly Color DefaultColor = Color.FromRgb(0x4F, 0x8C, 0xFF);

    /// <summary>Icônes des actions, dessinées sur 24 × 24 (mêmes dessins que sur le téléphone). Filled : forme pleine.</summary>
    private static readonly Dictionary<string, (string Data, bool Filled)> Icons = new()
    {
        ["play"] = ("M7 4.5 v15 l12.5 -7.5 z", true),
        ["playpause"] = ("M3 5.5 v13 l9 -6.5 z M14 5.5 h2.6 v13 H14 z M18.6 5.5 h2.6 v13 h-2.6 z", true),
        ["previous"] = ("M5 5 h2.6 v14 H5 z M19 5 v14 L8.5 12 z", true),
        ["next"] = ("M16.4 5 H19 v14 h-2.6 z M5 5 v14 l10.5 -7 z", true),
        ["fullscreen"] = ("M4 9 V4 h5 M20 9 V4 h-5 M4 15 v5 h5 M20 15 v5 h-5", false),
        ["cinema"] = ("M2 6 h20 v12 H2 z M2 9.5 h20 M2 14.5 h20", false),
        ["captions"] = ("M2.5 5 h19 v14 h-19 z M10.5 10.2 a2.2 2.2 0 1 0 0 3.6 M17.5 10.2 a2.2 2.2 0 1 0 0 3.6", false),
        ["volume-up"] = ("M4 9 h4 l5 -4 v14 l-5 -4 H4 z M16.5 8.5 a5 5 0 0 1 0 7 M19.5 5.5 a9 9 0 0 1 0 13", false),
        ["volume-down"] = ("M4 9 h4 l5 -4 v14 l-5 -4 H4 z M16.5 8.5 a5 5 0 0 1 0 7", false),
    };

    private readonly DispatcherTimer _hideTimer;
    private bool _shown;
    private bool _actionMode;
    private ActionFeedback? _lastAction;
    private DateTime _lastActionAt;

    public VolumeOsd()
    {
        InitializeComponent();
        _hideTimer = new DispatcherTimer { Interval = VisibleFor };
        _hideTimer.Tick += (_, _) => { _hideTimer.Stop(); FadeOut(); };
        SourceInitialized += (_, _) => MakeClickThrough();
        Render();
    }

    public void ShowVolume(int volume)
    {
        volume = Math.Clamp(volume, 0, 100);
        if (_actionMode)
        {
            _actionMode = false;
            SetColor(DefaultColor);
            Number.Visibility = Visibility.Visible;
            Glyph.Visibility = Caption.Visibility = Visibility.Collapsed;
            Glow.BeginAnimation(OpacityProperty, null);
            Glow.Opacity = 0;
        }
        PlaceOnScreen();
        if (!IsVisible) Show();

        if (!_shown)
        {
            // Apparition : le cercle sort du coin bas droite, l'anneau part du niveau actuel.
            _shown = true;
            BeginAnimation(LevelProperty, null);
            Level = volume;
            SlideIn(fromCorner: true);
        }
        else
        {
            SlideIn(fromCorner: false); // au cas où il était en train de repartir dans le coin
            BeginAnimation(LevelProperty, new DoubleAnimation(volume, TimeSpan.FromMilliseconds(200)) { EasingFunction = Ease });
            Pop(1.04);
        }

        _hideTimer.Stop();
        _hideTimer.Start();
    }

    /// <summary>Affiche l'action envoyée à une application : icône (ou texte) et légende, anneau qui se remplit à sa couleur.</summary>
    public void ShowAction(ActionFeedback action)
    {
        _actionMode = true;
        SetColor(ParseColor(action.Color));

        if (action.Text is not null || action.Icon is null || !Icons.TryGetValue(action.Icon, out var icon))
        {
            Number.Text = action.Text ?? "";
            Number.Visibility = Visibility.Visible;
            Glyph.Visibility = Visibility.Collapsed;
        }
        else
        {
            GlyphPath.Data = Geometry.Parse(icon.Data);
            GlyphPath.Fill = icon.Filled ? Brushes.White : null;
            GlyphPath.StrokeThickness = icon.Filled ? 0 : 2;
            Number.Visibility = Visibility.Collapsed;
            Glyph.Visibility = Visibility.Visible;
        }
        Caption.Text = action.Caption;
        Caption.Visibility = string.IsNullOrEmpty(action.Caption) ? Visibility.Collapsed : Visibility.Visible;

        PlaceOnScreen();
        if (!IsVisible) Show();

        // Bouton maintenu (ex. −5 en continu) : on ne relance pas l'anneau à chaque répétition, juste un petit rebond.
        var repeated = action == _lastAction && DateTime.UtcNow - _lastActionAt < TimeSpan.FromMilliseconds(500);
        _lastAction = action;
        _lastActionAt = DateTime.UtcNow;

        if (!repeated)
        {
            // L'anneau se remplit d'un coup, comme une confirmation.
            BeginAnimation(LevelProperty, new DoubleAnimation(0, 100, TimeSpan.FromMilliseconds(380)) { EasingFunction = Ease });
            Glow.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0.45, TimeSpan.FromMilliseconds(600)) { EasingFunction = Ease });
        }

        if (!_shown)
        {
            _shown = true;
            SlideIn(fromCorner: true);
        }
        else
        {
            SlideIn(fromCorner: false);
            Pop(repeated ? 1.03 : 1.08);
        }

        _hideTimer.Stop();
        _hideTimer.Start();
    }

    /// <summary>Couleur de l'anneau et de la lueur : la couleur donnée, une version claire et une version sombre.</summary>
    private void SetColor(Color color)
    {
        RingLight.Color = Mix(color, Colors.White, 0.45);
        RingMain.Color = color;
        RingDark.Color = Mix(color, Colors.Black, 0.22);
        GlowColor.Color = Color.FromArgb(0x70, color.R, color.G, color.B);
    }

    private static Color Mix(Color a, Color b, double amountOfB) => Color.FromRgb(
        (byte)Math.Round(a.R + (b.R - a.R) * amountOfB),
        (byte)Math.Round(a.G + (b.G - a.G) * amountOfB),
        (byte)Math.Round(a.B + (b.B - a.B) * amountOfB));

    private static Color ParseColor(string hex)
    {
        try { return (Color)ColorConverter.ConvertFromString(hex); }
        catch (FormatException) { return DefaultColor; }
    }

    /// <summary>Le cercle glisse depuis le coin bas droite de l'écran jusqu'à sa place, avec un léger dépassement.</summary>
    private void SlideIn(bool fromCorner)
    {
        var duration = TimeSpan.FromMilliseconds(fromCorner ? 420 : 200);
        var overshoot = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 };

        var move = new DoubleAnimation { To = 0, Duration = duration, EasingFunction = overshoot };
        if (fromCorner) move.From = HiddenOffset;
        CardMove.BeginAnimation(TranslateTransform.XProperty, move);
        CardMove.BeginAnimation(TranslateTransform.YProperty, move);

        if (fromCorner)
        {
            var grow = new DoubleAnimation(0.6, 1, duration) { EasingFunction = overshoot };
            CardScale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
            CardScale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
        }

        Card.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(fromCorner ? 220 : 100)));
    }

    private void Render()
    {
        var level = Math.Clamp(Level, 0, 100);
        var rounded = (int)Math.Round(level);
        if (!_actionMode) Number.Text = rounded.ToString();

        // Longueur du trait de l'anneau, exprimée en épaisseurs de trait (unité de StrokeDashArray).
        var circumference = Math.PI * (RingSize - RingThickness) / RingThickness;
        var dash = circumference * level / 100.0;
        Ring.StrokeDashArray = new DoubleCollection { dash, circumference + 1 };
        Ring.Opacity = rounded == 0 ? 0 : 1;

    }

    /// <summary>Petit rebond du cercle à chaque changement.</summary>
    private void Pop(double from)
    {
        var anim = new DoubleAnimation(from, 1, TimeSpan.FromMilliseconds(240))
        {
            EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.4 },
        };
        CardScale.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
        CardScale.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
    }

    /// <summary>Disparition : le cercle repart dans le coin en s'effaçant.</summary>
    private void FadeOut()
    {
        var duration = TimeSpan.FromMilliseconds(320);
        var accelerate = new CubicEase { EasingMode = EasingMode.EaseIn };

        var move = new DoubleAnimation(HiddenOffset, duration) { EasingFunction = accelerate };
        CardMove.BeginAnimation(TranslateTransform.XProperty, move);
        CardMove.BeginAnimation(TranslateTransform.YProperty, move);

        var shrink = new DoubleAnimation(0.6, duration) { EasingFunction = accelerate };
        CardScale.BeginAnimation(ScaleTransform.ScaleXProperty, shrink);
        CardScale.BeginAnimation(ScaleTransform.ScaleYProperty, shrink);

        var fade = new DoubleAnimation(0, duration) { EasingFunction = accelerate };
        fade.Completed += (_, _) => { if (!_hideTimer.IsEnabled) { _shown = false; Hide(); } };
        Card.BeginAnimation(OpacityProperty, fade);
    }

    /// <summary>Collée au coin bas droite de l'écran principal, au-dessus de la barre des tâches.</summary>
    private void PlaceOnScreen()
    {
        var area = SystemParameters.WorkArea;
        Left = area.Right - Width;
        Top = area.Bottom - Height;
    }

    // ---- Fenêtre "fantôme" : pas de focus, pas d'Alt+Tab, clics transmis à la fenêtre en dessous ----

    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hwnd, int index, int value);

    private void MakeClickThrough()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        SetWindowLong(hwnd, GWL_EXSTYLE, GetWindowLong(hwnd, GWL_EXSTYLE) | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
    }
}
