using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Aion2DpsOverlay;

public partial class NumbersWindow : Window
{
    private readonly AppSettings _settings;
    private readonly Action _onOpenSettings;
    private bool _isLocked;
    private IntPtr _hwnd;

    public NumbersWindow(AppSettings settings, Action onOpenSettings)
    {
        InitializeComponent();
        _settings = settings;
        _onOpenSettings = onOpenSettings;

        if (_settings.NumbersLeft.HasValue && _settings.NumbersTop.HasValue)
        {
            Left = _settings.NumbersLeft.Value;
            Top = _settings.NumbersTop.Value;
        }
        else
        {
            var area = SystemParameters.WorkArea;
            Left = area.Width / 2 - 75;
            Top = area.Height / 2 + 55;
        }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;
    }

    public void SetClickThrough(bool locked)
    {
        _isLocked = locked;
        if (_hwnd == IntPtr.Zero) return;
        int exStyle = GetWindowLong(_hwnd, -20);
        SetWindowLong(_hwnd, -20, locked ? (exStyle | 0x20 | 0x80000) : (exStyle & ~0x20));
    }

    public void UpdateDisplay(double clampedPercent, double opacity, Color accentColor, bool enableGlow)
    {
        // Меняем физический размер шрифта напрямую: 100% векторная резкость без растяжения!
        double targetSize = Math.Round(22.0 * Math.Clamp(_settings.NumbersScale, 0.5, 3.0));
        if (Math.Abs(DetachedText.FontSize - targetSize) > 0.1)
            DetachedText.FontSize = targetSize;

        DetachedText.Text = $"{Math.Round(clampedPercent)}%";
        DetachedText.Foreground = clampedPercent < 26
            ? new SolidColorBrush(Color.FromRgb(0xFC, 0xA5, 0xA5))
            : (clampedPercent < 60
                ? new SolidColorBrush(Color.FromRgb(0xFE, 0xF0, 0x8A))
                : Brushes.White);

        NumGlow.Color = enableGlow ? accentColor : Colors.Black;
        NumGlow.BlurRadius = enableGlow ? 10 : 4;
        NumGlow.ShadowDepth = enableGlow ? 0 : 1.5;

        NumRoot.Opacity = (!_isLocked && IsMouseOver && opacity < 0.7) ? 0.75 : opacity;
    }

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!_isLocked && e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
            _settings.NumbersLeft = Left;
            _settings.NumbersTop = Top;
            _settings.Save();
        }
    }

    private void Window_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isLocked) _onOpenSettings();
    }

    private void Window_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (_isLocked) return;
        double delta = e.Delta > 0 ? 0.05 : -0.05;
        _settings.NumbersScale = Math.Clamp(_settings.NumbersScale + delta, 0.5, 2.5);
        _settings.Save();
    }

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
}