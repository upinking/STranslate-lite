using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace STranslate;

internal sealed class MigrationWindow : Window
{
    private readonly LegacyCandidate _candidate;
    private readonly SettingsStore _store;
    private readonly TranslationService _translator;
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button _importButton = new() { Content = "测试并导入", Padding = new Thickness(18, 7, 18, 7), IsDefault = true };

    internal LiteSettings? ImportedSettings { get; private set; }

    internal MigrationWindow(LegacyCandidate candidate, SettingsStore store, TranslationService translator)
    {
        _candidate = candidate;
        _store = store;
        _translator = translator;
        Title = "迁移 STranslate 配置";
        Width = 460;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var panel = new StackPanel { Margin = new Thickness(26) };
        panel.Children.Add(new TextBlock { Text = "发现现有 DeepSeek 配置", FontSize = 21, FontWeight = FontWeights.SemiBold });
        panel.Children.Add(new TextBlock
        {
            Text = "轻量版可以导入当前启用的服务。导入前会完整备份旧设置，API Key 不会显示在界面或日志中。",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 10, 0, 18),
            Foreground = Brushes.DimGray
        });
        panel.Children.Add(Info("API 地址", candidate.Settings.ApiUrl));
        panel.Children.Add(Info("模型", candidate.Settings.Model));
        panel.Children.Add(Info("API Key", Mask(candidate.Settings.ApiKey)));
        _status.Margin = new Thickness(0, 14, 0, 0);
        panel.Children.Add(_status);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
        var skip = new Button { Content = "跳过并手动配置", Padding = new Thickness(14, 7, 14, 7) };
        skip.Click += (_, _) => { DialogResult = false; Close(); };
        _importButton.Margin = new Thickness(8, 0, 0, 0);
        _importButton.Click += Import;
        buttons.Children.Add(skip);
        buttons.Children.Add(_importButton);
        panel.Children.Add(buttons);
        Content = panel;
    }

    private async void Import(object sender, RoutedEventArgs e)
    {
        _importButton.IsEnabled = false;
        _status.Foreground = Brushes.DimGray;
        _status.Text = "正在验证连接…";
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await _translator.TestConnectionAsync(_candidate.Settings, timeout.Token);
            var backup = _store.BackupLegacySettings();
            _store.Save(_candidate.Settings);
            ImportedSettings = _candidate.Settings.Clone();
            LiteLog.Info($"旧配置迁移成功，备份目录：{backup}");
            DialogResult = true;
            Close();
        }
        catch (Exception ex)
        {
            _status.Foreground = Brushes.Firebrick;
            _status.Text = ex is TranslationException ? ex.Message : "配置迁移失败，请改为手动配置。";
            LiteLog.Error("旧配置迁移失败", ex);
            _importButton.IsEnabled = true;
        }
    }

    private static Border Info(string label, string value) => new()
    {
        Background = new SolidColorBrush(Color.FromRgb(244, 245, 247)),
        CornerRadius = new CornerRadius(6),
        Padding = new Thickness(10, 7, 10, 7),
        Margin = new Thickness(0, 0, 0, 7),
        Child = new TextBlock { Text = $"{label}：{value}", TextWrapping = TextWrapping.Wrap }
    };

    private static string Mask(string value) => value.Length switch
    {
        0 => "未配置",
        < 9 => new string('•', value.Length),
        _ => $"{value[..4]}••••••{value[^4..]}"
    };
}
