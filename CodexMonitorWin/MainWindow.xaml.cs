using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using CodexMonitorWin.ViewModels;

namespace CodexMonitorWin;

public partial class MainWindow : Window
{
    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }

    public void ShowNearCursor()
    {
        var workArea = SystemParameters.WorkArea;
        UpdateWindowHeightLimit(workArea);

        var wasVisible = IsVisible;
        var originalOpacity = Opacity;
        if (!wasVisible)
        {
            Opacity = 0;
            Show();
        }

        InvalidateMeasure();
        UpdateLayout();

        var point = GetCursorPosition();
        var windowWidth = ActualWidth > 0 ? ActualWidth : Width;
        var windowHeight = ActualHeight > 0 ? ActualHeight : MinHeight;

        Left = Math.Min(Math.Max(workArea.Left + 8, point.X - windowWidth + 18), workArea.Right - windowWidth - 8);
        Top = Math.Min(Math.Max(workArea.Top + 8, point.Y - windowHeight - 18), workArea.Bottom - windowHeight - 8);

        if (!wasVisible)
        {
            Opacity = originalOpacity;
        }

        Activate();
    }

    private void UpdateWindowHeightLimit(Rect workArea)
    {
        MaxHeight = Math.Max(MinHeight, Math.Min(720, workArea.Height - 16));
        AccountScrollViewer.MaxHeight = Math.Max(120, MaxHeight - 190);
    }

    private void Window_Deactivated(object sender, EventArgs e)
    {
        if (OwnedWindows.OfType<Window>().Any(window => window.IsVisible))
        {
            return;
        }

        Hide();
    }

    private Point GetCursorPosition()
    {
        if (!GetCursorPos(out var cursor))
        {
            return new Point(Left + Width, Top + Height);
        }

        var point = new Point(cursor.X, cursor.Y);
        var source = PresentationSource.FromVisual(this);
        if (source?.CompositionTarget is not null)
        {
            return source.CompositionTarget.TransformFromDevice.Transform(point);
        }

        var dpi = VisualTreeHelper.GetDpi(this);
        return new Point(point.X / dpi.DpiScaleX, point.Y / dpi.DpiScaleY);
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetCursorPos(out NativePoint point);

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct NativePoint
    {
        public readonly int X;
        public readonly int Y;
    }
}
