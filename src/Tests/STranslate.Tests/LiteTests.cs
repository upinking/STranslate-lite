using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace STranslate.Tests;

public class LiteTests
{
    [Fact]
    public async Task ChatStream_SendsTranslationContextAndMultipleTurns()
    {
        using var handler = new ChatCaptureHandler();
        using var service = new TranslationService(handler);
        var context = new TranslationContext("HAL_Init", "初始化", "初始化 HAL 库", "嵌入式");
        var messages = context.CreateMessages();
        messages.Add(new("user", "它有什么作用？"));
        messages.Add(new("assistant", "初始化 HAL。"));
        messages.Add(new("user", "需要先配置时钟吗？"));
        var output = new StringBuilder();
        await foreach (var delta in service.ChatStreamAsync(messages,
            new LiteSettings { ApiKey = "test", ApiUrl = "https://example.com" }, CancellationToken.None))
            output.Append(delta);
        Assert.Equal("回答", output.ToString());
        using var document = JsonDocument.Parse(handler.Body!);
        var sent = document.RootElement.GetProperty("messages");
        Assert.Equal(5, sent.GetArrayLength());
        Assert.Equal("system", sent[0].GetProperty("role").GetString());
        Assert.Equal(messages[1].Content, sent[1].GetProperty("content").GetString());
        Assert.Equal("assistant", sent[3].GetProperty("role").GetString());
        Assert.Equal("需要先配置时钟吗？", sent[4].GetProperty("content").GetString());
        Assert.Contains("HAL_Init", messages[1].Content);
    }

    [Fact]
    public async Task ChatStream_CanBeCancelled()
    {
        using var service = new TranslationService(new DelayedHandler());
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in service.ChatStreamAsync(new[] { new ChatMessage("user", "问题") },
                new LiteSettings { ApiKey = "test", ApiUrl = "https://example.com" }, cancellation.Token)) { }
        });
    }

    private sealed class ChatCaptureHandler : HttpMessageHandler
    {
        internal string? Body { get; private set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("data: {\"choices\":[{\"delta\":{\"content\":\"回答\"}}]}\n\ndata: [DONE]\n", Encoding.UTF8, "text/event-stream")
            };
        }
    }

    [Fact]
    public void ExplanationStream_HidesEveryPartialMarkerAndSeparatesExplanation()
    {
        var marker = PromptDefaults.ExplanationMarker;
        for (var length = 1; length < marker.Length; length++)
        {
            var partial = TranslationParts.Parse("译文\n" + marker[..length]);
            Assert.Equal("译文", partial.Translation);
            Assert.Empty(partial.Explanation);
        }
        var result = TranslationParts.Parse("译文\n" + marker + "\n这里解释参数含义");
        Assert.Equal("译文", result.Translation);
        Assert.Equal("这里解释参数含义", result.Explanation);
        Assert.Equal("译文[", TranslationParts.Parse("译文[", true).Translation);
        Assert.Equal("普通译文", TranslationParts.Parse("普通译文", true).Translation);
    }

    [Fact]
    public void EmbeddedExplanation_OnlyAppliesToDefaultEmbeddedPrompts()
    {
        var settings = new LiteSettings();
        Assert.True(settings.HasEmbeddedExplanation);
        Assert.Equal(PromptDefaults.EmbeddedExplanationSystem, settings.ForTranslation().SystemPrompt);
        Assert.Equal(PromptDefaults.System, settings.SystemPrompt);
        settings.UseGeneralPrompt = true;
        Assert.False(settings.HasEmbeddedExplanation);
        Assert.Equal(PromptDefaults.GeneralSystem, settings.ForTranslation().SystemPrompt);
        settings.UseGeneralPrompt = false;
        settings.SystemPrompt = "自定义角色";
        Assert.False(settings.HasEmbeddedExplanation);
        Assert.Equal("自定义角色", settings.ForTranslation().SystemPrompt);
    }
    [Fact]
    public void GeneralPrompt_SwitchRoundTripPreservesCustomPrompts()
    {
        var settings = new LiteSettings
        {
            SystemPrompt = "专业自定义角色", UserPrompt = "自定义 $target $content", UseGeneralPrompt = true
        };
        var restored = JsonSerializer.Deserialize<LiteSettings>(JsonSerializer.Serialize(settings))!;
        Assert.Equal(PromptDefaults.GeneralSystem, restored.ForTranslation().SystemPrompt);
        Assert.Equal(PromptDefaults.GeneralUser, restored.ForTranslation().UserPrompt);
        restored.UseGeneralPrompt = false;
        Assert.Equal(settings.SystemPrompt, restored.ForTranslation().SystemPrompt);
        Assert.Equal(settings.UserPrompt, restored.ForTranslation().UserPrompt);
        Assert.Equal("自定义", restored.PromptLabel);
    }

    [Fact]
    public void LegacySettings_KeepEmbeddedModeByDefault()
    {
        var settings = JsonSerializer.Deserialize<LiteSettings>("{}")!;
        Assert.False(settings.UseGeneralPrompt);
        Assert.Equal("嵌入式", settings.PromptLabel);
        Assert.Equal(PromptDefaults.EmbeddedExplanationSystem, settings.ForTranslation().SystemPrompt);
    }

    [Theory]
    [InlineData("Hello world", "Simplified Chinese")]
    [InlineData("こんにちは", "Simplified Chinese")]
    [InlineData("你好，世界", "English")]
    public void DetectDirection_UsesChineseToEnglishAndEverythingElseToChinese(string text, string target)
    {
        Assert.Equal(target, TranslationService.DetectDirection(text).Target);
    }

    [Theory]
    [InlineData("https://api.deepseek.com/", "https://api.deepseek.com/v1/chat/completions")]
    [InlineData("https://example.com/v1/chat/completions#", "https://example.com/v1/chat/completions")]
    [InlineData("https://example.com/custom", "https://example.com/custom/v1/chat/completions")]
    public void BuildChatCompletionsUrl_NormalizesBaseAndFullUrls(string input, string expected)
    {
        Assert.Equal(expected, TranslationService.BuildChatCompletionsUrl(input));
    }

    [Fact]
    public void ParseStreamLine_ReadsDelta()
    {
        const string line = "data: {\"choices\":[{\"delta\":{\"content\":\"你好\"}}]}";
        Assert.Equal("你好", TranslationService.ParseStreamLine(line).Delta);
    }

    [Fact]
    public void ParseStreamLine_IgnoresDoneAndMalformedLines()
    {
        Assert.Null(TranslationService.ParseStreamLine("data: [DONE]").Delta);
        Assert.Null(TranslationService.ParseStreamLine("keep-alive").Delta);
        Assert.Null(TranslationService.ParseStreamLine("data: {oops").Delta);
    }

    [Fact]
    public void EmbeddedPrompt_PreservesLegacyEmbeddedTranslationRequirements()
    {
        Assert.Contains("ARM Cortex-M", PromptDefaults.System);
        Assert.Contains("代码标识符", PromptDefaults.System);
        var prompt = TranslationService.ApplyUserPrompt(PromptDefaults.User,
            new TranslationDirection("English", "Simplified Chinese"), "HAL_GPIO_WritePin(GPIOA, PIN, 1);");
        Assert.Contains("翻译成 Simplified Chinese", prompt);
        Assert.Contains("GPIO、UART、I2C、SPI、DMA", prompt);
        Assert.EndsWith("HAL_GPIO_WritePin(GPIOA, PIN, 1);", prompt);
    }

    [Fact]
    public void UserPrompt_ReplacesAllSupportedPlaceholders()
    {
        var prompt = TranslationService.ApplyUserPrompt("$source -> $target\n$content",
            new TranslationDirection("Chinese", "English"), "测试");
        Assert.Equal("Chinese -> English\n测试", prompt);
    }

    [Theory]
    [InlineData("Alt+D")]
    [InlineData("Ctrl+Shift+F8")]
    [InlineData("Win+Q")]
    public void HotkeyParser_AcceptsSupportedCombinations(string value)
    {
        Assert.True(HotkeyService.TryParse(value, out _, out _, out var error), error);
    }

    [Theory]
    [InlineData("D")]
    [InlineData("Banana+D")]
    [InlineData("Alt+NotAKey")]
    public void HotkeyParser_RejectsInvalidCombinations(string value)
    {
        Assert.False(HotkeyService.TryParse(value, out _, out _, out _));
    }

    [Fact]
    public async Task TranslateStream_StreamsTextFromCompatibleEndpoint()
    {
        var payload = "data: {\"choices\":[{\"delta\":{\"content\":\"你\"}}]}\n\n" +
                      "data: {\"choices\":[{\"delta\":{\"content\":\"好\"}}]}\n\n" +
                      "data: [DONE]\n\n";
        using var service = new TranslationService(new StubHandler(HttpStatusCode.OK, payload));
        var settings = new LiteSettings { ApiKey = "test", Model = "model", ApiUrl = "https://example.com" };
        var result = new StringBuilder();
        await foreach (var delta in service.TranslateStreamAsync("hello", settings, CancellationToken.None)) result.Append(delta);
        Assert.Equal("你好", result.ToString());
    }

    [Fact]
    public async Task TranslateStream_MapsAuthenticationFailure()
    {
        using var service = new TranslationService(new StubHandler(HttpStatusCode.Unauthorized, "{}"));
        var settings = new LiteSettings { ApiKey = "bad", Model = "model", ApiUrl = "https://example.com" };
        var exception = await Assert.ThrowsAsync<TranslationException>(async () =>
        {
            await foreach (var _ in service.TranslateStreamAsync("hello", settings, CancellationToken.None)) { }
        });
        Assert.Contains("API Key", exception.Message);
    }

    [Fact]
    public async Task TranslateStream_ObservesCancellation()
    {
        using var service = new TranslationService(new DelayedHandler());
        var settings = new LiteSettings { ApiKey = "test", Model = "model", ApiUrl = "https://example.com" };
        using var cancellation = new CancellationTokenSource(50);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in service.TranslateStreamAsync("hello", settings, cancellation.Token)) { }
        });
    }

    [Fact]
    public void LegacyMigration_PrefersEnabledDeepSeekAndCreatesBackup()
    {
        var root = Path.Combine(Path.GetTempPath(), "STranslateLiteTests", Guid.NewGuid().ToString("N"));
        try
        {
            var settingsDirectory = Path.Combine(root, "Settings");
            var pluginDirectory = Path.Combine(settingsDirectory, "Plugins", "STranslate.Plugin.Translate.OpenAI");
            Directory.CreateDirectory(pluginDirectory);
            File.WriteAllText(Path.Combine(settingsDirectory, "ServiceSettings.json"),
                "{\"TranSvcDatas\":[{\"SvcID\":\"enabled\",\"Name\":\"DeepSeek\",\"IsEnabled\":true},{\"SvcID\":\"disabled\",\"Name\":\"DeepSeek 2\",\"IsEnabled\":false}]}");
            WriteLegacyProfile(Path.Combine(pluginDirectory, "disabled.json"), "disabled-model");
            WriteLegacyProfile(Path.Combine(pluginDirectory, "enabled.json"), "enabled-model");

            var store = new SettingsStore(root);
            var candidate = store.FindLegacyDeepSeek();
            Assert.NotNull(candidate);
            Assert.Equal("enabled-model", candidate.Settings.Model);
            Assert.Equal("legacy-system", candidate.Settings.SystemPrompt);
            Assert.Equal("legacy-user $target $content", candidate.Settings.UserPrompt);
            var backup = store.BackupLegacySettings();
            Assert.True(File.Exists(Path.Combine(backup, "ServiceSettings.json")));
            Assert.True(File.Exists(Path.Combine(backup, "Plugins", "STranslate.Plugin.Translate.OpenAI", "enabled.json")));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    [Theory]
    [InlineData(1910, 1070, 1.0)]
    [InlineData(2870, 1610, 1.5)]
    public void PopupPlacement_StaysInsideWorkArea(int cursorX, int cursorY, double scale)
    {
        var workArea = new System.Drawing.Rectangle(0, 0, (int)(1920 * scale), (int)(1080 * scale));
        var popup = new System.Drawing.SizeF(420, 300);
        var point = PopupPlacement.Calculate(workArea, new System.Drawing.Point(cursorX, cursorY), popup, scale);
        Assert.InRange(point.X, workArea.Left / scale, workArea.Right / scale - popup.Width);
        Assert.InRange(point.Y, workArea.Top / scale, workArea.Bottom / scale - popup.Height);
    }

    [Fact]
    public void PopupPlacement_LowerRightCursor_OpensAboveAndLeft()
    {
        var popup = new System.Drawing.SizeF(420, 300);
        var cursor = new System.Drawing.Point(1800, 980);
        var point = PopupPlacement.Calculate(new System.Drawing.Rectangle(0, 0, 1920, 1080), cursor, popup, 1);
        Assert.True(point.X + popup.Width < cursor.X);
        Assert.True(point.Y + popup.Height < cursor.Y);
    }

    [Fact]
    public void PopupPlacement_UpperLeftCursor_OpensBelowAndRight()
    {
        var popup = new System.Drawing.SizeF(420, 300);
        var cursor = new System.Drawing.Point(120, 100);
        var point = PopupPlacement.Calculate(new System.Drawing.Rectangle(0, 0, 1920, 1080), cursor, popup, 1);
        Assert.True(point.X > cursor.X);
        Assert.True(point.Y > cursor.Y);
    }

    [Fact]
    public void PopupPlacement_NegativeCoordinateMonitor_RemainsOnThatMonitor()
    {
        var workArea = new System.Drawing.Rectangle(-1920, 0, 1920, 1040);
        var popup = new System.Drawing.SizeF(420, 300);
        var point = PopupPlacement.Calculate(workArea, new System.Drawing.Point(-100, 900), popup, 1);
        Assert.InRange(point.X, -1920, -420);
        Assert.InRange(point.Y, 0, 740);
    }

    [Fact]
    public void SettingsWindow_SaveClosesNonModalWindow()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var application = new System.Windows.Application
                {
                    ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown
                };
                application.Resources.MergedDictionaries.Add(new System.Windows.ResourceDictionary
                {
                    Source = new Uri("pack://application:,,,/STranslate;component/Lite/Styles.xaml")
                });
                using var service = new TranslationService(new StubHandler(HttpStatusCode.OK, string.Empty));
                var settings = new LiteSettings
                {
                    ApiKey = "test-key",
                    Model = "test-model",
                    ApiUrl = "https://example.com"
                };
                var window = new SettingsWindow(settings, service, _ => null);
                window.Show();
                var field = typeof(SettingsWindow).GetField("_saveButton", BindingFlags.Instance | BindingFlags.NonPublic);
                var button = Assert.IsType<System.Windows.Controls.Button>(field?.GetValue(window));
                button.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                Assert.False(window.IsVisible);
                var popup = new TranslationPopup();
                popup.SetPromptMode(settings);
                popup.ShowTranslating("HAL_Init", new System.Drawing.Point(300, 300));
                var askField = typeof(TranslationPopup).GetField("_askButton", BindingFlags.Instance | BindingFlags.NonPublic);
                var askButton = Assert.IsType<System.Windows.Controls.Button>(askField?.GetValue(popup));
                Assert.False(askButton.IsEnabled);
                popup.AppendTranslation("初始化\n" + PromptDefaults.ExplanationMarker + "\n初始化 HAL");
                popup.CompleteTranslation();
                Assert.True(askButton.IsEnabled);
                var context = popup.GetContext();
                Assert.Equal("HAL_Init", context.Source);
                Assert.Equal("初始化", context.Translation);
                Assert.Equal("初始化 HAL", context.Explanation);
                popup.Dismiss();
                var chat = new ChatWindow(context, settings, service);
                chat.Show();
                Assert.True(chat.IsVisible);
                chat.Close();
                popup.Close();
                application.Shutdown();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(10)), "设置窗口关闭测试超时。");
        Assert.Null(failure);
    }

    private static void WriteLegacyProfile(string path, string model)
    {
        File.WriteAllText(path, JsonSerializer.Serialize(new
        {
            Url = "https://api.deepseek.com/",
            ApiKey = "test-key",
            Model = model,
            Temperature = 0.3,
            Prompts = new[]
            {
                new
                {
                    IsEnabled = true,
                    Items = new[]
                    {
                        new { role = "system", content = "legacy-system" },
                        new { role = "user", content = "legacy-user $target $content" }
                    }
                }
            }
        }));
    }

    private sealed class StubHandler(HttpStatusCode status, string payload) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(payload, Encoding.UTF8, "text/event-stream")
            });
    }

    private sealed class DelayedHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            throw new InvalidOperationException();
        }
    }
}
