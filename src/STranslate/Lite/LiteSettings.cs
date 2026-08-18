using System.Text.Json;
using Microsoft.Win32;

namespace STranslate;

internal static class PromptDefaults
{
    internal const string System =
        "你是一位嵌入式系统领域的专业翻译引擎，精通单片机、ARM Cortex-M、Keil MDK、C 语言固件开发的术语体系。" +
        "你只返回译文，不输出任何解释。代码标识符（函数名、变量名、宏定义、寄存器名、API 名称、文件路径）必须保持原样，不予翻译。";

    internal const string User =
        "请将以下内容翻译成 $target。这是嵌入式/单片机开发相关的文本，" +
        "专业术语（如中断、外设、寄存器、时钟树、GPIO、UART、I2C、SPI、DMA、看门狗、Flash、固件、移植、烧录等）" +
        "必须使用行业通用译法，代码标识符保持原样：\r\n\r\n$content";
}

public sealed class LiteSettings
{
    public const string DefaultHotkey = "Alt+D";
    public string ApiUrl { get; set; } = "https://api.deepseek.com/";
    public string ApiKey { get; set; } = string.Empty;
    public string Model { get; set; } = "deepseek-v4-flash";
    public double Temperature { get; set; } = 0.3;
    public string SystemPrompt { get; set; } = PromptDefaults.System;
    public string UserPrompt { get; set; } = PromptDefaults.User;
    public string Hotkey { get; set; } = DefaultHotkey;
    public bool AutoStartup { get; set; }

    public LiteSettings Clone() => new()
    {
        ApiUrl = ApiUrl,
        ApiKey = ApiKey,
        Model = Model,
        Temperature = Temperature,
        SystemPrompt = SystemPrompt,
        UserPrompt = UserPrompt,
        Hotkey = Hotkey,
        AutoStartup = AutoStartup
    };

    public bool HasUsableApiConfiguration => Uri.TryCreate(ApiUrl, UriKind.Absolute, out _) &&
        !string.IsNullOrWhiteSpace(ApiKey) && !string.IsNullOrWhiteSpace(Model) &&
        !string.IsNullOrWhiteSpace(SystemPrompt) &&
        !string.IsNullOrWhiteSpace(UserPrompt) && UserPrompt.Contains("$content", StringComparison.Ordinal);
}

internal sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    internal SettingsStore(string? dataRoot = null)
    {
        DataRoot = dataRoot ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "STranslate");
    }

    internal string DataRoot { get; }
    internal string SettingsDirectory => Path.Combine(DataRoot, "Settings");
    internal string SettingsPath => Path.Combine(SettingsDirectory, "LiteSettings.json");

    internal LiteSettings? Load()
    {
        if (!File.Exists(SettingsPath)) return null;
        try
        {
            return JsonSerializer.Deserialize<LiteSettings>(File.ReadAllText(SettingsPath), JsonOptions);
        }
        catch (Exception ex)
        {
            LiteLog.Error("LiteSettings.json 读取失败", ex);
            return null;
        }
    }

    internal void Save(LiteSettings settings)
    {
        Directory.CreateDirectory(SettingsDirectory);
        var temp = SettingsPath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(settings, JsonOptions));
        File.Move(temp, SettingsPath, true);
        StartupRegistration.Apply(settings.AutoStartup);
    }

    internal LegacyCandidate? FindLegacyDeepSeek()
    {
        var directory = Path.Combine(SettingsDirectory, "Plugins", "STranslate.Plugin.Translate.OpenAI");
        if (!Directory.Exists(directory)) return null;
        var preferredIds = ReadEnabledDeepSeekServiceIds();
        var files = Directory.EnumerateFiles(directory, "*.json")
            .OrderByDescending(file => preferredIds.Contains(Path.GetFileNameWithoutExtension(file)));
        foreach (var file in files)
        {
            if (file.EndsWith(".bak", StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                using var document = JsonDocument.Parse(File.ReadAllText(file));
                var root = document.RootElement;
                var url = GetString(root, "Url");
                var model = GetString(root, "Model");
                if (!url.Contains("deepseek", StringComparison.OrdinalIgnoreCase) &&
                    !model.Contains("deepseek", StringComparison.OrdinalIgnoreCase)) continue;
                return new LegacyCandidate(new LiteSettings
                {
                    ApiUrl = url,
                    ApiKey = GetString(root, "ApiKey"),
                    Model = model,
                    Temperature = GetDouble(root, "Temperature", 0.3),
                    SystemPrompt = GetEnabledPrompt(root, "system") ?? PromptDefaults.System,
                    UserPrompt = GetEnabledPrompt(root, "user") ?? PromptDefaults.User,
                    Hotkey = LiteSettings.DefaultHotkey,
                    AutoStartup = false
                }, file);
            }
            catch (Exception ex)
            {
                LiteLog.Error($"旧配置无法解析：{Path.GetFileName(file)}", ex);
            }
        }
        return null;
    }

    private HashSet<string> ReadEnabledDeepSeekServiceIds()
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var serviceSettings = Path.Combine(SettingsDirectory, "ServiceSettings.json");
        if (!File.Exists(serviceSettings)) return ids;
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(serviceSettings));
            if (!document.RootElement.TryGetProperty("TranSvcDatas", out var services)) return ids;
            foreach (var service in services.EnumerateArray())
            {
                var enabled = service.TryGetProperty("IsEnabled", out var state) && state.GetBoolean();
                var name = GetString(service, "Name");
                var id = GetString(service, "SvcID");
                if (enabled && name.Contains("DeepSeek", StringComparison.OrdinalIgnoreCase) && id.Length > 0) ids.Add(id);
            }
        }
        catch (Exception ex)
        {
            LiteLog.Error("旧服务列表无法解析", ex);
        }
        return ids;
    }

    internal string BackupLegacySettings()
    {
        var backup = Path.Combine(DataRoot, "LegacyBackup", DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(backup);
        CopyDirectory(SettingsDirectory, backup, SettingsPath);
        return backup;
    }

    private static void CopyDirectory(string source, string destination, string excludedFile)
    {
        foreach (var directory in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(destination, Path.GetRelativePath(source, directory)));
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            if (Path.GetFullPath(file).Equals(Path.GetFullPath(excludedFile), StringComparison.OrdinalIgnoreCase)) continue;
            var target = Path.Combine(destination, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, true);
        }
    }

    private static string GetString(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) ? value.GetString() ?? string.Empty : string.Empty;
    private static double GetDouble(JsonElement root, string name, double fallback) =>
        root.TryGetProperty(name, out var value) && value.TryGetDouble(out var result) ? result : fallback;

    private static string? GetEnabledPrompt(JsonElement root, string role)
    {
        if (!root.TryGetProperty("Prompts", out var prompts) || prompts.ValueKind != JsonValueKind.Array) return null;
        foreach (var prompt in prompts.EnumerateArray())
        {
            if (!prompt.TryGetProperty("IsEnabled", out var enabled) || !enabled.GetBoolean()) continue;
            if (!prompt.TryGetProperty("Items", out var items) || items.ValueKind != JsonValueKind.Array) continue;
            foreach (var item in items.EnumerateArray())
            {
                var itemRole = GetString(item, "role");
                if (itemRole.Length == 0) itemRole = GetString(item, "Role");
                if (!itemRole.Equals(role, StringComparison.OrdinalIgnoreCase)) continue;
                var content = GetString(item, "content");
                if (content.Length == 0) content = GetString(item, "Content");
                if (content.Length > 0) return content;
            }
        }
        return null;
    }
}

internal sealed record LegacyCandidate(LiteSettings Settings, string SourceFile);

internal static class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    internal static void Apply(bool enabled)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, true);
        if (enabled) key?.SetValue("STranslate", $"\"{Environment.ProcessPath}\"");
        else key?.DeleteValue("STranslate", false);
    }
}

internal static class LiteLog
{
    private static readonly object Gate = new();
    internal static void Info(string message) => Write("INF", message, null);
    internal static void Error(string message, Exception? exception = null) => Write("ERR", message, exception);
    private static void Write(string level, string message, Exception? exception)
    {
        try
        {
            var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "STranslate", "Logs", "Lite");
            Directory.CreateDirectory(root);
            var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] {message}";
            if (exception is not null) line += $" | {exception.GetType().Name}: {exception.Message}";
            lock (Gate) File.AppendAllText(Path.Combine(root, $"{DateTime.Now:yyyyMMdd}.log"), line + Environment.NewLine);
        }
        catch { }
    }
}
