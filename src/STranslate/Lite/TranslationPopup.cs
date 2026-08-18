using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace STranslate;

internal sealed class TranslationPopup : Window
{
    private readonly TextBlock _sourceText;
    private readonly TextBlock _translationText;
    private readonly TextBlock _statusText;
    private readonly Button _retryButton;
    private string _translation = string.Empty;
    private bool _intentionalHide;

    internal event EventHandler? RetryRequested;
    internal event EventHandler? Dismissed;

    internal TranslationPopup()
    {
        Width = 420;
        MaxHeight = 420;
        SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;

        var border = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(250, 250, 252)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(218, 220, 225)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(16),
            Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                BlurRadius = 22,
                ShadowDepth = 4,
                Opacity = 0.2
            }
        };
        var panel = new StackPanel();
        _sourceText = new TextBlock
        {
            Foreground = new SolidColorBrush(Color.FromRgb(100, 104, 113)),
            FontSize = 13,
            TextWrapping = TextWrapping.Wrap,
            MaxHeight = 92
        };
        _translationText = new TextBlock
        {
            Foreground = new SolidColorBrush(Color.FromRgb(24, 26, 31)),
            FontSize = 16,
            LineHeight = 24,
            TextWrapping = TextWrapping.Wrap,
            Cursor = Cursors.Hand,
            Margin = new Thickness(0, 12, 0, 0)
        };
        _translationText.MouseLeftButtonUp += CopyTranslation;
        _statusText = new TextBlock
        {
            Foreground = new SolidColorBrush(Color.FromRgb(107, 111, 121)),
            FontSize = 12,
            Margin = new Thickness(0, 10, 0, 0)
        };
        _retryButton = new Button
        {
            Content = "重试",
            HorizontalAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(14, 5, 14, 5),
            Margin = new Thickness(0, 10, 0, 0),
            Visibility = Visibility.Collapsed
        };
        _retryButton.Click += (_, _) => RetryRequested?.Invoke(this, EventArgs.Empty);
        panel.Children.Add(_sourceText);
        panel.Children.Add(new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(230, 231, 235)),
            Height = 1,
            Margin = new Thickness(0, 12, 0, 0)
        });
        panel.Children.Add(new ScrollViewer
        {
            Content = _translationText,
            MaxHeight = 230,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        });
        panel.Children.Add(_statusText);
        panel.Children.Add(_retryButton);
        border.Child = panel;
        Content = border;

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            Dismiss();
        };
        Deactivated += (_, _) =>
        {
            if (IsVisible && !_intentionalHide) Dismiss();
        };
    }

    internal void ShowTranslating(string source, System.Drawing.Point cursor)
    {
        _sourceText.Text = source;
        _translation = string.Empty;
        _translationText.Text = "正在翻译…";
        _statusText.Text = string.Empty;
        _retryButton.Visibility = Visibility.Collapsed;
        ShowAt(cursor);
    }

    internal void AppendTranslation(string delta)
    {
        _translation += delta;
        _translationText.Text = _translation;
        RepositionInsideScreen();
    }

    internal void ShowError(string source, string message, System.Drawing.Point cursor, bool canRetry)
    {
        _sourceText.Text = source;
        _translation = string.Empty;
        _translationText.Text = message;
        _statusText.Text = string.Empty;
        _retryButton.Visibility = canRetry ? Visibility.Visible : Visibility.Collapsed;
        ShowAt(cursor);
    }

    internal void Dismiss()
    {
        _intentionalHide = true;
        Hide();
        _intentionalHide = false;
        Dismissed?.Invoke(this, EventArgs.Empty);
    }

    private void ShowAt(System.Drawing.Point cursor)
    {
        Tag = cursor;
        _intentionalHide = true;
        if (!IsVisible) Show();
        RepositionInsideScreen();
        Activate();
        _intentionalHide = false;
    }

    private void RepositionInsideScreen()
    {
        if (Tag is not System.Drawing.Point cursor) return;
        UpdateLayout();
        var hwnd = new WindowInteropHelper(this).Handle;
        var dpi = hwnd == IntPtr.Zero ? 96u : GetDpiForWindow(hwnd);
        var scale = Math.Max(dpi, 96u) / 96d;
        var screen = Forms.Screen.FromPoint(cursor).WorkingArea;
        var position = PopupPlacement.Calculate(screen, cursor,
            new System.Drawing.SizeF((float)ActualWidth, (float)ActualHeight), scale);
        Left = position.X;
        Top = position.Y;
    }

    private async void CopyTranslation(object sender, MouseButtonEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_translation)) return;
        try
        {
            Clipboard.SetText(_translation);
            _statusText.Text = "已复制";
            await Task.Delay(1200);
            if (_statusText.Text == "已复制") _statusText.Text = string.Empty;
        }
        catch (ExternalException)
        {
            _statusText.Text = "剪贴板正被占用，请重试";
        }
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);
}

internal static class PopupPlacement
{
    internal static System.Drawing.PointF Calculate(System.Drawing.Rectangle workArea,
        System.Drawing.Point cursor, System.Drawing.SizeF popupDipSize, double scale)
    {
        const double margin = 12;
        const double cursorGap = 20;
        var widthPixels = popupDipSize.Width * scale;
        var heightPixels = popupDipSize.Height * scale;

        // 鼠标通常停在拖选终点。让窗口朝所在屏幕中心展开，避免右下拖选后
        // 译文继续挤在右下角，也避免简单的边缘钳制让窗口贴住屏幕边缘。
        var opensLeft = cursor.X >= workArea.Left + workArea.Width / 2d;
        var opensUp = cursor.Y >= workArea.Top + workArea.Height / 2d;
        var leftPixels = opensLeft
            ? cursor.X - cursorGap - widthPixels
            : cursor.X + cursorGap;
        var topPixels = opensUp
            ? cursor.Y - cursorGap - heightPixels
            : cursor.Y + cursorGap;

        var minLeft = workArea.Left + margin;
        var maxLeft = Math.Max(minLeft, workArea.Right - widthPixels - margin);
        var minTop = workArea.Top + margin;
        var maxTop = Math.Max(minTop, workArea.Bottom - heightPixels - margin);
        leftPixels = Math.Clamp(leftPixels, minLeft, maxLeft);
        topPixels = Math.Clamp(topPixels, minTop, maxTop);
        return new System.Drawing.PointF((float)(leftPixels / scale), (float)(topPixels / scale));
    }
}
