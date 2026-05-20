using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace CodexMonitorWin.Services;

public enum AppDialogKind
{
    Info,
    Warning,
    Danger
}

public static class AppDialogService
{
    private static readonly Brush AccentBrush = new SolidColorBrush(Color.FromRgb(0x4F, 0x83, 0xA8));
    private static readonly Brush AccentSoftBrush = new SolidColorBrush(Color.FromRgb(0xDC, 0xEC, 0xF5));
    private static readonly Brush WarningBrush = new SolidColorBrush(Color.FromRgb(0x9A, 0x5B, 0x00));
    private static readonly Brush WarningSoftBrush = new SolidColorBrush(Color.FromRgb(0xFF, 0xF3, 0xD6));
    private static readonly Brush DangerBrush = new SolidColorBrush(Color.FromRgb(0xC4, 0x2B, 0x1C));
    private static readonly Brush DangerSoftBrush = new SolidColorBrush(Color.FromRgb(0xFD, 0xE7, 0xE9));
    private static readonly Brush TextPrimaryBrush = new SolidColorBrush(Color.FromRgb(0x1F, 0x1F, 0x1F));
    private static readonly Brush MutedTextBrush = new SolidColorBrush(Color.FromRgb(0x61, 0x61, 0x61));
    private static readonly Brush BorderBrush = new SolidColorBrush(Color.FromArgb(0x18, 0, 0, 0));
    private static readonly Brush HoverBrush = new SolidColorBrush(Color.FromRgb(0xF5, 0xF5, 0xF5));

    public static MessageBoxResult ShowInfo(string title, string message)
    {
        return Show(title, message, MessageBoxButton.OK, AppDialogKind.Info);
    }

    public static MessageBoxResult ShowWarning(string title, string message)
    {
        return Show(title, message, MessageBoxButton.OK, AppDialogKind.Warning);
    }

    public static MessageBoxResult Confirm(
        string title,
        string message,
        AppDialogKind kind = AppDialogKind.Warning,
        string? confirmText = null,
        string cancelText = "取消")
    {
        return Show(title, message, MessageBoxButton.YesNo, kind, confirmText, cancelText);
    }

    public static MessageBoxResult Show(
        string title,
        string message,
        MessageBoxButton buttons,
        AppDialogKind kind,
        string? confirmText = null,
        string cancelText = "取消")
    {
        var result = MessageBoxResult.None;
        var owner = Application.Current.Windows.OfType<MainWindow>().FirstOrDefault(window => window.IsVisible);
        var window = new Window
        {
            Title = title,
            Width = 420,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner,
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            ShowInTaskbar = false,
            Topmost = owner?.Topmost ?? true,
            Owner = owner,
            FontFamily = new FontFamily("Microsoft YaHei UI, Microsoft YaHei"),
            FontSize = 13,
            UseLayoutRounding = true,
            SnapsToDevicePixels = true
        };

        var chrome = new Border
        {
            Background = new LinearGradientBrush(
                Color.FromRgb(0xFA, 0xFA, 0xFA),
                Color.FromRgb(0xF3, 0xF3, 0xF3),
                135),
            BorderBrush = BorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(18),
            Effect = new DropShadowEffect
            {
                BlurRadius = 24,
                Direction = 270,
                Opacity = 0.16,
                ShadowDepth = 6,
                Color = Colors.Black
            }
        };

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var header = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var iconBrush = GetAccentBrush(kind);
        var iconBackground = GetSoftBrush(kind);
        var icon = new Border
        {
            Width = 34,
            Height = 34,
            CornerRadius = new CornerRadius(8),
            Background = iconBackground,
            Margin = new Thickness(0, 0, 12, 0),
            Child = new TextBlock
            {
                Text = kind == AppDialogKind.Info ? "i" : "!",
                FontSize = 18,
                FontWeight = FontWeights.SemiBold,
                Foreground = iconBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                TextAlignment = TextAlignment.Center
            }
        };
        header.Children.Add(icon);

        var titleBlock = new TextBlock
        {
            Text = title,
            FontSize = 17,
            FontWeight = FontWeights.SemiBold,
            Foreground = TextPrimaryBrush,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        };
        Grid.SetColumn(titleBlock, 1);
        header.Children.Add(titleBlock);
        root.Children.Add(header);

        var messageBlock = new TextBlock
        {
            Text = message,
            FontSize = 13,
            LineHeight = 21,
            Foreground = MutedTextBrush,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 18)
        };
        Grid.SetRow(messageBlock, 1);
        root.Children.Add(messageBlock);

        var buttonPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        Grid.SetRow(buttonPanel, 2);

        if (buttons == MessageBoxButton.YesNo)
        {
            buttonPanel.Children.Add(CreateButton(cancelText, false, AppDialogKind.Info, () =>
            {
                result = MessageBoxResult.No;
                window.Close();
            }));
            buttonPanel.Children.Add(CreateButton(confirmText ?? (kind == AppDialogKind.Danger ? "删除" : "确定"), true, kind, () =>
            {
                result = MessageBoxResult.Yes;
                window.Close();
            }, new Thickness(8, 0, 0, 0)));
        }
        else
        {
            buttonPanel.Children.Add(CreateButton("知道了", true, kind, () =>
            {
                result = MessageBoxResult.OK;
                window.Close();
            }));
        }

        root.Children.Add(buttonPanel);
        chrome.Child = root;
        window.Content = new Border { Padding = new Thickness(10), Child = chrome };
        window.ShowDialog();
        return result == MessageBoxResult.None ? MessageBoxResult.Cancel : result;
    }

    private static Button CreateButton(
        string text,
        bool primary,
        AppDialogKind kind,
        Action action,
        Thickness? margin = null)
    {
        var button = new Button
        {
            Content = text,
            MinWidth = 82,
            MinHeight = 32,
            Padding = new Thickness(14, 6, 14, 6),
            Margin = margin ?? new Thickness(0),
            Cursor = System.Windows.Input.Cursors.Hand,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            BorderThickness = new Thickness(1)
        };

        var background = primary
            ? GetAccentBrush(kind)
            : Brushes.White;
        var foreground = primary ? Brushes.White : TextPrimaryBrush;
        var border = primary
            ? GetAccentBrush(kind)
            : BorderBrush;
        button.Background = background;
        button.Foreground = foreground;
        button.BorderBrush = border;
        button.Click += (_, _) => action();
        button.Template = CreateButtonTemplate(primary, kind);
        return button;
    }

    private static ControlTemplate CreateButtonTemplate(bool primary, AppDialogKind kind)
    {
        var template = new ControlTemplate(typeof(Button));
        var border = new FrameworkElementFactory(typeof(Border));
        border.Name = "Chrome";
        border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
        border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
        border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));

        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        presenter.SetValue(ContentPresenter.MarginProperty, new TemplateBindingExtension(Button.PaddingProperty));
        border.AppendChild(presenter);
        template.VisualTree = border;

        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        var hoverBackground = primary
            ? kind == AppDialogKind.Danger
                ? new SolidColorBrush(Color.FromRgb(0xB3, 0x27, 0x19))
                : kind == AppDialogKind.Warning
                    ? new SolidColorBrush(Color.FromRgb(0x83, 0x4D, 0x00))
                    : new SolidColorBrush(Color.FromRgb(0x46, 0x7A, 0x9E))
            : HoverBrush;
        hover.Setters.Add(new Setter(Border.BackgroundProperty, hoverBackground, "Chrome"));
        template.Triggers.Add(hover);

        var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.55, "Chrome"));
        template.Triggers.Add(disabled);
        return template;
    }

    private static Brush GetAccentBrush(AppDialogKind kind)
    {
        return kind switch
        {
            AppDialogKind.Danger => DangerBrush,
            AppDialogKind.Warning => WarningBrush,
            _ => AccentBrush
        };
    }

    private static Brush GetSoftBrush(AppDialogKind kind)
    {
        return kind switch
        {
            AppDialogKind.Danger => DangerSoftBrush,
            AppDialogKind.Warning => WarningSoftBrush,
            _ => AccentSoftBrush
        };
    }
}
