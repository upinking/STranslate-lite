using System.Drawing;
using System.Threading;
using System.Windows;
using Forms = System.Windows.Forms;

namespace STranslate;

public partial class App : System.Windows.Application
{
    private Mutex? _mutex;
    private SettingsStore? _store;
    private LiteSettings _settings = new();
    private TranslationService? _translator;
    private SelectionCaptureService? _capture;
    private HotkeyService? _hotkey;
    private TranslationPopup? _popup;
    private Forms.NotifyIcon? _tray;
    private Forms.ToolStripMenuItem? _startupItem;
    private SettingsWindow? _settingsWindow;
    private readonly List<ChatWindow> _chatWindows = new();
    private CancellationTokenSource? _translationCancellation;
    private string? _lastSource;
    private System.Drawing.Point _lastCursor;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var mutexName = Environment.GetEnvironmentVariable("STRANSLATE_LITE_MUTEX") ?? @"Local\STranslate";
        _mutex = new Mutex(true, mutexName, out var firstInstance);
        if (!firstInstance)
        {
            Shutdown();
            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            LiteLog.Error("未处理的界面异常", args.Exception);
            args.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            LiteLog.Error("未处理的进程异常", args.ExceptionObject as Exception);

        _store = new SettingsStore();
        _translator = new TranslationService();
        _capture = new SelectionCaptureService();
        var loaded = _store.Load();
        var needsManualSettings = false;
        if (loaded is null)
        {
            var legacy = _store.FindLegacyDeepSeek();
            if (legacy is not null)
            {
                var migration = new MigrationWindow(legacy, _store, _translator);
                migration.ShowDialog();
                loaded = migration.ImportedSettings;
            }
            needsManualSettings = loaded is null;
        }
        _settings = loaded ?? new LiteSettings();

        _popup = new TranslationPopup();
        _popup.SetPromptMode(_settings);
        _popup.PromptSwitchRequested += (_, _) => SwitchPrompt();
        _popup.AskAiRequested += (_, _) => ShowChat();
        _popup.Dismissed += (_, _) => CancelTranslation();
        _popup.RetryRequested += (_, _) => RetryTranslation();
        _hotkey = new HotkeyService();
        _hotkey.Pressed += HotkeyPressed;
        var registered = _hotkey.TryRegister(_settings.Hotkey, out var hotkeyError);
        CreateTray();
        LiteLog.Info("STranslate Lite 已启动");

        if (!registered)
        {
            _lastCursor = Forms.Cursor.Position;
            _popup.ShowError(string.Empty, hotkeyError, _lastCursor, false);
            needsManualSettings = true;
        }
        if (needsManualSettings) Dispatcher.BeginInvoke(ShowSettings);
    }

    private void CreateTray()
    {
        var menu = new Forms.ContextMenuStrip
        {
            BackColor = Color.White,
            ForeColor = Color.FromArgb(52, 64, 84),
            Font = new System.Drawing.Font("Microsoft YaHei UI", 10F, System.Drawing.FontStyle.Regular),
            Padding = new Forms.Padding(6),
            ShowImageMargin = false,
            ShowCheckMargin = true,
            DropShadowEnabled = true,
            Renderer = new TrayMenuRenderer()
        };
        menu.Opened += (_, _) => TrayMenuRenderer.ApplyRoundedRegion(menu);

        var settingsItem = CreateTrayMenuItem("设置");
        settingsItem.Click += (_, _) => Dispatcher.Invoke(ShowSettings);
        _startupItem = CreateTrayMenuItem("开机启动");
        _startupItem.Checked = _settings.AutoStartup;
        _startupItem.CheckOnClick = true;
        _startupItem.Click += (_, _) => Dispatcher.Invoke(() => SetAutoStartup(_startupItem.Checked));
        var exitItem = CreateTrayMenuItem("退出");
        exitItem.Click += (_, _) => Dispatcher.Invoke(Shutdown);
        menu.Items.Add(settingsItem);
        menu.Items.Add(_startupItem);
        menu.Items.Add(new Forms.ToolStripSeparator { AutoSize = false, Height = 9 });
        menu.Items.Add(exitItem);
        var icon = Environment.ProcessPath is { } path ? Icon.ExtractAssociatedIcon(path) : null;
        _tray = new Forms.NotifyIcon
        {
            Text = $"STranslate - {_settings.Hotkey}",
            Icon = icon ?? SystemIcons.Application,
            ContextMenuStrip = menu,
            Visible = true
        };
        _tray.DoubleClick += (_, _) => Dispatcher.Invoke(ShowSettings);
    }

    private static Forms.ToolStripMenuItem CreateTrayMenuItem(string text) => new(text)
    {
        AutoSize = false,
        Size = new System.Drawing.Size(184, 38),
        Padding = new Forms.Padding(10, 0, 10, 0)
    };

    private async void HotkeyPressed(object? sender, EventArgs e)
    {
        if (_popup?.IsVisible == true)
        {
            CancelTranslation();
            _popup.Dismiss();
            return;
        }
        CancelTranslation();
        _translationCancellation = new CancellationTokenSource();
        _lastCursor = Forms.Cursor.Position;
        try
        {
            _lastSource = null;
            var source = await _capture!.CaptureAsync(cancellationToken: _translationCancellation.Token);
            if (string.IsNullOrWhiteSpace(source))
            {
                _popup!.ShowError(string.Empty, "没有读取到选中文本。请先选择可复制的文字，再按快捷键。", _lastCursor, false);
                return;
            }
            _lastSource = source;
            await TranslateAsync(source, _translationCancellation.Token);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            LiteLog.Error("划词取词失败", ex);
            _popup!.ShowError(string.Empty, "读取选中文本失败，请重试。", _lastCursor, false);
        }
    }

    private async Task TranslateAsync(string source, CancellationToken cancellationToken)
    {
        _popup!.ShowTranslating(source, _lastCursor);
        try
        {
            await foreach (var delta in _translator!.TranslateStreamAsync(source, _settings.ForTranslation(), cancellationToken))
            {
                cancellationToken.ThrowIfCancellationRequested();
                _popup.AppendTranslation(delta);
            }
            if (!cancellationToken.IsCancellationRequested) _popup.CompleteTranslation();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (cancellationToken.IsCancellationRequested) return;
            LiteLog.Error("翻译请求失败", ex);
            _popup.ShowError(source, ex is TranslationException ? ex.Message : "翻译失败，请稍后重试。", _lastCursor, true);
        }
    }

    private void RetryTranslation()
    {
        if (string.IsNullOrWhiteSpace(_lastSource)) return;
        CancelTranslation();
        _translationCancellation = new CancellationTokenSource();
        _ = TranslateAsync(_lastSource, _translationCancellation.Token);
    }

    private void SwitchPrompt()
    {
        var candidate = _settings.Clone();
        candidate.UseGeneralPrompt = !candidate.UseGeneralPrompt;
        try
        {
            _store!.Save(candidate);
            _settings = candidate;
            _popup!.SetPromptMode(_settings);
            RetryTranslation();
        }
        catch (Exception ex)
        {
            LiteLog.Error("提示词模式保存失败", ex);
            _popup!.ShowStatus("切换失败，无法保存提示词模式。请重试。");
        }
    }

    private void CancelTranslation()
    {
        _translationCancellation?.Cancel();
        _translationCancellation?.Dispose();
        _translationCancellation = null;
    }

    private void ShowSettings()
    {
        if (_settingsWindow is { IsVisible: true })
        {
            _settingsWindow.Activate();
            return;
        }
        _settingsWindow = new SettingsWindow(_settings.Clone(), _translator!, SaveSettings);
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private void ShowChat()
    {
        var context = _popup!.GetContext();
        _popup.Dismiss();
        var window = new ChatWindow(context, _settings.Clone(), _translator!);
        _chatWindows.Add(window);
        window.Closed += (_, _) => _chatWindows.Remove(window);
        window.Show();
        window.Activate();
    }

    private string? SaveSettings(LiteSettings candidate)
    {
        var old = _settings.Clone();
        candidate.UseGeneralPrompt = _settings.UseGeneralPrompt;
        if (!_hotkey!.TryRegister(candidate.Hotkey, out var error))
        {
            _hotkey.TryRegister(old.Hotkey, out _);
            return error;
        }
        try
        {
            _store!.Save(candidate);
            _settings = candidate.Clone();
            _popup?.SetPromptMode(_settings);
            if (_tray is not null) _tray.Text = $"STranslate - {_settings.Hotkey}";
            if (_startupItem is not null) _startupItem.Checked = _settings.AutoStartup;
            return null;
        }
        catch (Exception ex)
        {
            _hotkey.TryRegister(old.Hotkey, out _);
            LiteLog.Error("设置保存失败", ex);
            return "设置保存失败，请检查配置目录权限。";
        }
    }

    private void SetAutoStartup(bool enabled)
    {
        var candidate = _settings.Clone();
        candidate.AutoStartup = enabled;
        var error = SaveSettings(candidate);
        if (error is not null && _startupItem is not null) _startupItem.Checked = _settings.AutoStartup;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        CancelTranslation();
        foreach (var window in _chatWindows.ToArray()) window.Close();
        if (_tray is not null)
        {
            _tray.Visible = false;
            _tray.Dispose();
        }
        _popup?.Close();
        _hotkey?.Dispose();
        _translator?.Dispose();
        try { _mutex?.ReleaseMutex(); } catch (ApplicationException) { }
        _mutex?.Dispose();
        LiteLog.Info("STranslate Lite 已退出");
        base.OnExit(e);
    }
}
