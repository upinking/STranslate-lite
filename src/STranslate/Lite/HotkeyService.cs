using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace STranslate;

internal sealed class HotkeyService : IDisposable
{
    private const int HotkeyId = 0x534C;
    private const int WmHotkey = 0x0312;
    private readonly HwndSource _source;
    private bool _registered;

    internal event EventHandler? Pressed;

    internal HotkeyService()
    {
        _source = new HwndSource(new HwndSourceParameters("STranslateLiteHotkey")
        {
            Width = 0,
            Height = 0,
            WindowStyle = unchecked((int)0x80000000)
        });
        _source.AddHook(WndProc);
    }

    internal bool TryRegister(string value, out string error)
    {
        Unregister();
        if (!TryParse(value, out var modifiers, out var key, out error)) return false;
        if (!RegisterHotKey(_source.Handle, HotkeyId, modifiers | 0x4000, key))
        {
            error = "快捷键已被其他程序占用。";
            return false;
        }
        _registered = true;
        error = string.Empty;
        return true;
    }

    internal static bool TryParse(string value, out uint modifiers, out uint virtualKey, out string error)
    {
        modifiers = 0;
        virtualKey = 0;
        error = string.Empty;
        var parts = value.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            error = "快捷键必须包含修饰键，例如 Alt+D。";
            return false;
        }
        foreach (var part in parts[..^1])
        {
            switch (part.ToLowerInvariant())
            {
                case "alt": modifiers |= 0x0001; break;
                case "ctrl" or "control": modifiers |= 0x0002; break;
                case "shift": modifiers |= 0x0004; break;
                case "win" or "windows": modifiers |= 0x0008; break;
                default:
                    error = $"无法识别修饰键“{part}”。";
                    return false;
            }
        }
        try
        {
            var converted = new KeyConverter().ConvertFromInvariantString(parts[^1]);
            if (converted is not Key key || key is Key.None) throw new FormatException();
            virtualKey = (uint)KeyInterop.VirtualKeyFromKey(key);
        }
        catch
        {
            error = $"无法识别按键“{parts[^1]}”。";
            return false;
        }
        return modifiers != 0 && virtualKey != 0;
    }

    private IntPtr WndProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == WmHotkey && wParam.ToInt32() == HotkeyId)
        {
            handled = true;
            Pressed?.Invoke(this, EventArgs.Empty);
        }
        return IntPtr.Zero;
    }

    private void Unregister()
    {
        if (!_registered) return;
        UnregisterHotKey(_source.Handle, HotkeyId);
        _registered = false;
    }

    public void Dispose()
    {
        Unregister();
        _source.RemoveHook(WndProc);
        _source.Dispose();
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint virtualKey);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
}
