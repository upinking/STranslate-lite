using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace STranslate;

internal sealed class ChatWindow : Window
{
    private readonly List<ChatMessage> _messages;
    private readonly LiteSettings _settings;
    private readonly TranslationService _service;
    private readonly StackPanel _conversation = new() { Margin = new Thickness(28, 16, 28, 12) };
    private readonly StackPanel _welcome = new() { Margin = new Thickness(6, 24, 6, 20) };
    private readonly ScrollViewer _scroll;
    private readonly TextBox _input = new()
    {
        AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 70, MaxHeight = 150,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto, FontSize = 14, Padding = new Thickness(10)
    };
    private readonly Button _send = new() { Content = "发送", MinWidth = 76, Padding = new Thickness(12, 6, 12, 6) };
    private readonly Button _stop = new() { Content = "停止", IsEnabled = false, Margin = new Thickness(0, 0, 8, 0) };
    private readonly TextBlock _status = new() { Text = "Enter 发送 · Shift+Enter 换行", Foreground = Brushes.SlateGray };
    private CancellationTokenSource? _cancellation;
    private bool _closed;

    internal ChatWindow(TranslationContext context, LiteSettings settings, TranslationService service)
    {
        _messages = context.CreateMessages();
        _settings = settings;
        _service = service;
        Title = "问 AI · " + context.Mode;
        Width = 780;
        Height = 820;
        MinWidth = 480;
        MinHeight = 440;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = new SolidColorBrush(Color.FromRgb(248, 250, 252));
        FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");
        Foreground = Brush("#1E293B");
        UseLayoutRounding = true;
        _send.Style = Application.Current.FindResource("PrimaryButtonStyle") as Style;
        _send.Content = "发送  ↑";
        _stop.Style = Application.Current.FindResource("SecondaryButtonStyle") as Style;
        _stop.Visibility = Visibility.Collapsed;
        var root = new DockPanel { LastChildFill = true };
        var header = new StackPanel { Margin = new Thickness(28, 24, 28, 16) };
        var titleRow = new DockPanel();
        var badge = new Border
        {
            Background = Brush("#EDF2FF"), CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 5, 10, 5),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = context.Mode + "模式", Foreground = Brush("#4759A8"), FontSize = 12 }
        };
        DockPanel.SetDock(badge, Dock.Right);
        titleRow.Children.Add(badge);
        titleRow.Children.Add(new TextBlock { Text = "问 AI", FontSize = 26, FontWeight = FontWeights.SemiBold });
        header.Children.Add(titleRow);
        header.Children.Add(new TextBlock
        {
            Text = "从翻译到理解，继续聊聊这段内容。",
            Foreground = Brush("#64748B"), FontSize = 13, Margin = new Thickness(0, 6, 0, 18)
        });
        var contextTitle = new StackPanel();
        contextTitle.Children.Add(new TextBlock { Text = "本次翻译 · 已作为对话上下文", FontSize = 12, Foreground = Brush("#64748B") });
        contextTitle.Children.Add(new TextBlock
        {
            Text = context.Source.Replace('\r', ' ').Replace('\n', ' '), FontSize = 13,
            TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 330, Margin = new Thickness(0, 5, 0, 0)
        });
        header.Children.Add(new Border
        {
            Background = Brushes.White, BorderBrush = Brush("#E3E9F1"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12), Padding = new Thickness(14, 12, 14, 12),
            Child = new Expander
        {
            Header = contextTitle,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Content = new ScrollViewer
            {
                MaxHeight = 140, Margin = new Thickness(0, 12, 0, 0), VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = ReadOnlyText("原文\n" + context.Source + "\n\n译文\n" + context.Translation +
                    (string.IsNullOrWhiteSpace(context.Explanation) ? "" : "\n\nAI 解释\n" + context.Explanation))
            }
        }});
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);
        var composer = new StackPanel { Margin = new Thickness(28, 10, 28, 18) };
        var inputBody = new StackPanel();
        var inputCard = new Border
        {
            Background = Brushes.White, BorderBrush = Brush("#D8E1EF"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16), Padding = new Thickness(16, 12, 16, 12), Child = inputBody
        };
        _input.Style = Application.Current.FindResource("ChatInputTextBoxStyle") as Style;
        _input.BorderThickness = new Thickness(0);
        _input.Padding = new Thickness(0, 6, 0, 6);
        _input.MinHeight = 64;
        _input.MaxHeight = 120;
        var inputGrid = new Grid();
        inputGrid.Children.Add(_input);
        var placeholder = new TextBlock
        {
            Text = "还有哪里不明白？在这里继续提问…", Foreground = Brush("#8491A5"),
            Margin = new Thickness(0, 8, 0, 0), FontSize = 14, IsHitTestVisible = false
        };
        inputGrid.Children.Add(placeholder);
        _input.TextChanged += (_, _) => placeholder.Visibility = _input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        _input.IsKeyboardFocusWithinChanged += (_, _) => inputCard.BorderBrush = Brush(_input.IsKeyboardFocusWithin ? "#8BA8EE" : "#D8E1EF");
        _input.ToolTip = "例如：这个参数为什么要传指针？能举一个调用例子吗？";
        inputBody.Children.Add(inputGrid);
        var actions = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        buttons.Children.Add(_stop);
        buttons.Children.Add(_send);
        DockPanel.SetDock(buttons, Dock.Right);
        actions.Children.Add(buttons);
        _status.TextWrapping = TextWrapping.Wrap;
        _status.FontSize = 11;
        _status.VerticalAlignment = VerticalAlignment.Center;
        actions.Children.Add(_status);
        inputBody.Children.Add(actions);
        composer.Children.Add(inputCard);
        composer.Children.Add(new TextBlock
        {
            Text = "AI 回答供辅助理解 · 对话仅在本窗口保留", FontSize = 11, Foreground = Brush("#8491A5"),
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 0)
        });
        DockPanel.SetDock(composer, Dock.Bottom);
        root.Children.Add(composer);
        _scroll = new ScrollViewer { Content = _conversation, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        BuildWelcome(context);
        root.Children.Add(_scroll);
        Content = root;
        _send.Click += async (_, _) => await SendAsync();
        _stop.Click += (_, _) => _cancellation?.Cancel();
        _input.PreviewKeyDown += async (_, e) =>
        {
            if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.None) return;
            e.Handled = true;
            await SendAsync();
        };
        Loaded += (_, _) => _input.Focus();
        Closed += (_, _) => { _closed = true; _cancellation?.Cancel(); };
    }

    private async Task SendAsync()
    {
        var question = _input.Text.Trim();
        if (_cancellation is not null || question.Length == 0) return;
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        _cancellation = cancellation;
        _send.IsEnabled = false;
        _input.IsEnabled = false;
        _stop.IsEnabled = true;
        _stop.Visibility = Visibility.Visible;
        _welcome.Visibility = Visibility.Collapsed;
        _input.Clear();
        AddMessage("你", question, false);
        var answer = AddMessage("AI", "正在思考…", true);
        var buffer = new StringBuilder();
        _status.Text = "正在回答…";
        var request = new List<ChatMessage>(_messages) { new("user", question) };
        try
        {
            await foreach (var delta in _service.ChatStreamAsync(request, _settings, cancellation.Token))
            {
                cancellation.Token.ThrowIfCancellationRequested();
                var follow = _scroll.ScrollableHeight - _scroll.VerticalOffset < 48;
                buffer.Append(delta);
                answer.Text = buffer.ToString();
                if (follow) _scroll.ScrollToEnd();
            }
            cancellation.Token.ThrowIfCancellationRequested();
            if (buffer.Length == 0) throw new TranslationException("AI 没有返回内容，请重新发送。");
            _messages.Add(new("user", question));
            _messages.Add(new("assistant", buffer.ToString()));
            _status.Text = "可继续追问 · Enter 发送 · Shift+Enter 换行";
        }
        catch (Exception ex)
        {
            if (_closed) return;
            var message = ex is OperationCanceledException ? "回答已停止或超时，可重新发送。" :
                ex is TranslationException ? ex.Message : "连接失败，请检查网络后重新发送。";
            answer.Text = (buffer.Length == 0 ? "" : buffer + "\n\n") + "（" + message + "）";
            _input.Text = question;
            _status.Text = message;
            if (ex is not OperationCanceledException) LiteLog.Error("AI 对话失败", ex);
        }
        finally
        {
            _cancellation = null;
            if (!_closed)
            {
                _send.IsEnabled = true;
                _input.IsEnabled = true;
                _stop.IsEnabled = false;
                _stop.Visibility = Visibility.Collapsed;
                _input.Focus();
            }
        }
    }

    private TextBox AddMessage(string role, string text, bool assistant)
    {
        var body = new StackPanel();
        var messageHeader = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        body.Children.Add(messageHeader);
        var content = ReadOnlyText(text);
        if (assistant)
        {
            var copy = new Button
            {
                Content = "复制", FontSize = 11, Padding = new Thickness(7, 2, 7, 2),
                Style = Application.Current.FindResource("SecondaryButtonStyle") as Style
            };
            copy.Click += (_, _) =>
            {
                try { Clipboard.SetText(content.Text); _status.Text = "回答已复制"; }
                catch (System.Runtime.InteropServices.ExternalException) { _status.Text = "剪贴板正被占用，请重试"; }
            };
            DockPanel.SetDock(copy, Dock.Right);
            messageHeader.Children.Add(copy);
        }
        messageHeader.Children.Add(new TextBlock
        {
            Text = assistant ? "✦  AI 助手" : "你", FontSize = 12, Foreground = Brush(assistant ? "#536DB4" : "#52627A"),
            FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center
        });
        body.Children.Add(content);
        _conversation.Children.Add(new Border
        {
            Background = assistant ? Brushes.White : Brush("#EBF1FC"),
            BorderBrush = Brush(assistant ? "#E5EAF1" : "#DFE8F8"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14), Padding = new Thickness(18, 14, 18, 16),
            Margin = assistant ? new Thickness(0, 0, 30, 20) : new Thickness(60, 0, 0, 20), Child = body
        });
        _scroll.ScrollToEnd();
        return content;
    }

    private void BuildWelcome(TranslationContext context)
    {
        _welcome.Children.Add(new TextBlock { Text = "✦", FontSize = 34, Foreground = Brush("#6783C4"), Margin = new Thickness(0, 0, 0, 14) });
        _welcome.Children.Add(new TextBlock { Text = "读懂这一段，从一个问题开始", FontSize = 20, FontWeight = FontWeights.SemiBold });
        _welcome.Children.Add(new TextBlock
        {
            Text = "原文和译文已经准备好。你可以问细节，也可以让我举个例子。",
            TextWrapping = TextWrapping.Wrap, FontSize = 13, Foreground = Brush("#64748B"), Margin = new Thickness(0, 10, 0, 20)
        });
        var suggestions = new WrapPanel();
        var prompts = context.Mode == "嵌入式"
            ? new[] { "用大白话解释一下", "给一个调用示例", "有哪些容易踩的坑？" }
            : new[] { "用大白话解释一下", "举一个实际例子", "这里的词该怎么理解？" };
        foreach (var prompt in prompts)
        {
            var button = new Button
            {
                Content = prompt, Margin = new Thickness(0, 0, 8, 8), Padding = new Thickness(12, 9, 12, 9),
                Style = Application.Current.FindResource("SecondaryButtonStyle") as Style
            };
            button.Click += (_, _) => { _input.Text = prompt; _input.Focus(); _input.CaretIndex = _input.Text.Length; };
            suggestions.Children.Add(button);
        }
        _welcome.Children.Add(suggestions);
        _conversation.Children.Add(_welcome);
    }

    private static SolidColorBrush Brush(string color) => new((Color)ColorConverter.ConvertFromString(color));

    private static TextBox ReadOnlyText(string text) => new()
    {
        Text = text, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, BorderThickness = new Thickness(0),
        Background = Brushes.Transparent, FontSize = 14, Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
        Padding = new Thickness(0), IsReadOnlyCaretVisible = false
    };
}
