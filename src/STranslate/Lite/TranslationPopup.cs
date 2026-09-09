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
    private readonly TextBlock _explanationText;
    private readonly Border _explanationPanel;
    private bool _showExplanation;
    private readonly TextBlock _statusText;
    private readonly Button _retryButton;
    private readonly Button _promptButton;
    private readonly Button _askButton;
    private string _mode = string.Empty;
    private string _translation = string.Empty;
    private bool _intentionalHide;

    internal event EventHandler? RetryRequested;
    internal event EventHandler? PromptSwitchRequested;
    internal event EventHandler? AskAiRequested;
    internal event EventHandler? Dismissed;

    internal TranslationPopup()
    {
        Width = 420;
        MaxHeight = 480;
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
        _promptButton = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Right,
            Padding = new Thickness(10, 4, 10, 4),
            Margin = new Thickness(0, 0, 0, 10),
            FontSize = 12,
            Cursor = Cursors.Hand,
            Style = Application.Current.FindResource("SecondaryButtonStyle") as Style
        };
        _promptButton.Click += (_, _) => PromptSwitchRequested?.Invoke(this, EventArgs.Empty);
        var toolbar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        _askButton = new Button
        {
            Content = "问 AI",
            ToolTip = "带上当前原文、译文和解释，继续提问",
            Padding = new Thickness(10, 4, 10, 4),
            Margin = new Thickness(0, 0, 8, 10),
            FontSize = 12,
            IsEnabled = false,
            Style = Application.Current.FindResource("SecondaryButtonStyle") as Style
        };
        _askButton.Click += (_, _) => AskAiRequested?.Invoke(this, EventArgs.Empty);
        toolbar.Children.Add(_askButton);
        toolbar.Children.Add(_promptButton);
        panel.Children.Add(toolbar);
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
        _explanationText = new TextBlock
        {
            Foreground = new SolidColorBrush(Color.FromRgb(36, 91, 135)),
            FontSize = 14,
            LineHeight = 22,
            TextWrapping = TextWrapping.Wrap
        };
        var explanationBody = new StackPanel();
        explanationBody.Children.Add(new TextBlock
        {
            Text = "辅助理解 · AI 解释",
            Foreground = new SolidColorBrush(Color.FromRgb(36, 91, 135)),
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 6)
        });
        explanationBody.Children.Add(_explanationText);
        _explanationPanel = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(237, 245, 252)),
            Padding = new Thickness(12),
            CornerRadius = new CornerRadius(8),
            Margin = new Thickness(0, 12, 0, 0),
            Child = explanationBody,
            Visibility = Visibility.Collapsed
        };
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
        var resultPanel = new StackPanel();
        resultPanel.Children.Add(_translationText);
        resultPanel.Children.Add(_explanationPanel);
        panel.Children.Add(new ScrollViewer
        {
            Content = resultPanel,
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
        _askButton.IsEnabled = false;
        _translation = string.Empty;
        _translationText.Text = "正在翻译…";
        _explanationText.Text = string.Empty;
        _explanationPanel.Visibility = Visibility.Collapsed;
        _statusText.Text = string.Empty;
        _retryButton.Visibility = Visibility.Collapsed;
        ShowAt(cursor);
    }

    internal void SetPromptMode(LiteSettings settings)
    {
        _showExplanation = settings.HasEmbeddedExplanation;
        _mode = settings.PromptLabel;
        _promptButton.Content = $"提示词：{settings.PromptLabel} ⇄";
        _promptButton.ToolTip = settings.UseGeneralPrompt
            ? "切换回专业 / 自定义提示词，并重新翻译"
            : "切换到通用提示词：单词 / 词组显示词典详解，句子直接翻译";
        System.Windows.Automation.AutomationProperties.SetName(_promptButton, _promptButton.Content.ToString());
    }

    internal void ShowStatus(string message) => _statusText.Text = message;

    internal void AppendTranslation(string delta)
    {
        _translation += delta;
        RenderTranslation();
        RepositionInsideScreen();
    }

    internal void CompleteTranslation()
    {
        RenderTranslation(true);
        _askButton.IsEnabled = !string.IsNullOrWhiteSpace(_translation);
    }

    internal TranslationContext GetContext() =>
        new(_sourceText.Text, _translationText.Text, _explanationText.Text, _mode);

    private void RenderTranslation(bool complete = false)
    {
        var parts = _showExplanation
            ? TranslationParts.Parse(_translation, complete)
            : new TranslationParts(_translation, string.Empty);
        _translationText.Text = parts.Translation;
        _explanationText.Text = parts.Explanation;
        _explanationPanel.Visibility = string.IsNullOrWhiteSpace(parts.Explanation)
            ? Visibility.Collapsed : Visibility.Visible;
    }

    internal void ShowError(string source, string message, System.Drawing.Point cursor, bool canRetry)
    {
        _askButton.IsEnabled = false;
        _sourceText.Text = source;
        _translation = string.Empty;
        _translationText.Text = message;
        _explanationText.Text = string.Empty;
        _explanationPanel.Visibility = Visibility.Collapsed;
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
            var text = _showExplanation ? TranslationParts.Parse(_translation).Translation : _translation;
            if (string.IsNullOrWhiteSpace(text)) return;
            Clipboard.SetText(text);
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

internal readonly record struct TranslationParts(string Translation, string Explanation)
{
    internal static TranslationParts Parse(string text, bool complete = false)
    {
        var marker = PromptDefaults.ExplanationMarker;
        var index = text.IndexOf(marker, StringComparison.Ordinal);
        if (index >= 0) return new(text[..index].TrimEnd(), text[(index + marker.Length)..].Trim());
        if (!complete)
        {
            for (var length = Math.Min(text.Length, marker.Length - 1); length > 0; length--)
                if (text.EndsWith(marker[..length], StringComparison.Ordinal))
                    return new(text[..^length].TrimEnd(), string.Empty);
        }
        return new(text, string.Empty);
    }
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
