using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace PcRemote.Desktop;

/// <summary>
/// Jauge de volume ronde, en bas à droite de l'écran principal, quand on change le volume depuis le téléphone.
/// Le niveau est écrit au centre et l'anneau tourne autour. Elle ne prend jamais le focus et laisse passer les clics.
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

    private readonly DispatcherTimer _hideTimer;
    private bool _shown;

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
        Number.Text = rounded.ToString();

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
