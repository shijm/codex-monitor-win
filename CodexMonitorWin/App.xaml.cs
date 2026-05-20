using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CodexMonitorWin.ViewModels;
using Hardcodet.Wpf.TaskbarNotification;

namespace CodexMonitorWin;

public partial class App : System.Windows.Application
{
    private TaskbarIcon? _trayIcon;
    private MainWindow? _window;
    private MainViewModel? _viewModel;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        _viewModel = new MainViewModel();
        _window = new MainWindow(_viewModel);
        _trayIcon = CreateTrayIcon();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _trayIcon?.Dispose();
        _viewModel?.Dispose();
        base.OnExit(e);
    }

    private TaskbarIcon CreateTrayIcon()
    {
        return new TaskbarIcon
        {
            ToolTipText = "CodexMonitor",
            IconSource = CreateTrayIconSource(),
            MenuActivation = PopupActivationMode.RightClick,
            NoLeftClickDelay = true,
            LeftClickCommand = new RelayCommand(ShowWindow),
            ContextMenu = CreateTrayMenu()
        };
    }

    private ContextMenu CreateTrayMenu()
    {
        var menu = new ContextMenu
        {
            Style = (Style)FindResource("TrayContextMenuStyle"),
            Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint
        };

        menu.Items.Add(CreateTrayMenuItem("打开面板", "\uE8A7", new RelayCommand(ToggleWindow)));
        menu.Items.Add(CreateTrayMenuItem("刷新全部", "\uE72C", _viewModel!.RefreshAllCommand));
        menu.Items.Add(CreateTrayMenuItem("添加账号", "\uE710", _viewModel.ToggleLoginCommand));
        menu.Items.Add(new Separator { Style = (Style)FindResource("TraySeparatorStyle") });
        menu.Items.Add(CreateTrayMenuItem("退出", "\uE711", _viewModel.ExitCommand, isDanger: true));
        return menu;
    }

    private MenuItem CreateTrayMenuItem(
        string text,
        string glyph,
        ICommand command,
        bool isDanger = false)
    {
        return new MenuItem
        {
            Header = text,
            Icon = CreateTrayMenuIcon(glyph),
            Command = command,
            Tag = isDanger ? "Danger" : null,
            Style = (Style)FindResource("TrayMenuItemStyle")
        };
    }

    private static Viewbox CreateTrayMenuIcon(string glyph)
    {
        var icon = new TextBlock
        {
            Text = glyph,
            FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            FontSize = 16,
            FontWeight = FontWeights.Normal,
            Style = (Style)Current.FindResource("TrayMenuIconTextStyle"),
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        return new Viewbox
        {
            Width = 15,
            Height = 15,
            Child = icon,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    private static ImageSource CreateTrayIconSource()
    {
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.UriSource = new Uri("pack://application:,,,/Assets/TrayIcon.png", UriKind.Absolute);
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.CreateOptions = BitmapCreateOptions.PreservePixelFormat;
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }

    private void ShowWindow()
    {
        _window?.ShowNearCursor();
    }

    private void ToggleWindow()
    {
        if (_window is null)
        {
            return;
        }

        if (_window.IsVisible)
        {
            _window.Hide();
        }
        else
        {
            _window.ShowNearCursor();
        }
    }
}
