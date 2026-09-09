using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace STranslate;

internal sealed class SettingsWindow : Window
{
    private readonly TextBox _url = CreateTextBox();
    private readonly PasswordBox _key = CreatePasswordBox();
    private readonly TextBox _keyVisible = CreateTextBox();
    private readonly TextBox _model = CreateTextBox();
    private readonly Slider _temperature = new() { Minimum = 0, Maximum = 2, TickFrequency = 0.1, IsSnapToTickEnabled = true };
    private readonly TextBlock _temperatureValue = new() { FontWeight = FontWeights.SemiBold, Foreground = Brush("#344054") };
    private readonly TextBox _systemPrompt = CreateTextBox(true, 120);
    private readonly TextBox _userPrompt = CreateTextBox(true, 160);
    private readonly TextBox _hotkey = CreateTextBox();
    private readonly CheckBox _autoStartup = new() { Content = "登录 Windows 后自动启动", FontSize = 13.5 };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _statusDot = new() { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 0, 8, 0) };
    private readonly Button _testButton = CreateButton("测试连接", false);
    private readonly Button _saveButton = CreateButton("保存设置", true);
    private readonly TranslationService _translator;
    private readonly Func<LiteSettings, string?> _save;
    private readonly string _initialApiSignature;
    private string? _validatedApiSignature;
    private CancellationTokenSource? _testCancellation;
    private bool _syncingKey;

    internal SettingsWindow(LiteSettings settings, TranslationService translator, Func<LiteSettings, string?> save)
    {
        _translator = translator;
        _save = save;
        Title = "STranslate 设置";
        Width = 760;
        Height = 780;
        MinWidth = 680;
        MinHeight = 640;
        Background = Brush("#F3F5F8");
        FontFamily = new FontFamily("Segoe UI");
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        _url.Text = settings.ApiUrl;
        _key.Password = settings.ApiKey;
        _keyVisible.Text = settings.ApiKey;
        _model.Text = settings.Model;
        _temperature.Value = settings.Temperature;
        _systemPrompt.Text = settings.SystemPrompt;
        _userPrompt.Text = settings.UserPrompt;
        _hotkey.Text = settings.Hotkey;
        _autoStartup.IsChecked = settings.AutoStartup;
        _initialApiSignature = ApiSignature(settings);
        _validatedApiSignature = _initialApiSignature;

        _temperature.ValueChanged += (_, _) => _temperatureValue.Text = _temperature.Value.ToString("0.0");
        _temperatureValue.Text = _temperature.Value.ToString("0.0");
        _keyVisible.Visibility = Visibility.Collapsed;
        _key.PasswordChanged += (_, _) =>
        {
            if (_syncingKey) return;
            _syncingKey = true;
            _keyVisible.Text = _key.Password;
            _syncingKey = false;
        };
        _keyVisible.TextChanged += (_, _) =>
        {
            if (_syncingKey) return;
            _syncingKey = true;
            _key.Password = _keyVisible.Text;
            _syncingKey = false;
        };

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var header = BuildHeader();
        Grid.SetRow(header, 0);
        root.Children.Add(header);

        var content = new StackPanel { Margin = new Thickness(24, 18, 24, 24) };
        content.Children.Add(BuildServiceCard());
        content.Children.Add(BuildPromptCard());
        content.Children.Add(BuildBehaviorCard());
        var scroll = new ScrollViewer
        {
            Content = content,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        Grid.SetRow(scroll, 1);
        root.Children.Add(scroll);

        var footer = BuildFooter();
        Grid.SetRow(footer, 2);
        root.Children.Add(footer);
        Content = root;
        SetStatus("配置仅保存在这台电脑上。", StatusKind.Neutral);
    }

    private UIElement BuildHeader()
    {
        var grid = new Grid { Margin = new Thickness(26, 22, 26, 18) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var icon = new Image
        {
            Source = BitmapFrame.Create(new Uri("pack://application:,,,/STranslate;component/Resources/app.ico")),
            Width = 42,
            Height = 42,
            Margin = new Thickness(0, 0, 14, 0)
        };
        grid.Children.Add(icon);
        var copy = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        copy.Children.Add(new TextBlock { Text = "STranslate", FontSize = 22, FontWeight = FontWeights.SemiBold, Foreground = Brush("#101828") });
        copy.Children.Add(new TextBlock
        {
            Text = "配置划词翻译服务、提示词与快捷键",
            FontSize = 13,
            Foreground = Brush("#667085"),
            Margin = new Thickness(0, 3, 0, 0)
        });
        Grid.SetColumn(copy, 1);
        grid.Children.Add(copy);
        return grid;
    }

    private Border BuildServiceCard()
    {
        var body = new StackPanel();
        body.Children.Add(Field("API 地址", "OpenAI Chat Completions 兼容地址", _url));

        var keyGrid = new Grid();
        keyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        keyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        keyGrid.Children.Add(_key);
        keyGrid.Children.Add(_keyVisible);
        var reveal = new CheckBox
        {
            Content = "显示",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 2, 0),
            Foreground = Brush("#475467")
        };
        reveal.Checked += (_, _) => { _key.Visibility = Visibility.Collapsed; _keyVisible.Visibility = Visibility.Visible; };
        reveal.Unchecked += (_, _) => { _keyVisible.Visibility = Visibility.Collapsed; _key.Visibility = Visibility.Visible; };
        Grid.SetColumn(reveal, 1);
        keyGrid.Children.Add(reveal);
        body.Children.Add(Field("API Key", "仅存储在本机配置文件中", keyGrid));

        var columns = new Grid();
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
        var modelField = Field("模型", "例如 deepseek-v4-flash", _model);
        modelField.Margin = new Thickness(0, 0, 18, 0);
        columns.Children.Add(modelField);
        var temperaturePanel = new Grid();
        temperaturePanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        temperaturePanel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _temperature.Margin = new Thickness(0, 6, 12, 0);
        temperaturePanel.Children.Add(_temperature);
        Grid.SetColumn(_temperatureValue, 1);
        temperaturePanel.Children.Add(_temperatureValue);
        var temperatureField = Field("温度", "低一些会更稳定", temperaturePanel);
        Grid.SetColumn(temperatureField, 1);
        columns.Children.Add(temperatureField);
        body.Children.Add(columns);
        return Card("翻译服务", "连接一个 OpenAI 兼容接口", body);
    }

    private Border BuildPromptCard()
    {
        var body = new StackPanel();
        body.Children.Add(Field("System Prompt", "定义翻译角色、专业领域和输出约束", _systemPrompt));
        body.Children.Add(Field("User Prompt", "支持 $source、$target、$content；必须保留 $content", _userPrompt));
        var reset = CreateButton("恢复默认提示词", false);
        reset.HorizontalAlignment = HorizontalAlignment.Left;
        reset.Click += (_, _) =>
        {
            _systemPrompt.Text = PromptDefaults.System;
            _userPrompt.Text = PromptDefaults.User;
            SetStatus("已恢复默认提示词，保存后生效。", StatusKind.Neutral);
        };
        body.Children.Add(reset);
        return Card("专业 / 自定义提示词", "在翻译浮窗中可切换通用模式；切换不会覆盖这里的提示词。", body);
    }

    private Border BuildBehaviorCard()
    {
        var body = new StackPanel();
        var hotkeyGrid = new Grid();
        hotkeyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        hotkeyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        hotkeyGrid.Children.Add(_hotkey);
        var reset = CreateButton("恢复 Alt+D", false);
        reset.Margin = new Thickness(10, 0, 0, 0);
        reset.Click += (_, _) => _hotkey.Text = LiteSettings.DefaultHotkey;
        Grid.SetColumn(reset, 1);
        hotkeyGrid.Children.Add(reset);
        body.Children.Add(Field("全局快捷键", "选中文字后按下快捷键开始翻译", hotkeyGrid));

        var startupPanel = new Border
        {
            Background = Brush("#F8FAFC"),
            BorderBrush = Brush("#EAECF0"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(14, 12, 14, 12),
            Child = _autoStartup
        };
        body.Children.Add(startupPanel);
        return Card("使用方式", "控制快捷键和后台启动行为", body);
    }

    private UIElement BuildFooter()
    {
        var border = new Border
        {
            Background = Brushes.White,
            BorderBrush = Brush("#E4E7EC"),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(24, 14, 24, 14)
        };
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var statusPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        statusPanel.Children.Add(_statusDot);
        statusPanel.Children.Add(_status);
        grid.Children.Add(statusPanel);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        _testButton.Click += TestConnection;
        _saveButton.Click += Save;
        _saveButton.Margin = new Thickness(10, 0, 0, 0);
        buttons.Children.Add(_testButton);
        buttons.Children.Add(_saveButton);
        Grid.SetColumn(buttons, 1);
        grid.Children.Add(buttons);
        border.Child = grid;
        return border;
    }

    private static Border Card(string title, string subtitle, UIElement body)
    {
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = title, FontSize = 17, FontWeight = FontWeights.SemiBold, Foreground = Brush("#101828") });
        panel.Children.Add(new TextBlock
        {
            Text = subtitle,
            FontSize = 12.5,
            Foreground = Brush("#667085"),
            Margin = new Thickness(0, 3, 0, 18)
        });
        panel.Children.Add(body);
        return new Border
        {
            Background = Brushes.White,
            BorderBrush = Brush("#E4E7EC"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(22),
            Margin = new Thickness(0, 0, 0, 16),
            Child = panel
        };
    }

    private static StackPanel Field(string title, string description, UIElement control)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 17) };
        panel.Children.Add(new TextBlock { Text = title, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = Brush("#344054") });
        panel.Children.Add(new TextBlock
        {
            Text = description,
            FontSize = 12,
            Foreground = Brush("#667085"),
            Margin = new Thickness(0, 2, 0, 7)
        });
        panel.Children.Add(control);
        return panel;
    }

    private LiteSettings? BuildSettings()
    {
        if (!HotkeyService.TryParse(_hotkey.Text, out _, out _, out var hotkeyError))
        {
            SetStatus(hotkeyError, StatusKind.Error);
            return null;
        }
        var settings = new LiteSettings
        {
            ApiUrl = _url.Text.Trim(),
            ApiKey = _key.Password.Trim(),
            Model = _model.Text.Trim(),
            Temperature = Math.Round(_temperature.Value, 1),
            SystemPrompt = _systemPrompt.Text.Trim(),
            UserPrompt = _userPrompt.Text,
            Hotkey = _hotkey.Text.Replace(" ", string.Empty),
            AutoStartup = _autoStartup.IsChecked == true
        };
        if (!settings.HasUsableApiConfiguration)
        {
            SetStatus("请完整填写 API 配置和提示词，并确保 User Prompt 包含 $content。", StatusKind.Error);
            return null;
        }
        return settings;
    }

    private async void TestConnection(object sender, RoutedEventArgs e)
    {
        var settings = BuildSettings();
        if (settings is null) return;
        _testCancellation?.Cancel();
        _testCancellation = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        _testButton.IsEnabled = false;
        SetStatus("正在连接翻译服务…", StatusKind.Working);
        try
        {
            await _translator.TestConnectionAsync(settings, _testCancellation.Token);
            _validatedApiSignature = ApiSignature(settings);
            SetStatus("连接成功，当前配置可以使用。", StatusKind.Success);
        }
        catch (Exception ex)
        {
            _validatedApiSignature = null;
            SetStatus(ex is TranslationException ? ex.Message : "连接测试失败。", StatusKind.Error);
        }
        finally { _testButton.IsEnabled = true; }
    }

    private void Save(object sender, RoutedEventArgs e)
    {
        var settings = BuildSettings();
        if (settings is null) return;
        var signature = ApiSignature(settings);
        if (signature != _initialApiSignature && signature != _validatedApiSignature)
        {
            SetStatus("API 配置已改变，请先测试连接。", StatusKind.Error);
            return;
        }
        var error = _save(settings);
        if (!string.IsNullOrEmpty(error))
        {
            SetStatus(error, StatusKind.Error);
            return;
        }
        Close();
    }

    private void SetStatus(string message, StatusKind kind)
    {
        _status.Text = message;
        (_status.Foreground, _statusDot.Background) = kind switch
        {
            StatusKind.Success => (Brush("#027A48"), Brush("#12B76A")),
            StatusKind.Error => (Brush("#B42318"), Brush("#F04438")),
            StatusKind.Working => (Brush("#175CD3"), Brush("#2E90FA")),
            _ => (Brush("#667085"), Brush("#98A2B3"))
        };
    }

    private static TextBox CreateTextBox(bool multiline = false, double minHeight = 38) => new()
    {
        Style = System.Windows.Application.Current.FindResource("InputTextBoxStyle") as Style,
        AcceptsReturn = multiline,
        TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
        VerticalScrollBarVisibility = multiline ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled,
        MinHeight = minHeight
    };

    private static PasswordBox CreatePasswordBox() => new()
    {
        Style = System.Windows.Application.Current.FindResource("InputPasswordBoxStyle") as Style,
        MinHeight = 38
    };

    private static Button CreateButton(string text, bool primary) => new()
    {
        Content = text,
        Style = System.Windows.Application.Current.FindResource(primary ? "PrimaryButtonStyle" : "SecondaryButtonStyle") as Style,
        MinHeight = 38,
        IsDefault = primary
    };

    private static SolidColorBrush Brush(string color) => new((Color)ColorConverter.ConvertFromString(color));
    private static string ApiSignature(LiteSettings value) =>
        $"{value.ApiUrl}\n{value.ApiKey}\n{value.Model}\n{value.Temperature:0.###}";

    private enum StatusKind { Neutral, Working, Success, Error }
}
